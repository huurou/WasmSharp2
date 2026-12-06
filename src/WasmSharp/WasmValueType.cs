using System.Collections.Immutable;
using WasmSharp.Exceptions;
using WasmSharp.Modules;

namespace WasmSharp;

/// <summary>
/// Wasmの宣言で使用する値型 参照型ではnull可否と参照先の型を保持する
/// </summary>
public readonly struct WasmValueType : IEquatable<WasmValueType>
{
    /// <summary>
    /// モジュールの型宣言から解決できなかった型番号と入力位置
    /// </summary>
    internal sealed record UnresolvedReference(uint Index, WasmFailureLocation Location)
    {
        internal WasmValidateException ValidationFailure()
        {
            return ValidationDiagnostics.UnknownIndex(
                "type",
                Index,
                "参照先の型が存在しません。",
                Location with
                {
                    Stage = WasmProcessingStage.Validate,
                }
            );
        }
    }

    private readonly UnresolvedReference? _unresolved;

    /// <summary>
    /// 宣言で指定した値の種類 例えばeqrefの宣言では<see cref="WasmValueKind.EqRef"/>を返す
    /// </summary>
    public WasmValueKind Kind { get; }

    /// <summary>
    /// 参照型でnullを許可するかどうか
    /// </summary>
    public bool IsNullable { get; }

    /// <summary>
    /// 具体的な関数参照型が要求する関数型
    /// </summary>
    public WasmFunctionType? FunctionType => DefinedType as WasmFunctionType;

    /// <summary>
    /// 具体的な構造体参照型が要求する構造体型
    /// </summary>
    public WasmStructType? StructType => DefinedType as WasmStructType;

    /// <summary>
    /// 具体的な配列参照型が要求する配列型
    /// </summary>
    public WasmArrayType? ArrayType => DefinedType as WasmArrayType;

    internal WasmDefinedType? DefinedType { get; }

    /// <summary>
    /// 参照先を持つ値が存在しないヒープ型かどうか
    /// </summary>
    public bool IsBottomHeapType { get; }

    /// <summary>
    /// 参照型かどうか
    /// </summary>
    public bool IsReference => Kind.IsReference();

    internal UnresolvedReference? Unresolved => _unresolved ?? DefinedType?.Unresolved;

    private WasmValueType(
        WasmValueKind kind,
        bool isNullable,
        WasmDefinedType? definedType = null,
        bool isBottomHeapType = false,
        UnresolvedReference? unresolved = null
    )
    {
        Kind = kind;
        IsNullable = isNullable;
        DefinedType = definedType;
        IsBottomHeapType = isBottomHeapType;
        _unresolved = unresolved;
    }

    /// <summary>
    /// 値の種類に対応する宣言型を取得する 参照型はnullを許可する
    /// </summary>
    public static implicit operator WasmValueType(WasmValueKind kind)
    {
        return new WasmValueType(kind, kind.IsReference());
    }

    /// <summary>
    /// 抽象参照型にnull可否を指定する
    /// </summary>
    public static WasmValueType Reference(WasmValueKind kind, bool isNullable)
    {
        if (!kind.IsReference())
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "参照型を指定してください。");
        }
        return new WasmValueType(kind, isNullable);
    }

    /// <summary>
    /// 指定した関数型への参照を表す宣言型を取得する
    /// </summary>
    public static WasmValueType FunctionReference(WasmFunctionType functionType, bool isNullable)
    {
        ArgumentNullException.ThrowIfNull(functionType);
        return DefinedReference(functionType, isNullable);
    }

    /// <summary>
    /// 指定した構造体型への参照を表す宣言型を取得する
    /// </summary>
    public static WasmValueType StructReference(WasmStructType structType, bool isNullable)
    {
        ArgumentNullException.ThrowIfNull(structType);
        return DefinedReference(structType, isNullable);
    }

    /// <summary>
    /// 指定した配列型への参照型を返します。
    /// </summary>
    /// <param name="arrayType">参照先の配列型</param>
    /// <param name="isNullable">null参照を許可するかどうか</param>
    /// <returns>指定した配列型とnull可否を持つ参照型</returns>
    /// <exception cref="ArgumentNullException"><paramref name="arrayType"/>がnullの場合</exception>
    public static WasmValueType ArrayReference(WasmArrayType arrayType, bool isNullable)
    {
        ArgumentNullException.ThrowIfNull(arrayType);
        return DefinedReference(arrayType, isNullable);
    }

    internal static WasmValueType DefinedReference(WasmDefinedType type, bool isNullable)
    {
        return new WasmValueType(type.ReferenceKind, isNullable, type);
    }

    /// <summary>
    /// 指定した参照階層の底型であるnone、nofuncまたはnoexternへの参照型を取得する
    /// </summary>
    public static WasmValueType BottomReference(WasmValueKind kind, bool isNullable)
    {
        if (!kind.IsReference())
        {
            throw new ArgumentOutOfRangeException(nameof(kind), kind, "参照型を指定してください。");
        }
        return new WasmValueType(kind.GetTopKind(), isNullable, isBottomHeapType: true);
    }

    internal static WasmValueType UnresolvedTypeReference(uint index, bool isNullable, WasmFailureLocation location)
    {
        return new WasmValueType(WasmValueKind.FuncRef, isNullable, unresolved: new UnresolvedReference(index, location));
    }

    internal WasmValueType Validate()
    {
        if (Unresolved is { } missing)
        {
            throw missing.ValidationFailure();
        }
        return this;
    }

    internal WasmValueType AsNonNullable()
    {
        return new WasmValueType(Kind, false, DefinedType, IsBottomHeapType, _unresolved);
    }

    /// <summary>
    /// この宣言型が引数の宣言型のすべての値を受け入れるか判定する
    /// </summary>
    public bool Accepts(WasmValueType actual)
    {
        if (!IsNullable && actual.IsNullable)
        {
            return false;
        }
        if (actual.IsBottomHeapType)
        {
            return Kind.GetTopKind() == actual.Kind;
        }
        if (IsBottomHeapType)
        {
            return false;
        }
        if (Kind != actual.Kind)
        {
            return Kind switch
            {
                WasmValueKind.AnyRef => actual.Kind.GetTopKind() == WasmValueKind.AnyRef,
                WasmValueKind.EqRef => actual.Kind
                    is WasmValueKind.I31Ref
                        or WasmValueKind.StructRef
                        or WasmValueKind.ArrayRef,
                _ => false,
            };
        }
        return DefinedType is null || (actual.DefinedType is { } type && type.IsSubtypeOf(DefinedType));
    }

    /// <summary>
    /// 同じ個数の値を順に対応する型へ代入できるかを判定する
    /// </summary>
    internal static bool AcceptsAll(ImmutableArray<WasmValueType> expected, ImmutableArray<WasmValueType> actual)
    {
        if (expected.Length != actual.Length)
        {
            return false;
        }
        for (var index = 0; index < expected.Length; index++)
        {
            if (!expected[index].Accepts(actual[index]))
            {
                return false;
            }
        }
        return true;
    }

    /// <summary>
    /// 値の種類、参照先の有無と定義型をこの宣言型に照らして判定する
    /// </summary>
    public bool Accepts(WasmValue value)
    {
        if (!IsReference)
        {
            return value.Kind == Kind;
        }
        var actual = value.Kind switch
        {
            _ when value.IsNullReference => BottomReference(value.Kind, true),
            WasmValueKind.FuncRef => FunctionReference(value.AsFuncRef()!.Type, false),
            WasmValueKind.StructRef => StructReference(value.AsStruct().Type, false),
            WasmValueKind.ArrayRef => ArrayReference(value.AsArray().Type, false),
            _ => ((WasmValueType)value.Kind).AsNonNullable(),
        };
        return Accepts(actual);
    }

    internal bool HasSameForm(WasmValueType other)
    {
        return Kind == other.Kind
            && IsNullable == other.IsNullable
            && IsBottomHeapType == other.IsBottomHeapType
            && (DefinedType is null) == (other.DefinedType is null)
            && _unresolved?.Index == other._unresolved?.Index;
    }

    /// <inheritdoc/>
    public bool Equals(WasmValueType other)
    {
        return HasSameForm(other) && (DefinedType is null || DefinedType.IsEquivalentTo(other.DefinedType!));
    }

    /// <inheritdoc/>
    public override bool Equals(object? obj)
    {
        return obj is WasmValueType other && Equals(other);
    }

    /// <inheritdoc/>
    public override int GetHashCode()
    {
        return HashCode.Combine(Kind, IsNullable, IsBottomHeapType, DefinedType?.StructuralHashCode, _unresolved?.Index);
    }

    /// <summary>
    /// 二つの宣言型が同値かどうかを返す
    /// </summary>
    public static bool operator ==(WasmValueType left, WasmValueType right) => left.Equals(right);

    /// <summary>
    /// 二つの宣言型が異なるかどうかを返す
    /// </summary>
    public static bool operator !=(WasmValueType left, WasmValueType right) => !left.Equals(right);

    /// <inheritdoc/>
    public override string ToString()
    {
        return Describe(DefinedType?.ToString());
    }

    internal string Describe(string? definedTypeName)
    {
        var heapType = _unresolved is { } missing ? missing.Index.ToString() : definedTypeName;
        if (heapType is null && (!IsNullable || IsBottomHeapType))
        {
            heapType = (Kind, IsBottomHeapType) switch
            {
                (WasmValueKind.FuncRef, false) => "func",
                (WasmValueKind.FuncRef, true) => "nofunc",
                (WasmValueKind.ExternRef, false) => "extern",
                (WasmValueKind.ExternRef, true) => "noextern",
                (WasmValueKind.AnyRef, true) => "none",
                (WasmValueKind.AnyRef, false) => "any",
                (WasmValueKind.EqRef, _) => "eq",
                (WasmValueKind.I31Ref, _) => "i31",
                (WasmValueKind.StructRef, _) => "struct",
                (WasmValueKind.ArrayRef, _) => "array",
                _ => null,
            };
        }
        if (heapType is null)
        {
            // この実装で参照型として扱わない型と、nullを許可する抽象参照型は種類名で表示する。
            return Kind.ToString();
        }
        return IsNullable ? $"(ref null {heapType})" : $"(ref {heapType})";
    }
}
