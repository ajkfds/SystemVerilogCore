using System;
using System.Collections.Generic;
using System.Text;
using SystemVerilogCore.Parsing;
using SystemVerilogCore.Verilog;
using SystemVerilogCore.Verilog.BuildingBlocks;
using SystemVerilogCore.Verilog.Items;

namespace SystemVerilogCore.Tree
{
    /// <summary>
    /// The <b>shape</b> of what a file node lists in the instance tree, as a
    /// comparable string.
    /// </summary>
    ///
    /// <para>
    /// <b>Why this exists.</b> A host re-parses on every edit, but the tree only
    /// has to be redrawn when the edit changed <b>which instances exist</b>: a
    /// new statement, a renamed signal or a re-flowed port connection leaves the
    /// tree identical, and telling the client "the hierarchy changed" for every
    /// keystroke would make it re-fetch the whole expanded tree per character
    /// typed. Comparing this string before and after a re-parse is what tells
    /// the two apart.
    /// </para>
    ///
    /// <para>
    /// <b>Why it lives here.</b> "Which children does this file have" is a rule
    /// about the parse result, exactly like <see cref="VerilogTreeBuilder"/>'s,
    /// and both hosts have to answer it the same way - so it is stated once, in
    /// the UI-free assembly, instead of being re-derived per host from a
    /// rendered tree.
    /// </para>
    ///
    /// <para>
    /// <b>It is a fingerprint, not display order.</b> The two strings are only
    /// ever compared for equality, so the collections the parser fills in a
    /// dictionary order are sorted here: the same text parsed twice must produce
    /// the same string, or every edit would look structural.
    /// </para>
    public static class VerilogTreeShape
    {
        /// <summary>
        /// A comparable description of the children <paramref name="parsed"/>
        /// puts under its file node, or an empty string when there is no parse
        /// result (an unparsed file lists nothing, so two empty results are the
        /// same shape).
        /// </summary>
        /// <remarks>
        /// The instantiation lists of <b>every</b> building block of the file are
        /// included, not just the block a single-block file lists directly: an
        /// instance node's children come from its own block's instantiations, so
        /// a change inside the second module of a multi-block file has to be
        /// visible here as well.
        /// </remarks>
        public static string DescribeFileChildren(IParsedDocument? parsed)
        {
            if (parsed is not ParsedDocument document || document.Root == null) return string.Empty;

            StringBuilder shape = new();

            // Include headers and imported packages come first, in the order the
            // builder emits them (see VerilogTreeBuilder.BuildChildren).
            List<string> includes = new();
            foreach (Data.VerilogIncludeFile include in document.IncludeFiles.Values)
            {
                if (!string.IsNullOrEmpty(include.Name)) includes.Add(include.Name);
            }
            includes.Sort(StringComparer.Ordinal);
            foreach (string name in includes) shape.Append("include:").Append(name).Append('\n');

            foreach (string packageName in document.ImportedPackages)
            {
                shape.Append("package:").Append(packageName).Append('\n');
            }

            // Building blocks: a ConcurrentDictionary, so the names are sorted
            // before being written (see the class remark).
            List<string> blockNames = new();
            foreach (BuildingBlock block in document.Root.BuildingBlocks.Values)
            {
                if (!string.IsNullOrEmpty(block.Name)) blockNames.Add(block.Name);
            }
            blockNames.Sort(StringComparer.Ordinal);

            foreach (string blockName in blockNames)
            {
                if (!document.Root.BuildingBlocks.TryGetValue(blockName, out BuildingBlock? block)) continue;
                if (block == null) continue;

                shape.Append("block:").Append(block.Name).Append('\n');
                AppendInstantiationShape(shape, block);
            }

            return shape.ToString();
        }

        /// <summary>
        /// Writes one line per instantiation of <paramref name="block"/>.
        /// </summary>
        /// <remarks>
        /// The order is the source order (the parser's insertion order), which is
        /// stable for the same text - and it is what the tree displays, so a
        /// reordered instantiation list is a real change.
        /// </remarks>
        private static void AppendInstantiationShape(StringBuilder shape, BuildingBlock block)
        {
            foreach (IBuildingBlockInstantiation instantiation in block.GetBuildingBlockInstantiations())
            {
                shape.Append("  instance:").Append(instantiation.Name)
                    .Append('=').Append(instantiation.SourceName);

                // An instance array becomes one node per element, so its width is
                // part of the shape.
                if (instantiation is ModuleInstantiation module && module.InstanceRange != null)
                {
                    shape.Append('[').Append(module.InstanceCount).Append(']');
                }

                // The parameter overrides are part of the node's IDENTITY, not
                // just of its content: `child #(.W(4)) u(...)` and `child u(...)`
                // are two different nodes with different children (the
                // overridden width changes the generate branches below). The
                // builder keys a node by them, so changing an override replaces
                // the node and the tree has to be redrawn.
                AppendOverrideShape(shape, instantiation.ParameterOverrides);

                shape.Append('\n');
            }
        }

        /// <summary>
        /// Writes the parameter overrides of one instantiation, sorted so the
        /// same text always produces the same string.
        /// </summary>
        private static void AppendOverrideShape(
            StringBuilder shape,
            Dictionary<string, Verilog.Expressions.Expression>? overrides)
        {
            if (overrides == null || overrides.Count == 0) return;

            List<string> entries = new(overrides.Count);
            foreach (KeyValuePair<string, Verilog.Expressions.Expression> pair in overrides)
            {
                // ConstantValueString is the same form the instance cache key
                // uses (ParsedDocument.KeyGenerator), so "same key" and "same
                // shape" agree on what an override is worth.
                entries.Add(pair.Key + "=" + pair.Value.ConstantValueString());
            }
            entries.Sort(StringComparer.Ordinal);

            shape.Append(" #(");
            for (int i = 0; i < entries.Count; i++)
            {
                if (i > 0) shape.Append(',');
                shape.Append(entries[i]);
            }
            shape.Append(')');
        }
    }
}
