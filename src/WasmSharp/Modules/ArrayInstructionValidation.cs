using WasmSharp.Exceptions;
using WasmSharp.Instructions;

namespace WasmSharp.Modules;

/// <summary>
/// 指定位置の配列命令に対する型検証
/// </summary>
/// <param name="byteOffset">命令のバイト位置</param>
/// <param name="sectionId">命令を含むセクションのID</param>
/// <param name="functionIndex">命令を含む関数の番号 定数式の場合はnull</param>
internal readonly struct ArrayInstructionValidation(long byteOffset, byte sectionId, uint? functionIndex = null)
{
    /// <summary>
    /// 指定した型番号が配列を指し、その要素の宣言が命令に適合することを検証します。
    /// </summary>
    /// <param name="types">型番号順の定義型</param>
    /// <param name="typeIndex">命令が参照する型番号</param>
    /// <param name="rule">命令に適用する検証規則</param>
    /// <returns>指定した番号の配列型</returns>
    internal WasmArrayType RequireType(ReadOnlySpan<WasmDefinedType> types, uint typeIndex, ValidationRule rule)
    {
        if (typeIndex >= (uint)types.Length)
        {
            throw ValidationDiagnostics.UnknownIndex("type", typeIndex, "参照する配列型が存在しません。", CreateLocation());
        }
        var type =
            types[(int)typeIndex] as WasmArrayType
            ?? throw Failure($"non-array type {typeIndex}", "指定した型は配列型ではありません。");
        if (rule == ValidationRule.ArrayNewDefault && !type.ElementType.IsDefaultable)
        {
            throw Failure("array type is not defaultable", "非nullの参照要素には初期値が必要です。");
        }
        if (rule == ValidationRule.ArrayGet && type.ElementType.PackedType != WasmPackedType.None)
        {
            throw Failure("array is packed", "詰め込み要素の読み取りには拡張方法が必要です。");
        }
        if (rule == ValidationRule.ArrayGetPacked && type.ElementType.PackedType == WasmPackedType.None)
        {
            throw Failure("array is unpacked", "詰め込み要素だけを拡張できます。");
        }
        if (rule is ValidationRule.ArraySet or ValidationRule.ArrayFill or ValidationRule.ArrayInitSegment)
        {
            RequireMutable(type);
        }
        return type;
    }

    /// <summary>
    /// データセグメントから初期化できる要素型であることを検証します。
    /// </summary>
    /// <param name="type">データを読み込む配列の型</param>
    internal void RequireDataElementType(WasmArrayType type)
    {
        if (type.ElementType.DataByteWidth == 0)
        {
            throw Failure("array type is not numeric or vector", "参照型の配列要素はデータセグメントから初期化できません。");
        }
    }

    /// <summary>
    /// コピー先が可変で、コピー元の要素を格納できることを検証します。
    /// </summary>
    /// <param name="destination">コピー先の配列型</param>
    /// <param name="source">コピー元の配列型</param>
    internal void RequireCopyTypes(WasmArrayType destination, WasmArrayType source)
    {
        RequireMutable(destination);
        var destinationElement = destination.ElementType;
        var sourceElement = source.ElementType;
        // i8、i16、i32はオペランドの型が同じなので、詰め込み型も照合する。
        if (
            destinationElement.PackedType != sourceElement.PackedType
            || !destinationElement.ValueType.Accepts(sourceElement.ValueType)
        )
        {
            throw Failure("array types do not match", "コピー元の要素をコピー先の格納型に代入できません。");
        }
    }

    private void RequireMutable(WasmArrayType type)
    {
        if (!type.ElementType.IsMutable)
        {
            throw Failure("array is immutable", "この配列の要素は変更できません。");
        }
    }

    private WasmValidateException Failure(string prefix, string message)
    {
        return ValidationDiagnostics.ValidationFailure(prefix, message, CreateLocation());
    }

    private WasmFailureLocation CreateLocation()
    {
        return new WasmFailureLocation(WasmProcessingStage.Validate, byteOffset, functionIndex, sectionId);
    }
}
