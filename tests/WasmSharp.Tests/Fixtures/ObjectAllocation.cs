namespace WasmSharp.Tests.Fixtures;

internal static class ObjectAllocation
{
    internal static long Measure(Func<object> create)
    {
        var instances = new object[128];
        _ = create();
        var before = GC.GetAllocatedBytesForCurrentThread();
        for (var index = 0; index < instances.Length; index++)
        {
            instances[index] = create();
        }
        var result = GC.GetAllocatedBytesForCurrentThread() - before;
        GC.KeepAlive(instances);
        return result;
    }
}
