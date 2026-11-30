using SystemVerilogCore.Verilog.DataObjects;
using SystemVerilogCore.Verilog.DataObjects.Arrays;
using SystemVerilogCore.Verilog.DataObjects.DataTypes;
using SystemVerilogCore.Verilog.DataObjects.Nets;
using SystemVerilogCore.Verilog.DataObjects.Variables;
using System;
using System.Collections.Generic;
using System.Text;
using SystemVerilogCore.Documents;

namespace SystemVerilogCore.Verilog.Expressions
{


    /// <summary>
    /// dataobjectへの参照を保持するクラス。
    /// packed arrayはDataTypeに含まれ、Unpackerd ArrayはDataObjectに含まれるため、両方の情報を保持する必要がある。
    /// bit-selectやpart-selectが行われた場合、
    /// </summary>
    public class DataObjectReference : Primary
    {


        protected DataObjectReference() { }


        // DataObject名称
        public required string DatObjectName { get; init; }

        // namespaceパス (例: "parent.child.")
        public string? NameSpacePath { get; set; } = null;


        // DataObject定義への参照
        public DataObjects.DataObject? OrigainalDataObject = null;
        public List<RangeExpression> RangesFromOriginal { get; set; } = new List<RangeExpression>();

        // 参照先DataObject.DefinedDataObjectの部分Clone
        public DataObjects.DataObject? TargetDataObject = null;


        // Structメンバーアクセス時の親Struct変数参照
        // 例: aaa.AA の場合、aaa の AssignedMap を更新する必要がある
        public DataObjects.DataObject? StructParentObject { get; set; } = null;
        public string? StructMemberName { get; set; } = null;


        public override void AppendLabel(SystemVerilogCore.Documents.VerilogLabel label)
        {
            if (!string.IsNullOrEmpty(NameSpacePath))
            {
                label.AppendText(NameSpacePath, VerilogColorType.Normal);
            }

            if (TargetDataObject is Reg || TargetDataObject is Bit || TargetDataObject is Logic)
            {
                label.AppendText(DatObjectName, VerilogColorType.Register);
            }
            else if (TargetDataObject is Net)
            {
                label.AppendText(DatObjectName, VerilogColorType.Net);
            }
            else if (TargetDataObject is DataObjects.Constants.Constants)
            {
                label.AppendText(DatObjectName, VerilogColorType.Parameter);
            }
            else
            {
                label.AppendText(DatObjectName, VerilogColorType.Variable);
            }
        }

        public override void AppendString(StringBuilder stringBuilder)
        {
            stringBuilder.Append(CreateString());
        }

        public override string CreateString()
        {
            SystemVerilogCore.Documents.VerilogLabel label = new SystemVerilogCore.Documents.VerilogLabel();
            AppendLabel(label);
            StringBuilder sb = new StringBuilder();
            if (!string.IsNullOrEmpty(NameSpacePath))
            {
                sb.Append(NameSpacePath);
            }
            sb.Append(DatObjectName);

            foreach(RangeExpression rangeExpression in RangesFromOriginal)
            {
                sb.Append(rangeExpression.CreateString());
            }   
            return sb.ToString();
        }

        public override void AppendRefrencedDataObjects(List<DataObjects.DataObject> referencedObjects)
        {
            if (TargetDataObject == null) return;
            if (!referencedObjects.Contains(TargetDataObject))
            {
                referencedObjects.Add(TargetDataObject);
            }
        }

