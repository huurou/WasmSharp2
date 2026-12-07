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
        return InitializeArrayFromSegment(context, instruction, fromData: true);
    }
}
