using System.Runtime.InteropServices;
using WasmSharp.Exceptions;
using WasmSharp.Execution;
using WasmSharp.Instructions;

namespace WasmSharp.Modules;

/// <summary>
/// 関数本体と定数式で共有する式の構文読取り
/// </summary>
internal static class ExpressionDecoder
{
    /// <summary>
    /// 式の入力命令をデコードし、最外のendを含む命令列を取得する
    /// </summary>
    /// <remarks>命令の型検証と線形実行コードの生成は行わない</remarks>
    /// <param name="reader">式の先頭にある読み取り状態 endの直後まで進める</param>
    /// <param name="inputLength">未確認範囲の終端に使用する入力全体のバイト数</param>
    /// <returns>即値、indexと入力上の位置を持つ、endまでの対応済み命令列</returns>
    /// <exception cref="WasmDecodeException">命令や即値の符号化が不正か、対応するifのないelseがある場合</exception>
    /// <exception cref="ModuleReadBoundaryException">限定された範囲内で構文を読み終えられないか、endが欠落している場合</exception>
    /// <exception cref="WasmUnsupportedFeatureException">割り当て済みの未実装命令に遭遇した場合</exception>
    /// <exception cref="WasmImplementationLimitException">命令数がコレクションの保持上限を超える場合</exception>
    internal static List<DecodedInstruction> Read(ref ModuleBinaryReader reader, int inputLength)
    {
        var instructionSet = InstructionSet.ForVersion(reader.SpecVersion);
        List<DecodedInstruction> instructions = [];
        // ifのthenを読み終えたframeはelseのopcodeで保持し、重複elseを区別する。
        List<byte> controls = [];
        while (true)
        {
            var offset = reader.Position;
            var code = reader.ReadByte();

            var prefixed = code is 0xFC or 0xFD || (code == 0xFB && reader.SpecVersion == WasmSpecVersion.Core3);
            var opcode = prefixed ? new OpcodeKey(code, reader.ReadU32()) : new OpcodeKey(0, code);
            if (!instructionSet.TryGetValue(opcode, out var descriptor))
            {
                // 参照実装は0xFBと0xFCでprefixを表示し、0xFDでは命令番号だけを表示する。
                var opcodeText = opcode.Prefix is 0xFB or 0xFC
                    ? $"{opcode.Prefix:x2} {opcode.Code:x2}"
                    : $"{opcode.Code:x2}";
                var version = reader.SpecVersion == WasmSpecVersion.Core3 ? "Core 3.0" : "Core 2.0";
                throw reader.Error($"illegal opcode {opcodeText}: {version}に割り当てられていないopcodeです。", offset);
            }

            var immediateKind = descriptor.Immediate;
            // 定数式での配列生成は、関数内での生成と区別して未対応と報告する。
            if (
                immediateKind == ImmediateKind.Unsupported
                || (
                    reader.FunctionIndex is null
                    && descriptor.Validation
                        is ValidationRule.ArrayNew
                            or ValidationRule.ArrayNewDefault
                            or ValidationRule.ArrayNewFixed
                )
            )
            {
                throw reader.Unsupported(descriptor.Name, inputLength, offset);
            }

            var instruction = immediateKind switch
            {
                ImmediateKind.None => DecodedInstruction.WithoutImmediate(opcode, offset),
                ImmediateKind.Index or ImmediateKind.DataIndex => DecodedInstruction.WithIndex(
                    opcode,
                    reader.ReadU32(),
                    offset
                ),
                ImmediateKind.IndexPair or ImmediateKind.TypeAndDataIndex => DecodedInstruction.WithIndexPair(
                    opcode,
                    reader.ReadU32(),
                    reader.ReadU32(),
                    offset
                ),
                ImmediateKind.I32 => DecodedInstruction.WithImmediate(opcode, WasmValue.FromI32(reader.ReadS32()), offset),
                ImmediateKind.I64 => DecodedInstruction.WithImmediate(opcode, WasmValue.FromI64(reader.ReadS64()), offset),
                ImmediateKind.F32Bits => DecodedInstruction.WithImmediate(
                    opcode,
                    WasmValue.FromF32Bits(reader.ReadF32Bits()),
                    offset
                ),
                ImmediateKind.F64Bits => DecodedInstruction.WithImmediate(
                    opcode,
                    WasmValue.FromF64Bits(reader.ReadF64Bits()),
                    offset
                ),
                ImmediateKind.V128 => DecodedInstruction.WithImmediate(
                    opcode,
                    SimdValue.FromLittleEndian(reader.ReadBytes(16)).ToValue(),
                    offset
                ),
                ImmediateKind.Shuffle => DecodedInstruction.WithShuffleLanes(opcode, reader.ReadBytes(16), offset),
                ImmediateKind.LaneIndex => DecodedInstruction.WithLaneIndex(opcode, reader.ReadByte(), offset),
                ImmediateKind.BlockType => DecodedInstruction.WithBlockType(opcode, ReadBlockType(ref reader), offset),
                ImmediateKind.BranchTable => ReadBranchTable(opcode, offset, ref reader),
                ImmediateKind.TypeVector => ReadSelectTypes(opcode, offset, ref reader),
                ImmediateKind.ReferenceType => DecodedInstruction.WithNullReference(
                    opcode,
                    ModuleBinaryFormat.ReadHeapType(ref reader, true),
                    offset
                ),
                ImmediateKind.CastType or ImmediateKind.NullableCastType => DecodedInstruction.WithReferenceType(
                    opcode,
                    ModuleBinaryFormat.ReadHeapType(ref reader, immediateKind == ImmediateKind.NullableCastType),
                    offset
                ),
                ImmediateKind.CastBranch => ReadCastBranch(opcode, offset, ref reader),
                ImmediateKind.MemoryArgument or ImmediateKind.MemoryArgumentLaneIndex => ReadMemoryArgument(
                    opcode,
                    offset,
                    ref reader,
                    immediateKind == ImmediateKind.MemoryArgumentLaneIndex
                ),
                ImmediateKind.MemoryIndex => DecodedInstruction.WithIndex(opcode, ReadMemoryIndex(ref reader), offset),
                ImmediateKind.MemoryIndexPair => DecodedInstruction.WithIndexPair(
                    opcode,
                    ReadMemoryIndex(ref reader),
                    ReadMemoryIndex(ref reader),
                    offset
                ),
                ImmediateKind.DataAndMemoryIndex => DecodedInstruction.WithIndexPair(
                    opcode,
                    reader.ReadU32(),
                    ReadMemoryIndex(ref reader),
                    offset
                ),
                _ => throw new InvalidOperationException("対応済み命令の即値情報が不正です。"),
            };

            if (code == 0x05)
            {
                if (controls.Count == 0 || controls[^1] != 0x04)
                {
                    throw reader.Error("END opcode expected: 式の終端にENDが必要です。", offset);
                }

                controls[^1] = 0x05;
            }

            AddInstruction(instructions, instruction, ref reader);
            if (code is 0x02 or 0x03 or 0x04)
            {
                controls.Add(code);
            }
            else if (code == 0x0B)
            {
                if (controls.Count == 0)
                {
                    return instructions;
                }

                controls.RemoveAt(controls.Count - 1);
            }
        }
    }