        public override void AssertAssigned()
        {
            if (OrigainalDataObject == null) return;


            /*
             
             */
            // Structメンバーアクセス (aaa.AA) の場合
            if (StructParentObject != null && StructMemberName != null)
            {
                if (StructParentObject.AssignedMap == null) return;

                if( StructParentObject.DataType is UserDefinedType userDefinedType)
                {
                    if (userDefinedType.OriginalDataType is StructType structType && structType.Members.TryGetValue(StructMemberName, out var member))
                    {
                        long structOffset = 0;
                        foreach (var m in structType.Members.Values)
                        {
                            if (m.Identifier == StructMemberName) break;
                            structOffset += m.DatType.BitWidth ?? 1;
                        }
                        int memberWidth = member.DatType.BitWidth ?? 1;

                        // メンバーのビット範囲をStructのAssignedMapに追加
                        // RangesFromOriginalの内容が空の場合（全メンバーにアクセス）
                        if (RangesFromOriginal.Count == 0)
                        {
                            // メンバーの全ビットがassignされたとみなす
                            StructParentObject.AssignedMap.Assert(structOffset, structOffset + memberWidth - 1);
                        }
                        else
                        {
                            // メンバーのビット範囲を加算
                            foreach (var range in RangesFromOriginal)
                            {
                                if (range is SingleBitRangeExpression singleBit && singleBit.BitIndex != null)
                                {
                                    int bitPos = (int)(structOffset + singleBit.BitIndex);
                                    StructParentObject.AssignedMap.Assert(bitPos, bitPos);
                                }
                                else if (range is AbsoluteRangeExpression absRange)
                                {
                                    if (absRange.MinBitIndex != null && absRange.MaxBitIndex != null)
                                    {
                                        int minPos = (int)(structOffset + absRange.MinBitIndex);
                                        int maxPos = (int)(structOffset + absRange.MaxBitIndex);
                                        StructParentObject.AssignedMap.Assert(minPos,maxPos);
                                    }
                                }
                            }
                        }
                        return;

                    }
                } else if (StructParentObject.DataType is StructType structType && structType.Members.TryGetValue(StructMemberName, out var member))
                { // StructTypeからメンバーのビット位置を取得
                    long structOffset = 0;
                    foreach (var m in structType.Members.Values)
                    {
                        if (m.Identifier == StructMemberName) break;
                        structOffset += m.DatType.BitWidth ?? 1;
                    }
                    int memberWidth = member.DatType.BitWidth ?? 1;

                    // メンバーのビット範囲をStructのAssignedMapに追加
                    // RangesFromOriginalの内容が空の場合（全メンバーにアクセス）
                    if (RangesFromOriginal.Count == 0)
                    {
                        // メンバーの全ビットがassignされたとみなす
                        StructParentObject.AssignedMap.Assert(structOffset, structOffset + memberWidth - 1);
                    }
                    else
                    {
                        // メンバーのビット範囲を加算
                        foreach (var range in RangesFromOriginal)
                        {
                            if (range is SingleBitRangeExpression singleBit && singleBit.BitIndex != null)
                            {
                                int bitPos = (int)(structOffset + singleBit.BitIndex);
                                StructParentObject.AssignedMap.Assert(bitPos, bitPos);
                            }
                            else if (range is AbsoluteRangeExpression absRange)
                            {
                                if (absRange.MinBitIndex != null && absRange.MaxBitIndex != null)
                                {
                                    int minPos = (int)(structOffset + absRange.MinBitIndex);
                                    int maxPos = (int)(structOffset + absRange.MaxBitIndex);
                                    StructParentObject.AssignedMap.Assert(minPos, maxPos);
                                }
                            }
                        }
                    }
                    return;
                }
            }

            // 通常のケース
            if (OrigainalDataObject.AssignedMap == null) return;
            OrigainalDataObject.AssignedMap.Assert(RangesFromOriginal);
        }


        /// <summary>
        /// create DataObject Reference from DataObject
        /// </summary>
        /// <param name="dataObject"></param>
        /// <param name="nameSpace"></param>
        /// <returns></returns>
        public static DataObjectReference Create(DataObjects.DataObject dataObject, NameSpace nameSpace)
        {
            DataObjectReference val = new DataObjectReference()
            {
                DatObjectName = dataObject.Name
            };
            val.TargetDataObject = dataObject;
            if (dataObject is DataObjects.Variables.IntegerVectorValueVariable)
            {
                IntegerVectorValueVariable integerVectorValueVariable = (IntegerVectorValueVariable)dataObject;
                val.BitWidth = integerVectorValueVariable.BitWidth;
            }
            if (dataObject.DefinedReference != null) val.Reference = dataObject.DefinedReference;
            if (dataObject is DataObjects.Constants.Constants)
            {
                val.Constant = true;
            }
            val.SyncContext.PropageteClockDomainFrom(dataObject.SyncContext, val.Reference,nameSpace.BuildingBlock.SameSync);
            return val;
        }

