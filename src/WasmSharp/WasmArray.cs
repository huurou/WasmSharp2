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

    internal static WasmValue Create(WasmArrayType type, int length, WasmValue initialValue)
    {
        var array = new WasmArray(type, length);
        array._elements.AsSpan().Fill(type.ElementType.Pack(initialValue));
        return WasmValue.FromArray(array);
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

    internal static WasmValue CreateFromData(WasmArrayType type, ReadOnlySpan<byte> bytes)
    {
        var array = new WasmArray(type, bytes.Length / type.ElementType.DataByteWidth);
        array.InitializeFromData(0, bytes);
        return WasmValue.FromArray(array);
    }

    /// <summary>
    /// 呼び出し元で範囲を確認した配列要素に、バイト列から読み取った値を順に書き込みます。
    /// </summary>
    internal void InitializeFromData(uint destination, ReadOnlySpan<byte> bytes)
    {
        var element = Type.ElementType;
        var width = element.DataByteWidth;
        for (var offset = 0; offset < bytes.Length; offset += width)
        {
            _elements[destination++] = element.ReadLittleEndian(bytes.Slice(offset, width));
        }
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
