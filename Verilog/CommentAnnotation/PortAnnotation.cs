using SystemVerilogCore.Documents;
namespace SystemVerilogCore.Verilog.CommentAnnotation
{
    public static class PortAnnotation
    {
        public static void ParsePreComment(WordScanner word, NameSpace nameSpace, Verilog.DataObjects.Port? port, ref string? portGroup)
        {
            //if (word.Prototype) return;
            string commentText = word.GetPreviousComment();
            if (!commentText.Contains("@")) return;
            var comment = word.GetPreviousCommentScanner();

            if (!commentText.Contains(word.ProjectProperty.AnnotationCommands.PortGroup)) return;

            while (!comment.EOC)
            {
                if (comment.Text == word.ProjectProperty.AnnotationCommands.PortGroup)
                {
                    pasePortGroup(comment, nameSpace, ref portGroup, word.ProjectProperty);
                    return;
                }
                else
                {
                    comment.MoveNext();
                }

            }
        }


        /// <summary>
        /// Check for comment annotations
        /// </summary>
        public static void ParsePostComment(WordScanner word, NameSpace nameSpace, Verilog.DataObjects.Port? port)
        {
            //if (word.Prototype) return;

            string commentText = word.GetPreviousComment();
            if (!commentText.Contains("@")) return;

            var comment = word.GetPreviousCommentScanner();
            while (!comment.EOC)
            {
                if (!comment.Text.StartsWith("@"))
                {
                    comment.MoveNext();
                    continue;
                }

                if (port != null)
                {
                    if (comment.Text.Contains(word.ProjectProperty.AnnotationCommands.Synchronized))
                    {
                        parseSyncAnnotation(comment, nameSpace, port, word.ProjectProperty);
                        break;
                    }
                    else if (comment.Text.Contains(word.ProjectProperty.AnnotationCommands.Clock))
                    {
                        parseClockAnnotation(comment, nameSpace, port, word.ProjectProperty);
                        break;
                    }
                    else if (comment.Text.Contains(word.ProjectProperty.AnnotationCommands.Reset))
                    {
                        parseResetAnnotation(comment, nameSpace, port, word.ProjectProperty);
                        break;
                    }
                    else
                    {
                        comment.MoveNext();
                    }
                }
                else
                {
                    comment.MoveNext();
                }
            }

        }
        private static void pasePortGroup(CommentScanner comment, NameSpace nameSpace, ref string? portGroup, VerilogProjectSettings projectProperty)
        {
            comment.Color(VerilogColorType.CommentAnnotation);

            if (projectProperty.AnnotationKeyValueDelimiter != "")
            {
                comment.MoveNext();
                // The delimiter is a PROJECT setting: comparing against a literal
                // ":" here made a configured delimiter silently ineffective for
                // this annotation only (the other readers already honoured it).
                if (comment.Text != projectProperty.AnnotationKeyValueDelimiter) return;
                comment.Color(VerilogColorType.CommentAnnotation);
            }

            comment.MoveNextUntilEol(); // the delimiter
            comment.Color(VerilogColorType.CommentAnnotation);

            portGroup = comment.Text;
        }

        private static void parseSyncAnnotation(CommentScanner comment, NameSpace nameSpace, Verilog.DataObjects.Port port, VerilogProjectSettings projectProperty)
        {
            comment.Color(VerilogColorType.CommentAnnotation);
            comment.MoveNext();

            if (projectProperty.AnnotationKeyValueDelimiter != "")
            {
                if (comment.Text == projectProperty.AnnotationKeyValueDelimiter)
                {
                    comment.Color(VerilogColorType.CommentAnnotation);
                    comment.MoveNext(); // the delimiter
                }
                else
                {
                    return;
                }
            }


            while (!comment.EOC)
            {
                string syncTarget = comment.Text;
                if (syncTarget == "clock")
                {
                    port.AppendAnnotation("clock", "");
                    if (port.DataObject != null) port.DataObject.SyncContext.AssignToClock();
                    comment.Color(VerilogColorType.CommentAnnotation);
                    comment.MoveNext();
                    return;
                }
                if (syncTarget == "reset")
                {
                    port.AppendAnnotation("reset", "");
                    if (port.DataObject != null) port.DataObject.SyncContext.AssignToReset();
                    comment.Color(VerilogColorType.CommentAnnotation);
                    comment.MoveNext();
                    return;
                }

                if (!nameSpace.BuildingBlock.NamedElements.ContainsDataObject(syncTarget))
                {
                    break;
                }
                port.AppendAnnotation("sync", syncTarget);
                if (port.DataObject != null) port.DataObject.SyncContext.AddClockDomain(syncTarget, port.DefinitionReference,nameSpace.BuildingBlock.SameSync);
                comment.Color(VerilogColorType.CommentAnnotation);
                comment.MoveNext();

                if (comment.Text != ",") break;
                comment.MoveNext(); // ,

                if (comment.Text.StartsWith("@")) break;
            }
        }

        private static void parseClockAnnotation(CommentScanner comment, NameSpace nameSpace, Verilog.DataObjects.Port port, VerilogProjectSettings projectProperty)
        {
            comment.Color(VerilogColorType.CommentAnnotation);
            comment.MoveNext();
            if (port.DataObject != null) port.DataObject.SyncContext.AssignToClock();

            if (projectProperty.AnnotationKeyValueDelimiter != "")
            {
                if (comment.Text == projectProperty.AnnotationKeyValueDelimiter)
                {
                    comment.Color(VerilogColorType.CommentAnnotation);
                    comment.MoveNext(); // the delimiter
                }
                else
                {
                    port.AppendAnnotation("clock", "");
                    return;
                }
            }

            while (!comment.EOC)
            {
                if (comment.Text == "posedge" || comment.Text == "negedge")
                {
                    port.AppendAnnotation("clock", comment.Text);
                    comment.Color(VerilogColorType.CommentAnnotation);
                    comment.MoveNext();
                }
                else
                {
                    break;
                }

                if (comment.Text != ",") break;
                comment.MoveNext(); // ,

                if (comment.Text.StartsWith("@")) break;
            }
        }

        private static void parseResetAnnotation(CommentScanner comment, NameSpace nameSpace, Verilog.DataObjects.Port port, VerilogProjectSettings projectProperty)
        {
            comment.Color(VerilogColorType.CommentAnnotation);
            if (port.DataObject != null) port.DataObject.SyncContext.AssignToReset();
            comment.MoveNext();
            port.AppendAnnotation("reset", "");
        }

    }
}
