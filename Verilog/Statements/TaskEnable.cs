using SystemVerilogCore.Documents;


namespace SystemVerilogCore.Verilog.Statements
{
    public class TaskEnable : IStatement
    {
        /*
            SystemVerilog IEEE1800-2017
        subroutine_call_statement ::=     subroutine_call ;
                                        | void ' ( function_subroutine_call ) ;
        subroutine_call ::=               tf_call
                                        | system_tf_call
                                        | method_call
                                        | [ std :: ] randomize_call
        tf_call ::=                     ps_or_hierarchical_tf_identifier { attribute_instance } [ ( list_of_arguments ) ]
        list_of_arguments ::=             [ expression ] { , [ expression ] } { , . identifier ( [ expression ] ) }
                                        | .identifier ( [ expression ] ) { , . identifier ( [ expression ] ) }
        ps_or_hierarchical_tf_identifier ::=      [ package_scope ] tf_identifier
                                                | hierarchical_tf_identifier
         
         */


        public required IndexReference BeginIndexReference { get; init; }
        public IndexReference? LastIndexReference { get; set; } = null;
        public string Name { get; protected set; }
        public VerilogColorType ColorType => VerilogColorType.Identifier;
        public NamedElements NamedElements => new NamedElements();
        // task_enable ::= (From Annex A - A.6.9) hierarchical_task_identifier [ ( expression { , expression } ) ] ;

        public void DisposeSubReference()
        {
        }
        public static TaskEnable? ParseCreate(WordScanner word, NameSpace nameSpace, NameSpace taskNameSpace)
        {
            IndexReference beginIndexReference = word.CreateIndexReference();
            Expressions.TaskReference taskReference = Verilog.Expressions.TaskReference.ParseCreate(word, nameSpace, taskNameSpace);
            return ParseCreate(taskReference, word, nameSpace, beginIndexReference);
        }

        public static TaskEnable? ParseCreate(Expressions.TaskReference taskReference, WordScanner word, NameSpace nameSpace, IndexReference? beginIndexReference = null)
        {

            IPortNameSpace task = taskReference.Task;
            return parseCreate(task, word, nameSpace, beginIndexReference);
        }

        private static TaskEnable? parseCreate(IPortNameSpace task, WordScanner word, NameSpace nameSpace, IndexReference? beginIndexReference = null)
        {
            TaskEnable taskEnable = new TaskEnable() { BeginIndexReference = beginIndexReference ?? word.CreateIndexReference() };
            int portCount = 0;

            if (word.Text == "(")
            {
                word.MoveNext();

                // (EOF just after "("): hint for the first argument
                if (word.CompletionContext != null && word.Eof)
                {
                    Expressions.ListOfArguments.AppendArgumentPopupItems( word.CompletionContext, task, 0);
                    return taskEnable;
                }

                while (!word.Eof)
                {
                    Expressions.Expression? expression = null;
                    if (task == null)
                    {   // undefined task
                        expression = Expressions.Expression.ParseCreate(word, nameSpace);
                    }
                    else if (portCount == 0 && task.PortsList.Count == 0 && word.Text == ")")
                    {   // blank ()
                        if (!word.SystemVerilog)
                        {
                            word.AddError("blank () is not acceptable for verilog");
                        }
                        break;
                    }
                    else if (portCount == task.PortsList.Count)
                    {   // next of last portcount
                        word.AddError("too many expressions");
                        return null;
                    }
                    else if (portCount > task.PortsList.Count)
                    {
                        expression = Expressions.Expression.ParseCreate(word, nameSpace);
                    }
                    else
                    {
                        Verilog.DataObjects.Port port = task.PortsList[portCount];
                        if (port.Direction == DataObjects.Port.DirectionEnum.Input)
                        {
                            expression = Expressions.Expression.ParseCreate(word, nameSpace);
                        }
                        else
                        {
                            expression = Expressions.Expression.ParseCreateVariableLValue(word, nameSpace, false);
                        }
                        if (expression == null)
                        {
                            word.AddError("missed expression");
                            word.SkipToKeyword(";");
                            return null;
                        }
                    }

                    // (EOF just after an argument expression): hint for the current argument
                    if (word.CompletionContext != null && word.Eof)
                    {
                        Expressions.ListOfArguments.AppendArgumentPopupItems(word.CompletionContext, task, portCount);
                        return taskEnable;
                    }

                    if (word.Text == ")")
                    {
                        if (task != null && task.Ports.Count != portCount + 1) word.AddError("missing ports.");
                        break;
                    }
                    if (word.Text == ",")
                    {
                        // Step past the comma FIRST, then ask whether the text
                        // ends there. The old order checked word.Eof while the
                        // current token was still the ",", which is never EOF, so
                        // this hint never fired; the loop then landed on the
                        // empty token at the end and exited, showing nothing.
                        word.MoveNext();
                        portCount++;

                        // (EOF just after ","): hint for the next argument
                        if (word.CompletionContext != null && word.Eof)
                        {
                            Expressions.ListOfArguments.AppendArgumentPopupItems(word.CompletionContext, task, portCount);
                            return taskEnable;
                        }
                        continue;
                    }
                    else
                    {
                        word.AddError("illegal expression");
                        return null;
                    }
                }
                if (word.Text == ")") word.MoveNext();
                else word.AddError(") required");
            }
            else
            {
                if (task != null && task.Ports.Count != 0) word.AddError("missing ports.");
            }

            taskEnable.LastIndexReference = word.CreateIndexReferenceBefore();
            if (word.Text == ";")
            {
                word.MoveNext();
            }
            else word.AddError("; required");

            return taskEnable;

        }


    }
}