        //public static DataObjectReference? ParseCreate(WordScanner word, NameSpace nameSpace, INamedElement owner, bool assigned)
        //{
        //    return parseCreate(word, nameSpace, owner, assigned, true);
        //}



        //// for foreach parse. get DataObject reference w/o range parse
        //public static DataObjectReference? ParseCreateWoRange(WordScanner word, NameSpace nameSpace, INamedElement owner, bool assigned)
        //{
        //    return parseCreate(word, nameSpace, owner, assigned, false);
        //}

        // Resolves a DataObject registered under a name, tolerating the
        // escaped / non-escaped alias. An escaped identifier such as "\cpu3"
        // may be referenced by its non-escaped name "cpu3" (and vice versa)
        // per IEEE 1800-2017 5.6.1.
        /// <summary>
        /// True when the data object holds a real (floating point) value, which
        /// cannot be bit / part selected (IEEE 1800-2017 6.12).
        /// </summary>
        private static bool isRealVariable(DataObjects.DataObject dataObject)
        {
            DataObjects.DataTypes.IDataType? dataType = dataObject.DataType;
            if (dataType == null) return false;
            if (dataType is DataObjects.DataTypes.UserDefinedType userDefinedType)
            {
                dataType = userDefinedType.OriginalDataType;
            }
            return dataType is DataObjects.DataTypes.RealType;
        }

        /// <summary>
        /// True when the expression is a reference to a real variable (used to
        /// reject a real value as an index, IEEE 1800-2017 6.12).
        /// </summary>
        private static bool isRealExpression(Expressions.Expression? expression)
        {
            if (expression is not DataObjectReference dataObjectReference) return false;
            DataObjects.DataObject? dataObject = dataObjectReference.OrigainalDataObject;
            if (dataObject == null) return false;
            return isRealVariable(dataObject);
        }

        /// <summary>
        /// Reports an error when the index expression inside "[ ... ]" is a real
        /// value. The tokens are parsed with a probe so that the normal range
        /// parse afterwards is unaffected.
        /// </summary>
        private static void reportRealIndexOperand(WordScanner word, NameSpace nameSpace)
        {
            WordScanner probe = word.Clone(false);
            probe.MoveNext(); // [
            Expressions.Expression? indexExpression = Expressions.Expression.ParseCreate(probe, nameSpace);
            bool isReal = isRealExpression(indexExpression);
            probe.Dispose();
            if (isReal)
            {
                word.AddError("a real value shall not be used as an index");
            }
        }

        /// <summary>
        /// Reports a warning when a function / task body references a signal that
        /// is declared OUTSIDE of it without passing it through a port
        /// (IEEE 1800-2017 13.4.1: a function shall not reference a net or
        /// variable declared outside of its scope unless it is passed in as an
        /// argument).
        ///
        /// Excluded from the check:
        ///   - parameters / localparams / genvars (constants, freely usable)
        ///   - class methods (a method may access its class members)
        ///   - prototype / partial (autocomplete) parses
        /// </summary>
        private static void checkOuterSignalReference(
            WordScanner word, NameSpace nameSpace, DataObjects.DataObject dataObject, WordReference? reference)
        {
            if (reference == null) return;
            if (word.Prototype || word.IsPartialParse || word.CompletionContext != null) return;
            if (dataObject is DataObjects.Constants.Constants) return;
            if (dataObject is DataObjects.Variables.Genvar) return;
            if (dataObject is not Net && dataObject is not Variable) return;

            // find the enclosing function / task
            NameSpace? scope = nameSpace;
            NameSpace? enclosing = null;
            while (scope != null)
            {
                if (scope is Function || scope is Task_)
                {
                    enclosing = scope;
                    break;
                }
                scope = scope.Parent;
            }
            if (enclosing == null) return;

            // a randsequence production is registered as a synthetic Function but
            // its body is not a real function scope (it may use the enclosing
            // module's signals)
            if (enclosing is Function productionFunction && productionFunction.IsRandsequenceProduction) return;

            // the signal is local when it is reachable from the current scope
            // without leaving the function / task
            NameSpace? current = nameSpace;
            while (current != null)
            {
                if (current.NamedElements.ContainsKey(dataObject.Name)) return;
                if (current == enclosing) break;
                current = current.Parent;
            }

            // a class method may access the members of its class
            NameSpace? owner = enclosing.Parent;
            while (owner != null)
            {
                if (owner is BuildingBlocks.Class) return;
                owner = owner.Parent;
            }

            if(enclosing is Task_)
            {
                reference.ApplyRule(word.RuleSet.ExternalTaskDataObjectIsReferencedWithoutPort);
            }
            else
            {
                reference.ApplyRule(word.RuleSet.ExternalFunctionDataObjectIsReferencedWithoutPort);
            }
        }

