using System.Collections.Immutable;
using WasmSharp.Modules.Definitions;

namespace WasmSharp;

/// <summary>
/// Wasmの配列型
/// </summary>
public sealed class WasmArrayType : WasmDefinedType
{
    private WasmFieldType _elementType;

    /// <summary>
    /// 配列要素の格納型と可変性
    /// </summary>
    public WasmFieldType ElementType => _elementType;

    internal override WasmValueKind ReferenceKind => WasmValueKind.ArrayRef;

    internal WasmArrayType(WasmDefinedType[]? group, int position, bool isFinal)
        : base(group, position, isFinal) { }

    private protected override void SetDecodedComposite(
        TypeDeclaration declaration,
        int firstIndex,
        ReadOnlySpan<WasmDefinedType> members
    )
    {
        _elementType = ResolveFieldReference(declaration.ElementType, firstIndex, members) ?? declaration.ElementType;
    }

    private protected override StructureReader ReadStructure()
    {
        return new StructureReader(this, fields: new ReadOnlySpan<WasmFieldType>(in _elementType));
    }

    private protected override bool MatchesSupertype(WasmDefinedType parent)
    {
        return parent is WasmArrayType array && array.ElementType.Accepts(ElementType);
    }

    private protected override string DescribeComposite(ref int remaining, ImmutableStack<WasmDefinedType> path)
    {
        return remaining == 0 ? "(array …)" : $"(array {DescribeField(ElementType, ref remaining, path)})";
    }
}
