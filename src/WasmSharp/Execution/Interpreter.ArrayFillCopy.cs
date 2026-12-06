using WasmSharp.Exceptions;

namespace WasmSharp.Execution;

internal static partial class Interpreter
{
    internal static ExecutionResult ArrayFill(InterpreterContext context, in Instruction instruction)
    {
        var length = (uint)context.PopValue().AsI32();
        var value = context.PopValue();
        var destination = (uint)context.PopValue().AsI32();
        var reference = context.PopValue();
        if (reference.IsNullReference)
        {
            return ArrayTrap(context, instruction, WasmTrapReason.NullArrayReference);
        }
        if (!reference.AsArray().TryFill(destination, value, length))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.ArrayOutOfBounds);
        }
        return default;
    }

    internal static ExecutionResult ArrayCopy(InterpreterContext context, in Instruction instruction)
    {
        var length = (uint)context.PopValue().AsI32();
        var sourceOffset = (uint)context.PopValue().AsI32();
        var source = context.PopValue();
        var destinationOffset = (uint)context.PopValue().AsI32();
        var destination = context.PopValue();
        if (source.IsNullReference || destination.IsNullReference)
        {
            return ArrayTrap(context, instruction, WasmTrapReason.NullArrayReference);
        }
        if (!destination.AsArray().TryCopy(source.AsArray(), destinationOffset, sourceOffset, length))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.ArrayOutOfBounds);
        }
        return default;
    }
}
