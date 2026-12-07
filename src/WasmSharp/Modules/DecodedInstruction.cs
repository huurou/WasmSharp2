using System.Collections.Immutable;
using System.Runtime.InteropServices;
using WasmSharp.Instructions;

namespace WasmSharp.Modules;

/// <summary>
/// 入力命令の識別子、即値とバイト位置
/// </summary>
internal readonly struct DecodedInstruction
{
    private readonly uint _memoryAlignment;
    private readonly ulong _memoryOffset;
    private readonly BlockTypeKind _blockTypeKind;
    private readonly uint _blockTypeIndex;
    private readonly WasmValueKind _blockValueKind;

    // 型を持つ命令だけが詳細な値型、キャスト分岐の型対、またはselectの型配列を格納する。
    private readonly object? _typeImmediate;

    /// <summary>
    /// 通常命令またはprefix付き拡張命令の識別子
    /// </summary>
    internal OpcodeKey Opcode { get; }

    /// <summary>
    /// 命令に付随する定数の即値
    /// </summary>
    internal WasmValue Immediate { get; }

    /// <summary>
    /// 命令に埋め込まれた関数・ローカル変数・ラベルなどの番号
    /// </summary>
    internal uint Index { get; }

    /// <summary>
    /// 2番目の添字またはarray.new_fixedの要素数
    /// </summary>
    internal uint SecondaryIndex { get; }

    /// <summary>
    /// array.new_fixedが即値で指定する要素数
    /// </summary>
    internal uint FixedElementCount => SecondaryIndex;

    /// <summary>
    /// メモリ命令のアラインメント指数とオフセット
    /// </summary>
    internal MemoryArgument MemoryArgument => new MemoryArgument(_memoryAlignment, _memoryOffset);

    /// <summary>
    /// 構造化制御の型指定
    /// </summary>
    internal BlockType BlockType =>
        _blockTypeKind switch
        {
            BlockTypeKind.Value => BlockType.FromValue(GetValueType(_blockValueKind)),
            BlockTypeKind.TypeIndex => BlockType.FromTypeIndex(_blockTypeIndex),
            _ => BlockType.Empty,
        };

    /// <summary>
    /// ref.nullが生成する参照の宣言型、または型判定の対象となる参照型
    /// </summary>
    internal WasmValueType ReferenceType => GetValueType(Immediate.Kind);

    /// <summary>
    /// キャスト分岐が指定するキャスト元とキャスト先の参照型
    /// </summary>
    internal (WasmValueType Source, WasmValueType Target) CastBranchTypes => ((WasmValueType, WasmValueType))_typeImmediate!;

    /// <summary>
    /// 分岐候補に続けて既定ラベルを並べた不変のラベル列
    /// </summary>
    internal ImmutableArray<uint> Labels { get; }

    /// <summary>
    /// 型注釈付きselectの不変の型列
    /// </summary>
    internal ImmutableArray<WasmValueType> SelectTypes =>
        _typeImmediate is WasmValueType[] types ? ImmutableCollectionsMarshal.AsImmutableArray(types) : [];

    /// <summary>
    /// shuffleの選択値を保持する不変のbyte列
    /// </summary>
    internal ImmutableArray<byte> ShuffleLanes { get; }

    /// <summary>
    /// laneを指定する命令の添字
    /// </summary>
    internal byte LaneIndex { get; }

    /// <summary>
    /// 入力バイナリ上の命令のバイト位置
    /// </summary>
    internal long ByteOffset { get; }

    /// <summary>
    /// 即値の種類に応じた項目を保持する
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <param name="immediate">定数の即値 他の命令ではdefault</param>
    /// <param name="index">添字の即値 他の命令では0</param>
    /// <param name="blockType">制御の型指定 他の命令ではdefault</param>
    /// <param name="labels">候補と既定ラベル 他の命令では非defaultの空配列</param>
    /// <param name="typeImmediate">値型、キャスト分岐の型対、またはselectが所有する型配列</param>
    /// <param name="memoryArgument">メモリ命令の即値 他の命令ではdefault</param>
    /// <param name="secondaryIndex">2番目の添字またはarray.new_fixedの要素数 他の命令では0</param>
    /// <param name="shuffleLanes">shuffleの選択値 他の命令では非defaultの空配列</param>
    /// <param name="laneIndex">laneの添字 他の命令では0</param>
    private DecodedInstruction(
        OpcodeKey opcode,
        long byteOffset,
        WasmValue immediate = default,
        uint index = 0,
        BlockType blockType = default,
        ImmutableArray<uint> labels = default,
        object? typeImmediate = null,
        MemoryArgument memoryArgument = default,
        uint secondaryIndex = 0,
        ImmutableArray<byte> shuffleLanes = default,
        byte laneIndex = 0
    )
    {
        _typeImmediate = typeImmediate;
        Opcode = opcode;
        ByteOffset = byteOffset;
        Immediate = immediate;
        Index = index;
        SecondaryIndex = secondaryIndex;
        _memoryAlignment = memoryArgument.Alignment;
        _memoryOffset = memoryArgument.Offset;
        _blockTypeKind = blockType.Kind;
        _blockTypeIndex = blockType.TypeIndex;
        _blockValueKind = blockType.ValueType.Kind;
        Labels = labels.IsDefault ? [] : labels;
        ShuffleLanes = shuffleLanes.IsDefault ? [] : shuffleLanes;
        LaneIndex = laneIndex;
    }

    private WasmValueType GetValueType(WasmValueKind kind)
    {
        return _typeImmediate is WasmValueType type ? type : kind;
    }

    private static WasmValueType? GetExtendedType(WasmValueType type, WasmValueKind storedKind)
    {
        return type == storedKind ? null : type;
    }

    /// <summary>
    /// 即値を持たない入力命令を構築する
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <returns>不要な即値を既定値に統一した命令</returns>
    internal static DecodedInstruction WithoutImmediate(OpcodeKey opcode, long byteOffset)
    {
        return new(opcode, byteOffset);
    }

    /// <summary>
    /// 定数の即値を持つ入力命令を構築する
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="immediate">定数の即値</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <returns>定数以外の即値を既定値に統一した命令</returns>
    internal static DecodedInstruction WithImmediate(OpcodeKey opcode, WasmValue immediate, long byteOffset)
    {
        return new DecodedInstruction(opcode, byteOffset, immediate: immediate);
    }

    /// <summary>
    /// ref.nullの静的な参照型と実行時に積むnullを保持する
    /// </summary>
    internal static DecodedInstruction WithNullReference(OpcodeKey opcode, WasmValueType type, long byteOffset)
    {
        var value = WasmValue.FromNullReference(type.Kind);
        return new DecodedInstruction(
            opcode,
            byteOffset,
            immediate: value,
            typeImmediate: GetExtendedType(type, value.Kind)
        );
    }

    /// <summary>
    /// 型判定の対象となる参照型を持つ命令を構築する
    /// </summary>
    internal static DecodedInstruction WithReferenceType(OpcodeKey opcode, WasmValueType type, long byteOffset)
    {
        return new DecodedInstruction(opcode, byteOffset, typeImmediate: type);
    }

    /// <summary>
    /// 分岐先のラベルとキャスト元・先の型を持つ命令を構築する
    /// </summary>
    internal static DecodedInstruction WithCastBranch(
        OpcodeKey opcode,
        uint label,
        WasmValueType source,
        WasmValueType target,
        long byteOffset
    )
    {
        return new DecodedInstruction(opcode, byteOffset, index: label, typeImmediate: (source, target));
    }

    /// <summary>
    /// 添字の即値を持つ入力命令を構築する
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="index">関数・ローカル変数・ラベルなどの添字</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <returns>添字以外の即値を既定値に統一した命令</returns>
    internal static DecodedInstruction WithIndex(OpcodeKey opcode, uint index, long byteOffset)
    {
        return new(opcode, byteOffset, index: index);
    }

    /// <summary>
    /// 2個の添字を持つ入力命令を構築します。
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="index">符号化順で最初の添字</param>
    /// <param name="secondaryIndex">符号化順で2番目の添字</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <returns>指定した2個の即値を持つ命令</returns>
    internal static DecodedInstruction WithIndexPair(OpcodeKey opcode, uint index, uint secondaryIndex, long byteOffset)
    {
        return new(opcode, byteOffset, index: index, secondaryIndex: secondaryIndex);
    }

    /// <summary>
    /// 型番号と要素数を持つ配列生成命令を構築します。
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="typeIndex">配列の型番号</param>
    /// <param name="elementCount">スタックから取り出す初期値の個数</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <returns>指定した型番号と要素数を持つ命令</returns>
    internal static DecodedInstruction WithTypeAndElementCount(
        OpcodeKey opcode,
        uint typeIndex,
        uint elementCount,
        long byteOffset
    )
    {
        return new DecodedInstruction(opcode, byteOffset, index: typeIndex, secondaryIndex: elementCount);
    }

    /// <summary>
    /// メモリ命令の即値を持つ入力命令を構築する
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="memoryArgument">アラインメント指数とオフセット</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <param name="memoryIndex">読み書きするメモリのインデックス</param>
    /// <param name="laneIndex">lane命令が指定する添字</param>
    /// <returns>メモリインデックス、メモリ即値、laneの添字を保持する命令</returns>
    internal static DecodedInstruction WithMemoryArgument(
        OpcodeKey opcode,
        MemoryArgument memoryArgument,
        long byteOffset,
        uint memoryIndex = 0,
        byte laneIndex = 0
    )
    {
        return new DecodedInstruction(
            opcode,
            byteOffset,
            index: memoryIndex,
            memoryArgument: memoryArgument,
            laneIndex: laneIndex
        );
    }

    /// <summary>
    /// laneの添字を持つ入力命令を構築する
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="laneIndex">符号化されたlaneの添字 範囲の検証は後段で行う</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <returns>lane以外の即値を既定値に統一した命令</returns>
    internal static DecodedInstruction WithLaneIndex(OpcodeKey opcode, byte laneIndex, long byteOffset)
    {
        return new(opcode, byteOffset, laneIndex: laneIndex);
    }

    /// <summary>
    /// shuffleの選択値をコピーして入力命令を構築する
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="shuffleLanes">符号化された選択値 範囲の検証は後段で行う</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <returns>不変の選択値列を所有する命令</returns>
    internal static DecodedInstruction WithShuffleLanes(OpcodeKey opcode, ReadOnlySpan<byte> shuffleLanes, long byteOffset)
    {
        return new(opcode, byteOffset, shuffleLanes: ImmutableArray.Create(shuffleLanes));
    }

    /// <summary>
    /// 構造化制御の型指定を持つ入力命令を構築する
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="blockType">空型・単一値型・型添字のいずれか</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <returns>型指定以外の即値を既定値に統一した命令</returns>
    internal static DecodedInstruction WithBlockType(OpcodeKey opcode, BlockType blockType, long byteOffset)
    {
        return new DecodedInstruction(
            opcode,
            byteOffset,
            blockType: blockType,
            typeImmediate: GetExtendedType(blockType.ValueType, blockType.ValueType.Kind)
        );
    }

    /// <summary>
    /// 分岐候補をコピーし、末尾に既定ラベルを加えた入力命令を構築する
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="labels">宣言順の候補ラベル 空列も許容する</param>
    /// <param name="defaultLabel">既定のラベル</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <returns>不変のラベル列を所有する命令</returns>
    internal static DecodedInstruction WithBranchTable(
        OpcodeKey opcode,
        ReadOnlySpan<uint> labels,
        uint defaultLabel,
        long byteOffset
    )
    {
        return new(opcode, byteOffset, labels: [.. labels, defaultLabel]);
    }

    /// <summary>
    /// 型注釈付きselectの型列をコピーして入力命令を構築する
    /// </summary>
    /// <param name="opcode">命令の識別子</param>
    /// <param name="selectTypes">符号化された型列 長さの型検証は後段で行う</param>
    /// <param name="byteOffset">入力バイナリ上の命令のバイト位置</param>
    /// <returns>不変の型列を所有する命令</returns>
    internal static DecodedInstruction WithSelectTypes(
        OpcodeKey opcode,
        ReadOnlySpan<WasmValueType> selectTypes,
        long byteOffset
    )
    {
        return new DecodedInstruction(opcode, byteOffset, typeImmediate: selectTypes.ToArray());
    }
}