    /// <summary>
    /// キャスト分岐のラベルと、フラグでnull可否を指定した2つの型を読む
    /// </summary>
    private static DecodedInstruction ReadCastBranch(OpcodeKey opcode, long offset, ref ModuleBinaryReader reader)
    {
        var flagsPosition = reader.Position;
        var flags = reader.ReadByte();
        if (flags > 3)
        {
            throw reader.Error(
                "malformed br_on_cast flags: キャスト分岐のフラグに予約ビットが含まれています。",
                flagsPosition
            );
        }

        var label = reader.ReadU32();
        var source = ModuleBinaryFormat.ReadHeapType(ref reader, (flags & 1) != 0);
        var target = ModuleBinaryFormat.ReadHeapType(ref reader, (flags & 2) != 0);
        return DecodedInstruction.WithCastBranch(opcode, label, source, target, offset);
    }

    /// <summary>
    /// 対象の仕様に従ってメモリ即値を読み、lane命令の場合は続くlane番号も取得する
    /// </summary>
    /// <param name="opcode">メモリにアクセスする命令の識別子</param>
    /// <param name="byteOffset">入力バイナリ上の命令の開始位置</param>
    /// <param name="reader">メモリ即値の先頭にある読み取り状態</param>
    /// <param name="hasLane">メモリ即値の後にlane番号が続く場合はtrue</param>
    /// <returns>メモリインデックスとメモリ即値を持ち、lane命令ではlane番号も保持する入力命令</returns>
    private static DecodedInstruction ReadMemoryArgument(
        OpcodeKey opcode,
        long byteOffset,
        ref ModuleBinaryReader reader,
        bool hasLane
    )
    {
        var flagsPosition = reader.Position;
        var flags = reader.ReadU32();
        uint memoryIndex = 0;
        MemoryArgument argument;
        if (reader.SpecVersion == WasmSpecVersion.Core3)
        {
            if (flags >= 0x80)
            {
                throw reader.Error("malformed memop flags: メモリ命令のフラグに予約ビットが含まれています。", flagsPosition);
            }
            // 下位6ビットはアラインメント指数、ビット6はメモリインデックスの有無を表す。
            memoryIndex = (flags & 0x40) != 0 ? reader.ReadU32() : 0;
            argument = new MemoryArgument(flags & 0x3F, reader.ReadU64());
        }
        else
        {
            argument = new MemoryArgument(flags, reader.ReadU32());
        }
        var laneIndex = hasLane ? reader.ReadByte() : (byte)0;
        return DecodedInstruction.WithMemoryArgument(opcode, argument, byteOffset, memoryIndex, laneIndex);
    }

