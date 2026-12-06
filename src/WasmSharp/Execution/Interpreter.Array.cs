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
        var count = (int)instruction.SecondaryIndex;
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
        if (length > Array.MaxLength)
        {
            throw new WasmImplementationLimitException(
                "配列の長さがコレクションの保持上限を超えました。",
                WasmImplementationLimitReason.CollectionSize,
                Array.MaxLength,
                new WasmFailureLocation(context.Stage, instruction.ByteOffset, context.CurrentFunction.FunctionIndex)
            );
        }
        var initialValue = useDefaultValue
            ? WasmValue.CreateInitialValue(type.ElementType.ValueType.Kind)
            : context.PopValue();
        context.PushValue(WasmArray.Create(type, (int)length, initialValue));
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

    private static WasmArray? PopArrayDestination(
        InterpreterContext context,
        uint offset,
        uint length,
        out WasmTrapReason reason
    )
    {
        var reference = context.PopValue();
        if (reference.IsNullReference)
        {
            reason = WasmTrapReason.NullArrayReference;
            return null;
        }
        var array = reference.AsArray();
        if (!array.ContainsRange(offset, length))
        {
            reason = WasmTrapReason.ArrayOutOfBounds;
            return null;
        }
        reason = default;
        return array;
    }

    private static ExecutionResult ArrayTrap(InterpreterContext context, in Instruction instruction, WasmTrapReason reason)
    {
        return ExecutionResult.Trap(reason, context.CurrentFunction.FunctionIndex, instruction.ByteOffset);
    }
}
