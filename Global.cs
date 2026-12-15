using System;
using System.Collections.Concurrent;
using System.Collections.Generic;
using System.Threading;

namespace SystemVerilogCore
{
    /// <summary>
    /// How a log line should look. A <b>semantic</b> token, not a colour.
    /// </summary>
    /// <remarks>
    /// <para>
    /// <b>Why an enum and not a colour.</b> The data layer must not reference a UI
    /// toolkit (see the architecture note), so a log line says what it IS - an
    /// error, a warning, a measurement - and each host maps that onto its own
    /// palette. The VS Code host maps these onto ANSI escape codes in its Output
    /// channel; a future host can map them onto console colours or a themed
    /// panel. That is the same rule <c>UiStyle</c> and
    /// <c>VerilogColorType</c> follow.
    /// </para>
    /// <para>
    /// <b>Serialised as the camelCase member name</b> (<c>warning</c>, not
    /// <c>3</c>), because the client looks the colour up by name and a number
    /// would bind it to this enum's ordering.
    /// </para>
    /// </remarks>
    public enum LogColor
    {
        /// <summary>Internal detail (parse start, walk step). De-emphasised.</summary>
        Debug,

        /// <summary>A normal event (a file was parsed, a session started).</summary>
        Info,

        /// <summary>Something completed successfully.</summary>
        Success,

        /// <summary>Something completed, but the parser complained.</summary>
        Warning,

        /// <summary>Something failed.</summary>
        Error,

        /// <summary>Background context (elapsed times, counts). De-emphasised.</summary>
        Muted,
    }

    /// <summary>
    /// One line of the process-wide log: the text, how it should look, and when it
    /// was written.
    /// </summary>
    public readonly struct LogEntry
    {
        public LogEntry(string message, LogColor color, long timeMilliseconds)
        {
            Message = message;
            Color = color;
            TimeMilliseconds = timeMilliseconds;
        }

        /// <summary>The line itself. Never markup: the host escapes it.</summary>
        public string Message { get; }

        /// <summary>How the host should render it.</summary>
        public LogColor Color { get; }

        /// <summary>
        /// When the line was written, as Unix milliseconds. Captured at
        /// <b>write</b> time, not at drain time, so a burst that is flushed later
        /// still shows when each thing actually happened.
        /// </summary>
        public long TimeMilliseconds { get; }
    }

    /// <summary>
    /// The process-wide log sink: <c>Global.AppendLog("...", LogColor.Warning)</c>.
    ///
    /// <para>
    /// <b>Thread-free by construction.</b> Writing is a single
    /// <see cref="ConcurrentQueue{T}.Enqueue"/> - lock-free and allocation-light -
    /// so <b>no thread is ever blocked</b> by logging, and a log call can never
    /// deadlock against a parse that holds a lock the reader would want. The
    /// alternative (calling a sink delegate inline) would run the host's I/O on
    /// the parser's thread: a slow client would then stall the parse, and a sink
    /// that took a lock would invert against every lock the parser holds.
    /// </para>
    ///
    /// <para>
    /// <b>Who drains it.</b> The host, on its own schedule, with
    /// <see cref="TryDequeue"/> / <see cref="Drain"/>. The language server drains
    /// on a background timer and pushes the lines to the client, which appends
    /// them to an Output channel. Nothing in the data layer knows that.
    /// </para>
    ///
    /// <para>
    /// <b>Bounded on purpose.</b> A host that never drains (a test, a headless
    /// run) must not leak. When <see cref="Capacity"/> is exceeded the OLDEST
    /// lines are dropped - a live tail is more useful than a complete history of
    /// a runaway loop - and <see cref="Dropped"/> counts them so the loss is
    /// visible rather than silent.
    /// </para>
    ///
    /// <para>
    /// <b>Off by default.</b> <see cref="Enabled"/> starts false, so a host that
    /// never asked for logging pays one volatile read per call site. The language
    /// server turns it on at startup when it is going to push the lines.
    /// </para>
    /// </summary>
    public static class Global
    {
        /// <summary>How many lines are kept before the oldest are dropped.</summary>
        public const int DefaultCapacity = 4000;

        private static readonly ConcurrentQueue<LogEntry> s_queue = new();

