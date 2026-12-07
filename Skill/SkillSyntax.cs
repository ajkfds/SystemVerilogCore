using System.Collections.Generic;

namespace SystemVerilogCore.Skill
{
    /// <summary>
    /// What kind of scope a <see cref="SkillScope"/> is.
    ///
    /// <para>
    /// This is the whole of SKILL's scoping vocabulary that completion needs:
    /// the file, a function body, and the two forms that introduce local
    /// variables. Anything else (a <c>when</c>, a <c>case</c> branch, a
    /// <c>progn</c>) does not open a scope in SKILL.
    /// </para>
    /// </summary>
    public enum SkillScopeKind
    {
        /// <summary>The whole file.</summary>
        File,

        /// <summary>
        /// A function body: <c>(procedure (a b) ...)</c> or
        /// <c>(defun name (a b) ...)</c>. Parameters are bindings here.
        /// </summary>
        Function,

        /// <summary><c>(let ((a 1) (b 2)) ...)</c> - the bindings are local to the body.</summary>
        Let,

        /// <summary><c>(foreach (x list) ...)</c> - <c>x</c> is bound for the body.</summary>
        Foreach,

        /// <summary>
        /// A <c>defclass</c> / <c>defstruct</c> body, where the slot names are
        /// members rather than variables. Kept distinct because a slot is reached
        /// through an instance (<c>obj-&gt;slot</c>), not by bare name.
        /// </summary>
        Class
    }

    /// <summary>
    /// One named thing the parser found, with the scope it lives in.
    ///
    /// <para>
    /// <b>Why a class and not an interface.</b> This assembly's rule is that an
    /// interface needs a second implementation; there is one kind of binding
    /// here, so it is a class (see <c>SystemVerilogCore/README.md</c>).
    /// </para>
    /// </summary>
    public sealed class SkillBinding
    {
        public SkillBinding(string name, SkillScope? owner, int index)
        {
            Name = name;
            Owner = owner;
            Index = index;
        }

        /// <summary>The bound name.</summary>
        public string Name { get; }

        /// <summary>
        /// The scope the name is visible in, or null for a member (a class slot,
        /// which is reached through an instance rather than by bare name).
        /// </summary>
        public SkillScope? Owner { get; }

        /// <summary>Offset of the name where it is bound.</summary>
        public int Index { get; }

        /// <summary>
        /// The expression text this name was bound to, when there was one
        /// (<c>(setq I0 dbGetInstByName("I0"))</c> records
        /// <c>dbGetInstByName("I0")</c>).
        ///
        /// <para>
        /// This is what a later stage reads to answer "which netlist instance is
        /// this variable?". The parser does not interpret it - it only keeps the
        /// text, because interpreting it would mean knowing Virtuoso's API, which
        /// belongs in data, not here.
        /// </para>
        /// </summary>
        public string? ValueText { get; init; }

        /// <summary>Kind of the binding, for a host that wants to distinguish a parameter from a variable.</summary>
        public SkillBindingKind Kind { get; init; }

        public override string ToString() => Name;
    }

    /// <summary>Why a name exists, so a host can pick an icon / completion kind.</summary>
    public enum SkillBindingKind
    {
        /// <summary>Assigned with <c>setq</c> / <c>=</c>.</summary>
        Variable,

        /// <summary>A function parameter (or a <c>let</c> / <c>foreach</c> binding).</summary>
        Local,

        /// <summary>A function name (<c>procedure</c> / <c>defun</c>).</summary>
        Function,

        /// <summary>A class / struct slot, reached through an instance.</summary>
        Slot
    }

    /// <summary>
    /// One lexical scope: the file, a function body, or a <c>let</c> /
    /// <c>foreach</c> body.
    ///
    /// <para>
    /// Scopes form a tree via <see cref="Parent"/>, and each owns the names
    /// declared directly in it. Lookup walks outward, which is exactly SKILL's
    /// own rule.
    /// </para>
    /// </summary>
    public sealed class SkillScope
    {
        private readonly Dictionary<string, SkillBinding> _bindings = new(System.StringComparer.Ordinal);
        private readonly List<SkillScope> _children = new();
        private readonly List<SkillBinding> _order = new();

        public SkillScope(SkillScopeKind kind, SkillScope? parent, int start, int end)
        {
            Kind = kind;
            Parent = parent;
            Start = start;
            End = end;
        }

        public SkillScopeKind Kind { get; }

        /// <summary>Enclosing scope, or null for the file scope.</summary>
        public SkillScope? Parent { get; }

        /// <summary>Offset where the scope's body starts.</summary>
        public int Start { get; internal set; }

        /// <summary>Offset one past the scope's body (exclusive).</summary>
        public int End { get; internal set; }

        /// <summary>Names declared directly in this scope, in declaration order.</summary>
        public IReadOnlyList<SkillBinding> Bindings => _order;

        /// <summary>Nested scopes.</summary>
        public IReadOnlyList<SkillScope> Children => _children;

        /// <summary>
        /// For <see cref="SkillScopeKind.Class"/>, the class name; otherwise null.
        /// </summary>
        public string? ClassName { get; internal set; }

        internal void AddBinding(SkillBinding binding)
        {
            // Last write wins, matching SKILL's own behaviour: a second setq on
            // the same name replaces the value rather than shadowing it.
            if (_bindings.ContainsKey(binding.Name))
            {
                _bindings[binding.Name] = binding;
                for (int i = 0; i < _order.Count; i++)
                {
                    if (_order[i].Name == binding.Name)
                    {
                        _order[i] = binding;
                        return;
                    }
                }
                return;
            }

            _bindings[binding.Name] = binding;
            _order.Add(binding);
        }

