using System.Buffers.Binary;
using WasmSharp.Execution;

namespace WasmSharp;

/// <summary>
/// 構造体のフィールドまたは配列要素の格納型と可変性
/// </summary>
public readonly struct WasmFieldType
{
    /// <summary>
    /// 命令のオペランドに用いる値型 格納型がi8またはi16の場合はi32
    /// </summary>
    public WasmValueType ValueType { get; }

    /// <summary>
    /// 初期化後に値を変更できるかどうか
    /// </summary>
    public bool IsMutable { get; }

    /// <summary>
    /// i32を狭い幅で格納する場合の型
    /// </summary>
    public WasmPackedType PackedType { get; }

    internal bool IsDefaultable => ValueType is not { IsReference: true, IsNullable: false };

    /// <summary>
    /// データセグメントで1要素が占めるバイト数 参照型は0
    /// </summary>
    internal byte DataByteWidth =>
        (PackedType, ValueType.Kind) switch
        {
            (WasmPackedType.I8, _) => 1,
            (WasmPackedType.I16, _) => 2,
            (_, WasmValueKind.I32 or WasmValueKind.F32) => 4,
            (_, WasmValueKind.I64 or WasmValueKind.F64) => 8,
            (_, WasmValueKind.V128) => 16,
            _ => 0,
        };

    internal WasmFieldType(WasmValueType valueType, bool isMutable, WasmPackedType packedType)
    {
        ValueType = valueType;
        IsMutable = isMutable;
        PackedType = packedType;
    }

    /// <summary>
    /// 格納幅と同じ長さのバイト列から、数値またはベクトルの値を読み取ります。
    /// </summary>
    internal WasmValue ReadLittleEndian(ReadOnlySpan<byte> bytes)
    {
        return (ValueType.Kind, bytes.Length) switch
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

    internal WasmValue Pack(WasmValue value)
    {
        return PackedType switch
        {
            WasmPackedType.I8 => WasmValue.FromI32(value.AsI32() & 0xFF),
            WasmPackedType.I16 => WasmValue.FromI32(value.AsI32() & 0xFFFF),
            _ => value,
        };
    }

    internal WasmValue Unpack(WasmValue value, bool signed)
    {
        // 詰め込み値はPackでゼロ拡張している。符号付きで読むときだけ格納幅に合わせて拡張し直す。
        if (!signed)
        {
            return value;
        }
        return PackedType == WasmPackedType.I8
            ? WasmValue.FromI32(unchecked((sbyte)value.AsI32()))
            : WasmValue.FromI32(unchecked((short)value.AsI32()));
    }

    internal bool Accepts(WasmFieldType child)
    {
        return IsMutable == child.IsMutable
            && PackedType == child.PackedType
            && (IsMutable ? ValueType == child.ValueType : ValueType.Accepts(child.ValueType));
    }
}
