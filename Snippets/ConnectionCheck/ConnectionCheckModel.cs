using System;
using System.Collections.Generic;

namespace SystemVerilogCore.Snippets.ConnectionCheck
{
    /// <summary>
    /// One place in the design that drives or reads the traced signal.
    ///
    /// <para>
    /// <b>What a row is.</b> A signal is driven by an assignment and read by
    /// whatever uses it, and both sides cross module boundaries: an output port
    /// of a child drives the parent's net, and the parent's net drives the input
    /// port of another child. A row therefore names <b>where</b> the driver /
    /// receiver lives, not just a text position:
    /// </para>
    ///
    /// <list type="bullet">
    /// <item><see cref="InstancePath"/> - the hierarchy path of the module that
    /// contains the access ("top.u_mid.u_leaf"), which is what the RTL Hierarchy
    /// tree shows;</item>
    /// <item><see cref="Uri"/> - the file the access is written in;</item>
    /// <item><see cref="Line"/> / <see cref="Character"/> - where in that file,
    /// zero-based, so a host can select the drive / receive site.</item>
    /// </list>
    ///
    /// <para>
    /// <b>Why both the path and the position.</b> The user asked for two things
    /// when clicking a row: select the node in the RTL Hierarchy <b>and</b>
    /// select the access in the editor. The position alone cannot select a tree
    /// node (several instances share one source file), and the path alone cannot
    /// select the access (a module can drive a signal from many places). One row
    /// therefore carries both, and the form's activate callback returns both host
    /// operations.
    /// </para>
    /// </summary>
    public sealed class ConnectionCheckEndpoint
    {
        /// <summary>
        /// <see cref="ConnectionCheckEndpointKind.Driver"/> or
        /// <see cref="ConnectionCheckEndpointKind.Receiver"/>.
        /// </summary>
        public string Kind { get; init; } = ConnectionCheckEndpointKind.Receiver;

        /// <summary>
        /// Hierarchy path of the module containing the access
        /// ("top.u_mid.u_leaf"), or empty when the access is at the file's top
        /// level. This is the same shape the RTL Hierarchy shows, so a host can
        /// select the node without translating anything.
        /// </summary>
        public string InstancePath { get; init; } = "";

        /// <summary>
        /// Instance path as name segments from <see cref="BaseUri"/>'s file root.
        ///
        /// <para>
        /// This is the hierarchy tree's own addressing scheme (the same pair
        /// <c>rtl/hierarchy</c> reports as <c>parentUri</c> /
        /// <c>instancePathSegments</c>), so the host can hand it straight back to
        /// the tree instead of parsing <see cref="InstancePath"/>.
        /// </para>
        /// </summary>
        public IReadOnlyList<string> InstancePathSegments { get; init; } = Array.Empty<string>();

        /// <summary>
        /// URI of the file the instance path chain starts at (the file the RTL
        /// Hierarchy listed the node from). Equal to <see cref="Uri"/> for a
        /// top-level access.
        /// </summary>
        public string? BaseUri { get; init; }

        /// <summary>URI of the file the access is written in.</summary>
        public string Uri { get; init; } = "";

        /// <summary>Display name of <see cref="Uri"/> (the file name).</summary>
        public string FileName { get; init; } = "";

        /// <summary>Zero-based line of the access.</summary>
        public int Line { get; init; }

        /// <summary>Zero-based character of the access.</summary>
        public int Character { get; init; }

        /// <summary>
        /// Length in characters of the identifier at this access, so a host can
        /// SELECT the word instead of only placing a caret in front of it.
        /// </summary>
        /// <remarks>
        /// Zero means "not known" (a host then reveals the position only). The
        /// parser records the reference's own length, so this is the exact word
        /// the trace followed - not a length re-derived from the text.
        /// </remarks>
        public int Length { get; init; }

        /// <summary>
        /// How the signal is driven / read here, as one short phrase:
        /// "assign", "always_ff", "output port", "input port", "used", ...
        ///
        /// <para>
        /// This is the row's label, so it has to say <b>what</b> the access is,
        /// not only where it is: two rows of the same file are otherwise
        /// indistinguishable.
        /// </para>
        /// </summary>
        public string Description { get; init; } = "";

        /// <summary>The signal name as written at this access.</summary>
        public string SignalName { get; init; } = "";

        /// <summary>
        /// The palette slot the signal name has at this access, so the row can
        /// paint the name the way the editor does (a net is a net, a register is
        /// a register). Null when the parse did not paint it.
        /// </summary>
        public Documents.VerilogColorType? SignalTone { get; init; }

        /// <summary>True for a driver, false for a receiver.</summary>
        public bool IsDriver => Kind == ConnectionCheckEndpointKind.Driver;
    }

    /// <summary>The two sides a connection trace reports.</summary>
    public static class ConnectionCheckEndpointKind
    {
        /// <summary>Something that writes the signal.</summary>
        public const string Driver = "driver";

        /// <summary>Something that reads the signal.</summary>
        public const string Receiver = "receiver";
    }

    /// <summary>
    /// The whole Connection Check result: the traced signal and every place that
    /// drives or reads it, across module boundaries.
    ///
    /// <para>
    /// <b>What "across the hierarchy" means here.</b> The trace starts at the
    /// signal under the caret and follows it through the two ways a signal
    /// crosses a module boundary:
    /// </para>
    ///
    /// <list type="bullet">
    /// <item><b>a port connection</b> - the parent's net is connected to a
    /// child's port, so the child's accesses to that port are accesses to the
    /// parent's net (and the direction decides whether the child drives or
    /// reads it);</item>
    /// <item><b>an output port driving the parent</b> - a child's <c>output</c>
    /// port is a driver of whatever the parent connected it to.</item>
    /// </list>
    ///
    /// <para>
    /// Every visited (block, signal) pair is remembered, so a design that
    /// connects a net to two ports of the same child terminates instead of
    /// looping.
    /// </para>
    /// </summary>
    public sealed class ConnectionCheckModel
    {
        /// <summary>The signal the trace started from.</summary>
        public string SignalName { get; init; } = "";

        /// <summary>Hierarchy path of the module that declares the signal.</summary>
        public string InstancePath { get; init; } = "";

        /// <summary>Every driver, in discovery order.</summary>
        public IReadOnlyList<ConnectionCheckEndpoint> Drivers { get; init; } =
            Array.Empty<ConnectionCheckEndpoint>();

        /// <summary>Every receiver, in discovery order.</summary>
        public IReadOnlyList<ConnectionCheckEndpoint> Receivers { get; init; } =
            Array.Empty<ConnectionCheckEndpoint>();

        /// <summary>
        /// Why the trace is empty (the caret is not on a data object, the file
        /// has not been parsed, ...). Null when there is something to show.
        /// </summary>
        public string? Message { get; init; }
    }
}