        internal void AddChild(SkillScope child) => _children.Add(child);

        /// <summary>True when <paramref name="index"/> falls inside this scope's body.</summary>
        public bool Contains(int index) => index >= Start && index < End;

        /// <summary>
        /// The name <paramref name="name"/> as seen from this scope: this scope
        /// first, then outward. Null when nothing declares it.
        /// </summary>
        public SkillBinding? Find(string name)
        {
            for (SkillScope? scope = this; scope != null; scope = scope.Parent)
            {
                if (scope._bindings.TryGetValue(name, out SkillBinding? found)) return found;
            }
            return null;
        }

        public override string ToString() => Kind + "[" + Start + ".." + End + ")";
    }

    /// <summary>
    /// A whole parsed SKILL file: every scope, every binding, and the identifier
    /// chains the parser saw.
    /// </summary>
    public sealed class SkillDocument
    {
        public SkillDocument(
            IReadOnlyList<SkillToken> tokens,
            SkillScope root,
            IReadOnlyList<SkillReference> references)
        {
            Tokens = tokens;
            Root = root;
            References = references;
        }

        /// <summary>Every token, including comments, ending with <see cref="SkillTokenKind.End"/>.</summary>
        public IReadOnlyList<SkillToken> Tokens { get; }

        /// <summary>The file scope (always present, even for an empty file).</summary>
        public SkillScope Root { get; }

        /// <summary>
        /// Identifier chains the parser resolved, in source order. A chain is what
        /// a hierarchical access looks like: <c>I0.I1-&gt;port</c> contributes
        /// <c>["I0","I1"]</c>.
        /// </summary>
        public IReadOnlyList<SkillReference> References { get; }

        /// <summary>
        /// The innermost scope containing <paramref name="index"/>. Never null:
        /// a position outside every nested scope falls back to the file scope.
        /// </summary>
        public SkillScope ScopeAt(int index)
        {
            SkillScope current = Root;
            while (true)
            {
                SkillScope? next = null;
                foreach (SkillScope child in current.Children)
                {
                    if (child.Contains(index))
                    {
                        next = child;
                        break;
                    }
                }
                if (next == null) return current;
                current = next;
            }
        }

        /// <summary>
        /// Every name visible at <paramref name="index"/>, innermost first, with
        /// duplicates collapsed to the innermost declaration.
        /// </summary>
        public IReadOnlyList<SkillBinding> VisibleNamesAt(int index)
        {
            List<SkillBinding> result = new();
            HashSet<string> seen = new(System.StringComparer.Ordinal);
            for (SkillScope? scope = ScopeAt(index); scope != null; scope = scope.Parent)
            {
                foreach (SkillBinding binding in scope.Bindings)
                {
                    if (seen.Add(binding.Name)) result.Add(binding);
                }
            }
            return result;
        }
    }

    /// <summary>
    /// One hierarchical access the parser saw: <c>I0.I1-&gt;name</c> is the chain
    /// <c>["I0","I1"]</c> ending in a slot access.
    ///
    /// <para>
    /// The parser records these so a later stage can answer "which netlist
    /// instance does <c>I0</c> mean?" without re-scanning the text. It does not
    /// resolve them itself.
    /// </para>
    /// </summary>
    public sealed class SkillReference
    {
        public SkillReference(
            IReadOnlyList<string> segments, int start, int end, int slotAccessFrom = -1)
        {
            Segments = segments;
            Start = start;
            End = end;
            SlotAccessFrom = slotAccessFrom;
        }

        /// <summary>
        /// The dotted segments, outermost first (<c>["I0","I1"]</c>).
        ///
        /// <para>
        /// A slot access is included as the last segment; see
        /// <see cref="SlotAccessFrom"/> to tell the two apart.
        /// </para>
        /// </summary>
        public IReadOnlyList<string> Segments { get; }

        /// <summary>
        /// Index of the first segment reached through <c>-&gt;</c> rather than
        /// <c>.</c>, or -1 when every segment was reached with <c>.</c>.
        ///
        /// <para>
        /// <c>I0.I1-&gt;name</c> gives segments <c>["I0","I1","name"]</c> and
        /// <c>SlotAccessFrom == 2</c>: <c>I0</c> and <c>I1</c> are hierarchy
        /// steps, <c>name</c> is a slot of <c>I1</c>. A consumer resolving the
        /// chain against a netlist therefore uses
        /// <c>Segments[0..SlotAccessFrom]</c> as the instance path.
        /// </para>
        /// </summary>
        public int SlotAccessFrom { get; }

        /// <summary>
        /// The instance path: every segment before the first slot access.
        /// For <c>I0.I1-&gt;name</c> this is <c>["I0","I1"]</c>.
        /// </summary>
        public IReadOnlyList<string> InstanceSegments
        {
            get
            {
                if (SlotAccessFrom < 0) return Segments;
                List<string> result = new(SlotAccessFrom);
                for (int i = 0; i < SlotAccessFrom && i < Segments.Count; i++)
                {
                    result.Add(Segments[i]);
                }
                return result;
            }
        }

        /// <summary>Offset of the first segment.</summary>
        public int Start { get; }

        /// <summary>Offset one past the last segment (exclusive).</summary>
        public int End { get; }

        public override string ToString() => string.Join(".", Segments);
    }
}