        /// <summary>Live entry count, so <see cref="Capacity"/> costs no traversal.</summary>
        private static int s_count;

        private static long s_dropped;
        private static int s_capacity = DefaultCapacity;
        private static volatile bool s_enabled;

        /// <summary>
        /// Whether <see cref="AppendLog(string, LogColor)"/> records anything.
        /// False by default; the host enables it when it will drain.
        /// </summary>
        public static bool Enabled
        {
            get => s_enabled;
            set => s_enabled = value;
        }

        /// <summary>
        /// How many lines are retained. Raising it trades memory for history;
        /// lowering it drops the oldest lines immediately on the next write.
        /// </summary>
        public static int Capacity
        {
            get => Volatile.Read(ref s_capacity);
            set
            {
                if (value < 1) value = 1;
                Volatile.Write(ref s_capacity, value);
                TrimToCapacity();
            }
        }

        /// <summary>Lines currently waiting to be drained.</summary>
        public static int Count => Volatile.Read(ref s_count);

        /// <summary>How many lines were dropped because the queue was full.</summary>
        public static long Dropped => Interlocked.Read(ref s_dropped);

        /// <summary>
        /// Writes one line. <b>Never blocks, never throws, never allocates a
        /// lock.</b> Safe from any thread, including inside a parse.
        /// </summary>
        public static void AppendLog(string message, LogColor color)
        {
            if (!s_enabled) return;
            if (string.IsNullOrEmpty(message)) return;

            s_queue.Enqueue(new LogEntry(message, color, DateTimeOffset.UtcNow.ToUnixTimeMilliseconds()));
            int count = Interlocked.Increment(ref s_count);
            if (count > Volatile.Read(ref s_capacity)) TrimToCapacity();
        }

        /// <summary>Writes one line at <see cref="LogColor.Info"/>.</summary>
        public static void AppendLog(string message) => AppendLog(message, LogColor.Info);

        /// <summary>
        /// Takes the oldest waiting line, or returns false when there is none.
        /// Called by the host that drains the queue.
        /// </summary>
        public static bool TryDequeue(out LogEntry entry)
        {
            if (!s_queue.TryDequeue(out entry)) return false;
            Interlocked.Decrement(ref s_count);
            return true;
        }

        /// <summary>
        /// Moves up to <paramref name="max"/> waiting lines into
        /// <paramref name="into"/> and returns how many were moved.
        /// </summary>
        /// <remarks>
        /// Bounded so one drain cannot turn a long backlog into one enormous
        /// message; the host calls again on its next tick and catches up.
        /// </remarks>
        public static int Drain(ICollection<LogEntry> into, int max = 200)
        {
            if (into == null) return 0;

            int moved = 0;
            while (moved < max && TryDequeue(out LogEntry entry))
            {
                into.Add(entry);
                moved++;
            }
            return moved;
        }

        /// <summary>Drops every waiting line (tests, or a host that gave up).</summary>
        public static void Clear()
        {
            while (s_queue.TryDequeue(out _)) { }
            Volatile.Write(ref s_count, 0);
        }

        /// <summary>
        /// Restores the defaults (disabled, default capacity, counters at zero).
        /// For tests: this is process-global state, like the menu catalogs.
        /// </summary>
        public static void Reset()
        {
            Clear();
            Interlocked.Exchange(ref s_dropped, 0);
            Volatile.Write(ref s_capacity, DefaultCapacity);
            s_enabled = false;
        }

        /// <summary>
        /// Drops the oldest lines until the queue is within
        /// <see cref="Capacity"/>.
        /// </summary>
        /// <remarks>
        /// Runs on the writing thread, but only after the queue was already over
        /// capacity, and it only dequeues - so it cannot block a reader and cannot
        /// grow unbounded. Two writers racing here simply drop a few extra lines.
        /// </remarks>
        private static void TrimToCapacity()
        {
            int capacity = Volatile.Read(ref s_capacity);
            while (Volatile.Read(ref s_count) > capacity && s_queue.TryDequeue(out _))
            {
                Interlocked.Decrement(ref s_count);
                Interlocked.Increment(ref s_dropped);
            }
        }
    }
}
