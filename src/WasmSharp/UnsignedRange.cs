namespace WasmSharp;

internal static class UnsignedRange
{
    internal static bool Fits(uint offset, ulong length, uint capacity)
    {
        return offset <= capacity && length <= capacity - offset;
    }
}
