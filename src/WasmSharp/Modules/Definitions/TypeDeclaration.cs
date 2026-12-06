using System.Collections.Immutable;

namespace WasmSharp.Modules.Definitions;

/// <summary>
/// 型セクションから読み取った定義型の宣言 同じ再帰グループ内の型番号は読み取り後に解決する
/// </summary>
internal readonly struct TypeDeclaration
{
    internal WasmValueKind ReferenceKind { get; }
    internal bool IsFinal { get; }
    internal ImmutableArray<WasmValueType> Supertypes { get; }
    internal ImmutableArray<WasmValueType> Parameters { get; }
    internal ImmutableArray<WasmValueType> Results { get; }
    internal ImmutableArray<WasmFieldType> Fields { get; }
    internal WasmFieldType ElementType { get; }

    internal TypeDeclaration(
        ImmutableArray<WasmValueType> parameters,
        ImmutableArray<WasmValueType> results,
        bool isFinal,
        ImmutableArray<WasmValueType> supertypes
    )
    {
        IsFinal = isFinal;
        Supertypes = supertypes;
        ReferenceKind = WasmValueKind.FuncRef;
        Parameters = parameters;
        Results = results;
    }

    internal TypeDeclaration(ImmutableArray<WasmFieldType> fields, bool isFinal, ImmutableArray<WasmValueType> supertypes)
    {
        ReferenceKind = WasmValueKind.StructRef;
        IsFinal = isFinal;
        Supertypes = supertypes;
        Fields = fields.IsDefault ? [] : fields;
    }

    internal TypeDeclaration(WasmFieldType elementType, bool isFinal, ImmutableArray<WasmValueType> supertypes)
    {
        ReferenceKind = WasmValueKind.ArrayRef;
        IsFinal = isFinal;
        Supertypes = supertypes;
        ElementType = elementType;
    }
}
