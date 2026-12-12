using System;
using System.Collections.Generic;
using System.Threading;

namespace SystemVerilogCore.Verilog
{
    /// <summary>
    /// A project-wide name space that maps a declaration name to the file that
    /// declared it.
    ///
    /// <para>
    /// The parser registers top-level declarations here as it parses
    /// (<c>DefinitionNameSpace</c> for modules / interfaces / programs /
    /// primitives, <c>PackageNameSpace</c> for packages, <c>UnitNameSpace</c>
    /// for root-level classes and other compilation-unit-scope names). A later
    /// parse then resolves a name by asking the same table for the declaring
    /// file and reading that file's parse result.
    /// </para>
    ///
    /// <para>
    /// The table holds files weakly: a file that has been closed and collected
    /// simply disappears, so lookups read as "not registered" rather than
    /// keeping every parsed file alive for as long as the project is open.
    /// </para>
    ///
    /// <para>
    /// <b>How the file is used.</b> Only two things are needed from it: its parse
    /// result (to read the declared element back) and its identity (so a host
    /// can reach the same file again). Both are expressed as the UI-free
    /// <see cref="IVerilogNameSpaceFile"/> contract, which is what lets this
    /// type live in the UI-free assembly. The editor's
    /// <c>Data.VerilogFile</c> implements that contract by delegating to its own
    /// parse result, so the editor keeps its <c>ITextFile</c> base.
    /// </para>
    ///
    /// <para>
    /// <b>The lock never spans a call into the file.</b>
    /// <see cref="IVerilogNameSpaceFile.FindRootNamedElement"/> reads the file's
    /// parse result, and asking an unparsed file for one <b>parses it</b>. A
    /// parse ends in <c>VerilogParser.RegisterRootElements</c> →
    /// <see cref="Register"/>, i.e. it asks for the <b>write</b> lock on this
    /// very name space. Holding the read lock across that call therefore
    /// re-enters the lock from the inside:
    /// </para>
    ///
    /// <list type="bullet">
    /// <item>on the same thread the policy below
    /// (<see cref="LockRecursionPolicy.NoRecursion"/>) turns it into a
    /// <c>LockRecursionException</c>, which aborts the enclosing parse
    /// half-way;</item>
    /// <item>across threads it is a plain deadlock - this thread waits for the
    /// file's build lock while the parsing thread waits for the write lock it
    /// is holding.</item>
    /// </list>
    ///
    /// <para>
    /// This is not hypothetical: a <c>// @project &lt;name&gt;</c> instantiation
    /// resolves through this name space
    /// (<c>ModuleInstantiation</c> asks the <b>target</b> project's
    /// <c>DefinitionNameSpace</c> for the module), so resolving the dependency
    /// is what builds it - inside the lookup. Every reader therefore takes the
    /// lock only long enough to <b>copy the file reference out</b> of the table,
    /// and calls <see cref="IVerilogNameSpaceFile.FindRootNamedElement"/> (or a
    /// caller-supplied predicate) after releasing it.
    /// </para>
    /// </summary>
    public class RegisterNameSpace<T> : IVerilogNameSpace where T : class
    {
        // ---- IVerilogNameSpace (non-generic view) -------------------------
        // The settings contract carries the name spaces without naming their
        // element type; parse sites narrow the result back to T.

        object? IVerilogNameSpace.GetElement(string name) => Get(name);

        IVerilogNameSpaceFile? IVerilogNameSpace.GetDeclaringFile(string name) => GetFile(name);

        List<string> IVerilogNameSpace.GetNameList(Func<object, bool> isMatched) =>
            GetNameList(element => isMatched(element));

        // Thread-safe access using ReaderWriterLockSlim
        private readonly ReaderWriterLockSlim accessLock =
            new ReaderWriterLockSlim(LockRecursionPolicy.NoRecursion);

        // Declaration name -> declaring file (held weakly).
        private readonly WeakReferenceDictionary<string, IVerilogNameSpaceFile> fileTable =
            new WeakReferenceDictionary<string, IVerilogNameSpaceFile>();

        /// <summary>
        /// Records that <paramref name="buildingBlockName"/> is declared in
        /// <paramref name="file"/>.
        /// </summary>
        public void Register(string buildingBlockName, T buildingBlock, IVerilogNameSpaceFile? file)
        {
            if (file == null)
            {
                if (System.Diagnostics.Debugger.IsAttached) System.Diagnostics.Debugger.Break();
                return;
            }

            accessLock.EnterWriteLock();
            try
            {
                fileTable.Register(buildingBlockName, file);
            }
            finally
            {
                accessLock.ExitWriteLock();
            }
        }

        /// <summary>
        /// The file that declared <paramref name="name"/>, or null when the name
        /// is unknown or the file has been collected.
        /// </summary>
        /// <remarks>
        /// Safe to hold across the lock: this only reads the weak table and
        /// returns the reference, it never asks the file for anything.
        /// </remarks>
        public IVerilogNameSpaceFile? GetFile(string name)
        {
            accessLock.EnterReadLock();
            try
            {
                return _GetFile(name);
            }
            finally
            {
                accessLock.ExitReadLock();
            }
        }

        private IVerilogNameSpaceFile? _GetFile(string name)
        {
            return fileTable.GetItem(name);
        }

        /// <summary>
        /// Every registered name whose declaration matches
        /// <paramref name="isMatched"/>.
        /// </summary>
        /// <remarks>
        /// The predicate is a caller-supplied filter over the declared elements
        /// (<c>e =&gt; e is Module</c>, <c>e =&gt; e is Class</c>, ...), and it
        /// is applied to elements that were resolved by <b>reading each
        /// declaring file's parse result</b>. For a file that has not been
        /// parsed yet that read is a parse, and a parse registers its
        /// declarations right back into this name space. Running it under the
        /// read lock is the re-entrancy described on the type: it must happen
        /// after the lock is released, so the files are resolved first and the
        /// predicate is applied to that snapshot.
        /// </remarks>
        public List<string> GetNameList(Func<T, bool> isMatched)
        {
            // Copy the keys out first, then resolve each name WITHOUT the lock:
            // Get calls into the file, which may parse it (see the type notes).
            List<string> keys;
            accessLock.EnterReadLock();
            try
            {
                keys = fileTable.KeyList();
            }
            finally
            {
                accessLock.ExitReadLock();
            }

            List<string> results = new List<string>();
            foreach (string key in keys)
            {
                T? target = Get(key);
                if (target == null) continue;
                if (isMatched(target)) results.Add(key);
            }
            return results;
        }

        /// <summary>
        /// Resolves <paramref name="name"/> to its declared element, or null.
        /// </summary>
        /// <remarks>
        /// <b>The file is read outside the lock.</b>
        /// <see cref="IVerilogNameSpaceFile.FindRootNamedElement"/> may parse the
        /// declaring file, and that parse registers its declarations back into
        /// this name space (<see cref="Register"/>) - so calling it while holding
        /// the read lock re-enters the lock. Only the table lookup happens under
        /// the lock; the reference is then resolved with the lock released.
        /// </remarks>
        public T? Get(string name)
        {
            // Lock only for the table lookup, then release before touching the
            // file: FindRootNamedElement can run a whole parse.
            IVerilogNameSpaceFile? file = GetFile(name);
            if (file == null) return null;

            return file.FindRootNamedElement(name) as T;
        }
    }
}
