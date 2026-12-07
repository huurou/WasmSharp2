using System.Runtime.CompilerServices;
using WasmSharp.Modules.Definitions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal class WasmArray_CreateFixedTests
{
    [Test]
    public async Task 空のGC配列を繰り返し生成する_配列の実体とは別に要素用の領域を割り当てない()
    {
        // Arrange
        var element = new WasmFieldType(WasmValueKind.I32, false, WasmPackedType.None);
        var type = (WasmArrayType)WasmDefinedType.FromDecodedGroup([new TypeDeclaration(element, true, [])], firstIndex: 0);
        var instanceAllocation = ObjectAllocation.Measure(() => RuntimeHelpers.GetUninitializedObject(typeof(WasmArray)));

        // Act
        var allocated = ObjectAllocation.Measure(() => WasmArray.CreateFixed(type, []).AsArrayRef());

        // Assert
        await Assert.That(allocated).IsLessThanOrEqualTo(instanceAllocation);
    }
}