        private static DataObjects.DataObject? GetDataObject(INamedElement owner, string name)
        {
            if (owner.NamedElements.ContainsDataObject(name))
            {
                return (DataObjects.DataObject)owner.NamedElements[name];
            }
            if (name.Length > 0 && name[0] == '\\')
            {
                string alt = name.Substring(1);
                if (alt.Length > 0 && owner.NamedElements.ContainsDataObject(alt))
                {
                    return (DataObjects.DataObject)owner.NamedElements[alt];
                }
            }
            else
            {
                string alt = "\\" + name;
                if (owner.NamedElements.ContainsDataObject(alt))
                {
                    return (DataObjects.DataObject)owner.NamedElements[alt];
                }
            }
            return null;
        }

        /// <summary>
        /// Parse and Create DataObject Reference
        /// </summary>
        /// <param name="word"></param>
        /// <param name="nameSpace">nameSpace is reqired for range expression parse</param>
        /// <param name="owner"></param>
        /// <param name="assigned"></param>
        /// <param name="acceptRange"></param>
        /// <param name="nameSpacePath">Optional namespace path (e.g., "parent.child.")</param>
        /// <returns></returns>
        /// <exception cref="Exception"></exception>
        public static DataObjectReference? ParseCreate(WordScanner word, NameSpace nameSpace, INamedElement owner, bool assigned, bool acceptRange = true, string? nameSpacePath = null)
        {
            DataObjects.DataObject? originalDataObject = GetDataObject(owner, word.Text);
            if (originalDataObject == null) return null;

            DataObjectReference val = new DataObjectReference()
            {
                DatObjectName = originalDataObject.Name,
                NameSpacePath = nameSpacePath
            };
            DataObjects.DataObject originalObject = originalDataObject;
            bool partial = false;

            // Struct member access (e.g. aaa.AA): if the owner is a Struct variable
            // (or a UserDefinedVariable wrapping a StructType), record the parent
            // variable and member name so that AssertAssigned() updates the
            // parent Struct's AssignedMap. This prevents spurious "undriven"
            // notices when all members of a Struct are driven via member access.
            if (owner is DataObjects.DataObject structOwner)
            {
                DataObjects.DataTypes.IDataType? ownerDataType = structOwner.DataType;
                if (ownerDataType is DataObjects.DataTypes.StructType)
                {
                    val.StructParentObject = structOwner;
                    val.StructMemberName = word.Text;
                }
                else if (ownerDataType is DataObjects.DataTypes.UserDefinedType udt
                         && udt.OriginalDataType is DataObjects.DataTypes.StructType)
                {
                    val.StructParentObject = structOwner;
                    val.StructMemberName = word.Text;
                }
            }

            // もともとのdataobject定義を保持
            val.OrigainalDataObject = originalDataObject;

            // TargetDataObjectは部分配列取得のためにCloneされる。(DataTypeも含めDeep Cloneされる)
            val.TargetDataObject = originalDataObject.Clone();
            val.Reference = word.GetReference();

            word.Color(val.TargetDataObject.ColorType);

            // constantの場合は値をコピー
            if (val.TargetDataObject is DataObjects.Constants.Constants)
            {
                DataObjects.Constants.Constants constants = (DataObjects.Constants.Constants)val.TargetDataObject;
                val.Constant = true;
                if (constants.Expression != null)
                {
                    if (constants.Expression.Constant && constants.Expression.Value != null)
                    {
                        val.Value = constants.Expression.Value;
                    }
                    if (constants.Expression.Constant) val.BitWidth = constants.Expression.BitWidth;
                }
            }

            // エラーチェック
            // comment annotationの@discardでdiscardされた後に使用されたエラー
            if (val.TargetDataObject.CommentAnnotation_Discarded)
            {
                word.AddError("Disarded.");
            }
            else
            {
                // 未宣言の変数が使用されたエラー
                if (!word.Prototype && !val.TargetDataObject.Defined)
                {
                    word.AddError("not defined here");
                }
            }

            // a function / task body shall not reference an outer signal
            // without passing it through a port (IEEE 1800-2017 13.4.1)
            checkOuterSignalReference(word, nameSpace, originalDataObject, val.Reference);

            word.MoveNext();

            // parse unpacked dimensions
            // TargetDataObjectのUnpacked ArrayをDataObjectReferenceに移動させる。
            foreach (var unpackedArray in val.TargetDataObject.UnpackedArrays)
            {
                val.UnpackedArrays.Add(unpackedArray.Clone());
            }
            val.TargetDataObject.UnpackedArrays.Clear();


            { // DataObjectReferenceのUnpackedArray数の上限まで、Range表記を処理する。
                int unpackedArrayIndex = 0;
                while (!word.Eof)
                {
                    if (word.Text != "[" | !acceptRange) break;
                    if (val.UnpackedArrays.Count <= unpackedArrayIndex) break;

                    RangeExpression? rangeExpression = RangeExpression.ParseCreate(word, nameSpace);
                    if (rangeExpression == null)
                    {
                        return null;
                    }

                    // 部分UnpackedArrayを生成する。
                    partial = true;
                    if (rangeExpression is SingleBitRangeExpression)
                    {
                        SingleBitRangeExpression singleBitRangeExpression = (SingleBitRangeExpression)rangeExpression;
                        UnPackedArray oldArray = val.UnpackedArrays[unpackedArrayIndex];
                        if (!word.Prototype && oldArray.MaxIndex != null && oldArray.MinIndex != null && singleBitRangeExpression.BitIndex != null)
                        {
                            if (oldArray.MaxIndex < singleBitRangeExpression.BitIndex || oldArray.MinIndex > singleBitRangeExpression.BitIndex)
                            {
                                singleBitRangeExpression.WordReference.AddError("index out of range");
                            }
                        }

                        val.RangesFromOriginal.Add(rangeExpression);
                        //単一のUnpacked Arrayが選択されたので、DataObjectReferenceのUnpackedArrayIndexの次元数を1次元落とす。
                        val.UnpackedArrays.RemoveAt(unpackedArrayIndex);
                    }
                    else
                    {
                        if (rangeExpression is AbsoluteRangeExpression)
                        {
                            AbsoluteRangeExpression absoluteRangeExpression = (AbsoluteRangeExpression)rangeExpression;
                            UnPackedArray oldArray = val.UnpackedArrays[unpackedArrayIndex];
                            if (!word.Prototype)
                            {
                                if (
                                    absoluteRangeExpression.MaxBitIndex != null && absoluteRangeExpression.MinBitIndex != null &&
                                    oldArray.MinIndex != null && oldArray.MaxIndex != null
                                    )
                                {
                                    if (
                                        absoluteRangeExpression.MaxBitIndex < oldArray.MinIndex ||
                                        absoluteRangeExpression.MaxBitIndex > oldArray.MaxIndex ||
                                        absoluteRangeExpression.MinBitIndex < oldArray.MinIndex ||
                                        absoluteRangeExpression.MinBitIndex > oldArray.MaxIndex
                                        )
                                    {
                                        absoluteRangeExpression.WordReference.AddError("index out of range");
                                    }
                                }
                            }
                        }

                        val.UnpackedArrays[unpackedArrayIndex] = new UnPackedArray(rangeExpression.BitWidth);
                        val.RangesFromOriginal.Add(rangeExpression);
                        unpackedArrayIndex++;
                    }
                }
            }

            // parse packed dimensions
            if (val.TargetDataObject.Packable)
            {
                int packedArrayIndex = 0;
                IPackedDataObject ival = (IPackedDataObject)val.TargetDataObject;

                while (!word.Eof)
                {
                    if (word.Text != "[" | !acceptRange)
                    {
                        break;
                    }
                    if (ival.PackedDimensions.Count <= packedArrayIndex) break;

                    // a real value cannot be used as an index (IEEE 1800-2017 6.12)
                    if (!word.Prototype) reportRealIndexOperand(word, nameSpace);

                    RangeExpression? rangeExpression = RangeExpression.ParseCreate(word, nameSpace);
                    if (rangeExpression == null) return null;
                    partial = true;

                    if (rangeExpression is SingleBitRangeExpression)
                    {
                        SingleBitRangeExpression singleBitRangeExpression = (SingleBitRangeExpression)rangeExpression;
                        PackedArray oldArray = ival.PackedDimensions[packedArrayIndex];
                        if (!word.Prototype && oldArray.MaxIndex != null && oldArray.MinIndex != null && singleBitRangeExpression.BitIndex != null)
                        {
                            if (oldArray.MaxIndex < singleBitRangeExpression.BitIndex || oldArray.MinIndex > singleBitRangeExpression.BitIndex)
                            {
                                singleBitRangeExpression.WordReference.AddError("index out of range");
                            }
                        }
                        ival.PackedDimensions.RemoveAt(packedArrayIndex);
                        val.RangesFromOriginal.Add(rangeExpression);
                    }
                    else
                    {
                        ival.PackedDimensions[packedArrayIndex] = new PackedArray(rangeExpression.BitWidth);
                        packedArrayIndex++;
                        val.RangesFromOriginal.Add(rangeExpression);
                    }
                }
            }

            // partial select
            if (val.TargetDataObject is IPartSelectableDataObject)
            {
                var ival = (IPartSelectableDataObject)val.TargetDataObject;
                if (ival.PartSelectable)
                {
                    IDataType? partSel = ival.ParsePartSelect(word, nameSpace);
                    //                         val.RangesFromOriginal.Add(rangeExpression);

                    if (partSel != null)
                    {
                        val.TargetDataObject = DataObjects.Variables.Variable.Create(originalObject.Name, partSel);
                        val.BitWidth = val.TargetDataObject.BitWidth;
                    }
                }
            }


            // index / range select of associative array / dynamic array / queue
            // (e.g. arraya[ 0 ], q[$], q[0:$-1]) these array kinds do not register
            // their index dimension into UnpackedArrays, so the "[ ... ]" usage
            // needs an explicit parse path here. RangeExpression.ParseCreate handles
            // both single index ([ expr ]) and range slice ([ e1 : e2 ] / [ e +: w ]
            // / [ e -: w ]) forms.
            while (word.Text == "[" && !word.Eof && acceptRange &&
                   (val.TargetDataObject is DataObjects.Arrays.AssociativeArray ||
                    val.TargetDataObject is DataObjects.Arrays.DynamicArray ||
                    val.TargetDataObject is DataObjects.Arrays.Queue))
            {
                Expressions.RangeExpression? rangeExpression = Expressions.RangeExpression.ParseCreate(word, nameSpace);
                if (rangeExpression == null)
                {
                    word.AddError("illegal index expression");
                    word.SkipToKeywords(new List<string> { "]", ";" });
                    if (word.Text == "]") word.MoveNext();
                    break;
                }
                val.RangesFromOriginal.Add(rangeExpression);
                partial = true;
            }

            // It is illegal to bit / part select a real variable
            // (IEEE 1800-2017 6.12). handle it before the generic range
            // handling so that the report is explicit.
            if (word.Text == "[" && !word.Eof && acceptRange && isRealVariable(originalObject))
            {
                word.AddError("illegal bit select on real type");
                word.SkipToKeywords(new List<string> { "]", ";" });
                if (word.Text == "]") word.MoveNext();
            }


            // acceptRange check is required: ForeachStatement parses the array identifier
            // with acceptRange=false and handles "[ loop_variables ]" itself
            // (e.g. foreach(test[i]) on a string array must not consume "[i]" as bit-select)
            while (word.Text == "[" && !word.Eof && acceptRange && originalObject is DataObjects.Variables.String)
            {
                RangeExpression? rangeExpression = RangeExpression.ParseCreate(word, nameSpace);
                if (rangeExpression is not SingleBitRangeExpression)
                {
                    word.AddError("illegal range");
                    break;
                }
                val.TargetDataObject = DataObjects.Variables.Byte.Create(originalObject.Name, DataObjects.DataTypes.ByteType.Create(false));
                val.RangesFromOriginal.Add(rangeExpression);
                break;
            }

            while (word.Text == "[" && !word.Eof && acceptRange)
            {
                // Sequence/property repetition operators start with "[*", "[+",
                // "[=" or "[->" (IEEE 1800-2017 16.9). These are NOT bit/part
                // selects and must be left for the sequence parser (SequenceExpr)
                // to consume. Peek the next token without consuming the "[".
                {
                    WordScanner probe = word.Clone(false);
                    probe.MoveNext(); // [
                    bool isSequenceRepetition =
                        probe.Text == "*" || probe.Text == "+" || probe.Text == "=" || probe.Text == "-" || probe.Text == "->";
                    probe.Dispose();
                    if (isSequenceRepetition) break;
                }
                word.AddError("illegal range");
                word.SkipToKeywords(new List<string> { "]", ";" });
                if (word.Text == "]") word.MoveNext();
            }

            //// parse ranges
            //if (word.GetCharAt(0) == '[' && acceptRange)
            //{
            //    if (!parseRange(word, nameSpace, val)) return null;
            //}
            //else
            {   // w/o range
                if (originalDataObject is DataObjects.Variables.IntegerVectorValueVariable || originalDataObject is Net)
                {
                    //var original = dataObject as DataObjects.Variables.IntegerVectorValueVariable;
                    //if (original == null) throw new Exception();
                    val.BitWidth = val.TargetDataObject.BitWidth;
                }
                else if (originalDataObject is DataObjects.Constants.Parameter)
                {
                    //                    var constants = (DataObjects.Constants.Parameter)originalDataObject;
                    //                    if (constants.Expression != null)
                    //                    {
                    //                        val.Value = constants.Expression.Value;
                    ////                        val.BitWidth = constants.Expression.BitWidth;
                    //                    }
                }
                else if (originalDataObject is Net)
                {
                    if (((Net)originalDataObject).BitWidth != null) val.BitWidth = ((Net)originalDataObject).BitWidth;
                    else val.BitWidth = 1;
                }
                else if (originalDataObject is DataObjects.Variables.Genvar)
                {
                    val.Constant = true;
                }
                else if(originalDataObject is UserDefinedVariable userDefinedVariable)
                {
                    val.BitWidth = userDefinedVariable.BitWidth;
                }
            }

            foreach (UnPackedArray unPackedArray in val.UnpackedArrays)
            {
                val.BitWidth = val.BitWidth * unPackedArray.Size;
            }
            if (word.CompletionContext != null)
            {
                // do not update reference lists @ code completion partial parse
                // (val.Reference points into the partial-parse document, so
                // adding it here would pollute the shared data object)
            }
            else if (assigned)
            {
                // bit / part select への代入 ("assign a[0] = ...") も
                // AssignedReferences に記録する。以前は partial を除外して
                // いたが、読み出し側 (else 分岐) は partial でも
                // UsedReferences に記録しており非対称だった。除外すると
                // 右クリックの "assigned" 参照ジャンプ / LSP references に
                // bit-select への代入箇所が現れない。
                originalObject.AssignedReferences.Add(val.Reference);
            }
            else
            {
                originalObject.UsedReferences.Add(val.Reference);
            }

            // For Struct member access (e.g. aaa.AA = 0; or if (aaa.AA)),
            // also register the parent Struct variable as referenced so that
            // "unused" notices are not raised on the parent Struct.
            // The parent's AssignedMap is updated separately via
            // AssertAssigned() through val.StructParentObject.
            if (word.CompletionContext == null && val.StructParentObject != null && val.Reference != null)
            {
                val.StructParentObject.UsedReferences.Add(val.Reference);
            }

            val.SyncContext.PropageteClockDomainFrom(originalObject.SyncContext, val.Reference,nameSpace.BuildingBlock.SameSync);
            return val;
        }

        public override SyncContext SyncContext
        {
            get
            {
                if (TargetDataObject == null) return new SyncContext();
                return TargetDataObject.SyncContext;
            }
        }


    }
}
