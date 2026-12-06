using WasmSharp.Exceptions;
using WasmSharp.Instructions;

namespace WasmSharp.Modules;

internal static class ArrayInstructionValidation
{
    /// <summary>
    /// 指定した型番号が配列を指し、その要素の宣言が命令に適合することを検証します。
    /// </summary>
    internal static WasmArrayType RequireType(
        ReadOnlySpan<WasmDefinedType> types,
        uint typeIndex,
        ValidationRule rule,
        long byteOffset,
        byte sectionId,
        uint? functionIndex = null
    )
    {
        if (typeIndex >= (uint)types.Length)
        {
            throw ValidationDiagnostics.UnknownIndex("type", typeIndex, "参照する配列型が存在しません。", Location());
        }
        var type =
            types[(int)typeIndex] as WasmArrayType
            ?? throw ValidationDiagnostics.ValidationFailure(
                $"non-array type {typeIndex}",
                "指定した型は配列型ではありません。",
                Location()
            );
        if (rule == ValidationRule.ArrayNewDefault && !type.ElementType.IsDefaultable)
        {
            throw ValidationDiagnostics.ValidationFailure(
                "array type is not defaultable",
                "非nullの参照要素には初期値が必要です。",
                Location()
            );
        }
        if (rule == ValidationRule.ArrayGet && type.ElementType.PackedType != WasmPackedType.None)
        {
            throw ValidationDiagnostics.ValidationFailure(
                "array is packed",
                "詰め込み要素の読み取りには拡張方法が必要です。",
                Location()
            );
        }
        if (rule == ValidationRule.ArrayGetPacked && type.ElementType.PackedType == WasmPackedType.None)
        {
            throw ValidationDiagnostics.ValidationFailure(
                "array is unpacked",
                "詰め込み要素だけを拡張できます。",
                Location()
            );
        }
        if (rule is ValidationRule.ArraySet or ValidationRule.ArrayFill or ValidationRule.ArrayInitSegment)
        {
            RequireMutable(type, byteOffset, sectionId, functionIndex);
        }
        return type;

        WasmFailureLocation Location()
        {
            return CreateLocation(byteOffset, sectionId, functionIndex);
        }
    }

    /// <summary>
    /// コピー先が可変で、コピー元の要素を格納できることを検証します。
    /// </summary>
    internal static void RequireCopyTypes(
        WasmArrayType destination,
        WasmArrayType source,
        long byteOffset,
        byte sectionId,
        uint functionIndex
    )
    {
        RequireMutable(destination, byteOffset, sectionId, functionIndex);
        var destinationElement = destination.ElementType;
        var sourceElement = source.ElementType;
        // i8、i16、i32はオペランドの型が同じなので、詰め込み型も照合する。
        if (
            destinationElement.PackedType != sourceElement.PackedType
            || !destinationElement.ValueType.Accepts(sourceElement.ValueType)
        )
        {
            throw ValidationDiagnostics.ValidationFailure(
                "array types do not match",
                "コピー元の要素をコピー先の格納型に代入できません。",
                CreateLocation(byteOffset, sectionId, functionIndex)
            );
        }
    }

    private static void RequireMutable(WasmArrayType type, long byteOffset, byte sectionId, uint? functionIndex)
    {
        if (!type.ElementType.IsMutable)
        {
            throw ValidationDiagnostics.ValidationFailure(
                "array is immutable",
                "この配列の要素は変更できません。",
                CreateLocation(byteOffset, sectionId, functionIndex)
            );
        }
    }

    private static WasmFailureLocation CreateLocation(long byteOffset, byte sectionId, uint? functionIndex)
    {
        return new WasmFailureLocation(WasmProcessingStage.Validate, byteOffset, functionIndex, sectionId);
    }
}