    /// <summary>
    /// 仕様の版に従ってメモリインデックスを読む
    /// </summary>
    /// <param name="reader">メモリインデックスの先頭にある読み取り状態</param>
    /// <returns>Core 3.0ではu32の値、Core 2.0では予約バイトが表す0</returns>
    private static uint ReadMemoryIndex(ref ModuleBinaryReader reader)
    {
        if (reader.SpecVersion == WasmSpecVersion.Core3)
        {
            return reader.ReadU32();
        }

        reader.ReadZeroByte();
        return 0;
    }

    /// <summary>
    /// 単一byteの空型・値型と、非負s33の型添字を区別して取得する
    /// </summary>
    /// <param name="reader">制御型の先頭にある読取り状態 即値の終端まで進める</param>
    /// <returns>存在や引数・結果の適合を未検証の制御型</returns>
    private static BlockType ReadBlockType(ref ModuleBinaryReader reader)
    {
        var offset = reader.Position;
        if (reader.TryPeekByte(out var code) && code is >= 0x40 and < 0x80)
        {
            if (code == 0x40)
            {
                reader.ReadByte();
                return BlockType.Empty;
            }
            return BlockType.FromValue(ModuleBinaryFormat.ReadValueType(ref reader));
        }

        var typeIndex = reader.ReadS33();
        if (typeIndex < 0)
        {
            // 固定参照が負のs33を拒否した後、s7として先頭byteを読む場合と同じ診断位置
            throw reader.Error("integer representation too long: 制御型の値型は単一byteで符号化します。", offset + 1);
        }

        return BlockType.FromTypeIndex((uint)typeIndex);
    }

    /// <summary>
    /// 分岐表の候補を読み、末尾の既定ラベルとともに不変の即値へ保存する
    /// </summary>
    /// <param name="opcode">分岐表命令の識別子</param>
    /// <param name="offset">命令の入力位置</param>
    /// <param name="reader">候補vectorの先頭にある読取り状態 既定ラベルの終端まで進める</param>
    /// <returns>候補と既定ラベルを保持する入力命令</returns>
    private static DecodedInstruction ReadBranchTable(OpcodeKey opcode, long offset, ref ModuleBinaryReader reader)
    {
        var countOffset = reader.Position;
        var count = ModuleBinaryFormat.ReadCount(ref reader);
        reader.EnsureCollectionSize((ulong)count + 1, countOffset, "既定を含むラベル数が配列の保持上限を超えています。");

        List<uint> labels = [];
        for (uint index = 0; index < count; index++)
        {
            labels.Add(reader.ReadU32());
        }

        var defaultLabel = reader.ReadU32();
        return DecodedInstruction.WithBranchTable(opcode, CollectionsMarshal.AsSpan(labels), defaultLabel, offset);
    }

    /// <summary>
    /// typed selectの型列を読み、長さの適格性を判定せず不変の即値へ保存する
    /// </summary>
    /// <param name="opcode">typed select命令の識別子</param>
    /// <param name="offset">命令の入力位置</param>
    /// <param name="reader">型vectorの先頭にある読取り状態 即値の終端まで進める</param>
    /// <returns>宣言順の値型を保持する入力命令</returns>
    private static DecodedInstruction ReadSelectTypes(OpcodeKey opcode, long offset, ref ModuleBinaryReader reader)
    {
        var count = ModuleBinaryFormat.ReadCount(ref reader);
        List<WasmValueType> types = [];
        for (uint index = 0; index < count; index++)
        {
            types.Add(ModuleBinaryFormat.ReadValueType(ref reader));
        }

        return DecodedInstruction.WithSelectTypes(opcode, CollectionsMarshal.AsSpan(types), offset);
    }

    /// <summary>
    /// 保持上限を確認してデコード済み命令を追加する
    /// </summary>
    /// <param name="instructions">式の命令を保持する一覧</param>
    /// <param name="instruction">追加する命令</param>
    /// <param name="reader">診断位置に使用する読取り状態 位置は変更しない</param>
    private static void AddInstruction(
        List<DecodedInstruction> instructions,
        DecodedInstruction instruction,
        ref ModuleBinaryReader reader
    )
    {
        reader.EnsureCollectionSize(
            (ulong)instructions.Count + 1,
            instruction.ByteOffset,
            "命令数が配列の保持上限を超えています。"
        );

        instructions.Add(instruction);
    }
}
