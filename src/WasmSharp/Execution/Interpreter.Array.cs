using WasmSharp.Exceptions;

namespace WasmSharp.Execution;

internal static partial class Interpreter
{
    internal static ExecutionResult ArrayNew(InterpreterContext context, in Instruction instruction)
    {
        return CreateArray(context, instruction, useDefaultValue: false);
    }

    internal static ExecutionResult ArrayNewDefault(InterpreterContext context, in Instruction instruction)
    {
        return CreateArray(context, instruction, useDefaultValue: true);
    }

    internal static ExecutionResult ArrayNewFixed(InterpreterContext context, in Instruction instruction)
    {
        var count = (int)instruction.FixedElementCount;
        var first = context.ValueCount - count;
        var value = WasmArray.CreateFixed(GetArrayType(context, instruction), context.GetValues(first, count));
        context.TruncateValues(first);
        context.PushValue(value);
        return default;
    }

    private static WasmArrayType GetArrayType(InterpreterContext context, in Instruction instruction)
    {
        return (WasmArrayType)context.CurrentFunction.Instance.Module.Types[(int)instruction.Index];
    }

    private static ExecutionResult CreateArray(InterpreterContext context, in Instruction instruction, bool useDefaultValue)
    {
        var type = GetArrayType(context, instruction);
        var length = (uint)context.PopValue().AsI32();
        WasmValue? initialValue = useDefaultValue ? null : context.PopValue();
        context.PushValue(
            WasmArray.Create(
                type,
                length,
                initialValue,
                context.Stage,
                instruction.ByteOffset,
                context.CurrentFunction.FunctionIndex
            )
        );
        return default;
    }

    internal static ExecutionResult ArrayGet(InterpreterContext context, in Instruction instruction)
    {
        return GetArrayElement(context, instruction, signed: false);
    }

    internal static ExecutionResult ArrayGetSigned(InterpreterContext context, in Instruction instruction)
    {
        return GetArrayElement(context, instruction, signed: true);
    }

    private static ExecutionResult GetArrayElement(InterpreterContext context, in Instruction instruction, bool signed)
    {
        var index = (uint)context.PopValue().AsI32();
        var reference = context.PopValue();
        if (reference.IsNullReference)
        {
            return ArrayTrap(context, instruction, WasmTrapReason.NullArrayReference);
        }
        if (!reference.AsArray().TryGet(index, signed, out var value))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.ArrayOutOfBounds);
        }
        context.PushValue(value);
        return default;
    }

    internal static ExecutionResult ArraySet(InterpreterContext context, in Instruction instruction)
    {
        var value = context.PopValue();
        var index = (uint)context.PopValue().AsI32();
        var reference = context.PopValue();
        if (reference.IsNullReference)
        {
            return ArrayTrap(context, instruction, WasmTrapReason.NullArrayReference);
        }
        if (!reference.AsArray().TrySet(index, value))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.ArrayOutOfBounds);
        }
        return default;
    }

    internal static ExecutionResult ArrayLen(InterpreterContext context, in Instruction instruction)
    {
        var reference = context.PopValue();
        if (reference.IsNullReference)
        {
            return ArrayTrap(context, instruction, WasmTrapReason.NullArrayReference);
        }
        context.PushValue(WasmValue.FromI32(reference.AsArray().Length));
        return default;
    }

    private static ExecutionResult InitializeArrayFromSegment(
        InterpreterContext context,
        in Instruction instruction,
        bool fromData
    )
    {
        var length = (uint)context.PopValue().AsI32();
        var source = (uint)context.PopValue().AsI32();
        var destination = (uint)context.PopValue().AsI32();
        var reference = context.PopValue();
        // 転送元も範囲外の場合、null参照または転送先の範囲外を先に報告する。
        if (reference.IsNullReference)
        {
            return ArrayTrap(context, instruction, WasmTrapReason.NullArrayReference);
        }
        var array = reference.AsArray();
        if (!array.ContainsRange(destination, length))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.ArrayOutOfBounds);
        }

        var instance = context.CurrentFunction.Instance;
        var segmentIndex = (int)instruction.SecondaryIndex;
        if (fromData)
        {
            var segment = instance.DataSegments[segmentIndex];
            if (!segment.TryGetBytes(source, length, array.Type.ElementType.DataByteWidth, out var bytes))
            {
                return ArrayTrap(context, instruction, WasmTrapReason.MemoryOutOfBounds);
            }
            array.InitializeFromData(destination, bytes);
        }
        else
        {
            var segment = instance.ElementSegments[segmentIndex];
            if (!segment.TryGetValues(source, length, out var values))
            {
                return ArrayTrap(context, instruction, WasmTrapReason.TableOutOfBounds);
            }
            array.WriteReferences(destination, values);
        }
        return default;
    }

    private static ExecutionResult ArrayTrap(InterpreterContext context, in Instruction instruction, WasmTrapReason reason)
    {
        return ExecutionResult.Trap(reason, context.CurrentFunction.FunctionIndex, instruction.ByteOffset);
    }
}
