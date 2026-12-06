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
        if (!type.ElementType.IsMutable && rule is ValidationRule.ArraySet or ValidationRule.ArrayInitSegment)
        {
            throw ValidationDiagnostics.ValidationFailure(
                "array is immutable",
                "この配列の要素は変更できません。",
                Location()
            );
        }
        return type;

        WasmFailureLocation Location()
        {
            return new WasmFailureLocation(WasmProcessingStage.Validate, byteOffset, functionIndex, sectionId);
        }
    }
}
