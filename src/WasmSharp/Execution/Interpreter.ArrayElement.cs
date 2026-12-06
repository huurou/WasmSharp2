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
        var segment = context.CurrentFunction.Instance.ElementSegments[(int)instruction.SecondaryIndex];
        if (!segment.TryGetValues(source, length, out var values))
        {
            return ArrayTrap(context, instruction, WasmTrapReason.TableOutOfBounds);
        }
        array.WriteReferences(destination, values);
        return default;
    }
}
