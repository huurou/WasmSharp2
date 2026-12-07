using System.Buffers.Binary;
using WasmSharp.Exceptions;
using WasmSharp.Execution;

namespace WasmSharp;

/// <summary>
/// 生成時の配列型と要素の値を保持するGC配列
/// </summary>
internal sealed class WasmArray
{
    private readonly WasmValue[] _elements;

    internal WasmArrayType Type { get; }
    internal int Length => _elements.Length;

    private WasmArray(WasmArrayType type, int length)
    {
        Type = type;
        _elements = length == 0 ? [] : new WasmValue[length];
    }

    /// <summary>
    /// 全要素を同じ値で初期化した配列を生成します。
    /// </summary>
    /// <param name="type">生成する配列型</param>
    /// <param name="length">配列の要素数</param>
    /// <param name="initialValue">各要素の初期値 nullの場合は要素型の既定値</param>
    /// <param name="stage">生成命令を実行する処理段階</param>
    /// <param name="byteOffset">生成命令のバイト位置</param>
    /// <param name="functionIndex">生成命令を含む関数の番号 定数式の場合はnull</param>
    /// <returns>生成した配列への非null参照</returns>
    /// <exception cref="WasmImplementationLimitException">要素数が実装上限を超える場合</exception>
    internal static WasmValue Create(
        WasmArrayType type,
        uint length,
        WasmValue? initialValue,
        WasmProcessingStage stage,
        long byteOffset,
        uint? functionIndex = null
    )
    {
        if (ExceedsStorageLimit(length))
        {
            throw new WasmImplementationLimitException(
                "配列の長さがコレクションの保持上限を超えました。",
                WasmImplementationLimitReason.CollectionSize,
                Array.MaxLength,
                new WasmFailureLocation(stage, byteOffset, functionIndex)
            );
        }
        var array = new WasmArray(type, (int)length);
        var value = initialValue ?? WasmValue.CreateInitialValue(type.ElementType.ValueType.Kind);
        array._elements.AsSpan().Fill(type.ElementType.Pack(value));
        return WasmValue.FromArray(array);
    }

    internal static bool ExceedsStorageLimit(uint length)
    {
        return length > Array.MaxLength;
    }

    internal static WasmValue CreateFixed(WasmArrayType type, ReadOnlySpan<WasmValue> elements)
    {
        var array = new WasmArray(type, elements.Length);
        for (var index = 0; index < elements.Length; index++)
        {
            array._elements[index] = type.ElementType.Pack(elements[index]);
        }
        return WasmValue.FromArray(array);
    }

    /// <summary>
    /// リトルエンディアンのバイト列から配列を生成します。
    /// </summary>
    /// <param name="type">要素の格納幅が1バイト以上の配列型</param>
    /// <param name="bytes">長さが要素の格納幅の倍数であるバイト列</param>
    /// <returns>生成した配列への非null参照</returns>
    internal static WasmValue CreateFromData(WasmArrayType type, ReadOnlySpan<byte> bytes)
    {
        var array = new WasmArray(type, bytes.Length / type.ElementType.DataByteWidth);
        array.InitializeFromData(0, bytes);
        return WasmValue.FromArray(array);
    }

    /// <summary>
    /// 要素の格納幅が1バイト以上の配列に、バイト列から読み取った値を順に書き込みます。
    /// </summary>
    /// <param name="destination">すべての値が配列に収まることを確認済みの書き込み開始位置(要素単位)</param>
    /// <param name="bytes">長さが要素の格納幅の倍数であるリトルエンディアンのバイト列</param>
    internal void InitializeFromData(uint destination, ReadOnlySpan<byte> bytes)
    {
        var element = Type.ElementType;
        var width = element.DataByteWidth;
        for (var offset = 0; offset < bytes.Length; offset += width)
        {
            _elements[destination++] = ReadDataElement(element.ValueType.Kind, bytes.Slice(offset, width));
        }
    }

    private static WasmValue ReadDataElement(WasmValueKind kind, ReadOnlySpan<byte> bytes)
    {
        return (kind, bytes.Length) switch
        {
            (WasmValueKind.I32, 1) => WasmValue.FromI32(bytes[0]),
            (WasmValueKind.I32, 2) => WasmValue.FromI32(BinaryPrimitives.ReadUInt16LittleEndian(bytes)),
            (WasmValueKind.I32, _) => WasmValue.FromI32(BinaryPrimitives.ReadInt32LittleEndian(bytes)),
            (WasmValueKind.I64, _) => WasmValue.FromI64(BinaryPrimitives.ReadInt64LittleEndian(bytes)),
            (WasmValueKind.F32, _) => WasmValue.FromF32Bits(BinaryPrimitives.ReadUInt32LittleEndian(bytes)),
            (WasmValueKind.F64, _) => WasmValue.FromF64Bits(BinaryPrimitives.ReadUInt64LittleEndian(bytes)),
            (WasmValueKind.V128, _) => SimdValue.FromLittleEndian(bytes).ToValue(),
            _ => throw new InvalidOperationException("参照型の値はデータセグメントから読み取れません。"),
        };
    }

    /// <summary>
    /// 型と可変性を検証済みの要素に書き込みます。添字が範囲外なら配列を変更せずfalseを返します。
    /// </summary>
    internal bool TrySet(uint index, WasmValue value)
    {
        if (index >= (uint)Length)
        {
            return false;
        }
        _elements[index] = Type.ElementType.Pack(value);
        return true;
    }

    internal bool ContainsRange(uint offset, uint length)
    {
        return UnsignedRange.Fits(offset, length, (uint)Length);
    }

    /// <summary>
    /// 型と可変性を検証済みの配列で、指定範囲を同じ値で埋めます。
    /// </summary>
    internal bool TryFill(uint destination, WasmValue value, uint length)
    {
        if (!ContainsRange(destination, length))
        {
            return false;
        }
        _elements.AsSpan((int)destination, (int)length).Fill(Type.ElementType.Pack(value));
        return true;
    }

    /// <summary>
    /// 格納型の適合とコピー先の可変性を検証済みの配列間で、指定範囲をコピーします。
    /// 同じ配列内で範囲が重なる場合も、コピー前の値を転記します。
    /// </summary>
    internal bool TryCopy(WasmArray source, uint destination, uint sourceOffset, uint length)
    {
        if (!ContainsRange(destination, length) || !source.ContainsRange(sourceOffset, length))
        {
            return false;
        }
        source._elements.AsSpan((int)sourceOffset, (int)length).CopyTo(_elements.AsSpan((int)destination, (int)length));
        return true;
    }

    /// <summary>
    /// 型と書き込み範囲を確認した可変配列に、参照を順に格納します。
    /// </summary>
    internal void WriteReferences(uint offset, ReadOnlySpan<WasmValue> values)
    {
        values.CopyTo(_elements.AsSpan((int)offset));
    }

    internal bool TryGet(uint index, bool signed, out WasmValue value)
    {
        if (index >= (uint)Length)
        {
            value = default;
            return false;
        }
        value = Type.ElementType.Unpack(_elements[index], signed);
        return true;
    }
}
