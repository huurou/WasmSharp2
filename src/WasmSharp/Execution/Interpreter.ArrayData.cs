using WasmSharp.Exceptions;

namespace WasmSharp.Execution;

internal static partial class Interpreter
{
    internal static ExecutionResult ArrayNewData(InterpreterContext context, in Instruction instruction)
    {
        var length = (uint)context.PopValue().AsI32();
        var source = (uint)context.PopValue().AsI32();
        var type = GetArrayType(context, instruction);
        var segment = context.CurrentFunction.Instance.DataSegments[(int)instruction.SecondaryIndex];
        if (!segment.TryGetBytes(source, length, type.ElementType.DataByteWidth, out var bytes))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.MemoryOutOfBounds);
        }
        context.PushValue(WasmArray.CreateFromData(type, bytes));
        return default;
    }

    internal static ExecutionResult ArrayInitData(InterpreterContext context, in Instruction instruction)
    {
        var length = (uint)context.PopValue().AsI32();
        var source = (uint)context.PopValue().AsI32();
        var destination = (uint)context.PopValue().AsI32();
        var reference = context.PopValue();
        if (reference.IsNullReference)
        {
            return ArrayTrap(context, instruction, WasmTrapReason.NullArrayReference);
        }
        var array = reference.AsArray();
        if (!array.ContainsRange(destination, length))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.ArrayOutOfBounds);
        }
        var segment = context.CurrentFunction.Instance.DataSegments[(int)instruction.SecondaryIndex];
        if (!segment.TryGetBytes(source, length, array.Type.ElementType.DataByteWidth, out var bytes))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.MemoryOutOfBounds);
        }
        array.InitializeFromData((int)destination, bytes);
        return default;
    }
}
