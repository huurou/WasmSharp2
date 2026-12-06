using WasmSharp.Exceptions;

namespace WasmSharp.Execution;

internal static partial class Interpreter
{
    internal static ExecutionResult ArrayNewElem(InterpreterContext context, in Instruction instruction)
    {
        var length = (uint)context.PopValue().AsI32();
        var source = (uint)context.PopValue().AsI32();
        var segment = context.CurrentFunction.Instance.ElementSegments[(int)instruction.SecondaryIndex];
        if (!segment.TryGetValues(source, length, out var values))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.TableOutOfBounds);
        }
        context.PushValue(WasmArray.CreateFixed(GetArrayType(context, instruction), values));
        return default;
    }

    internal static ExecutionResult ArrayInitElem(InterpreterContext context, in Instruction instruction)
    {
        var length = (uint)context.PopValue().AsI32();
        var source = (uint)context.PopValue().AsI32();
        var destination = (uint)context.PopValue().AsI32();
        var array = PopArrayDestination(context, destination, length, out var reason);
        if (array is null)
        {
            return ArrayTrap(context, instruction, reason);
        }
        var segment = context.CurrentFunction.Instance.ElementSegments[(int)instruction.SecondaryIndex];
        if (!segment.TryGetValues(source, length, out var values))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.TableOutOfBounds);
        }
        array.WriteReferences(destination, values);
        return default;
    }
}
