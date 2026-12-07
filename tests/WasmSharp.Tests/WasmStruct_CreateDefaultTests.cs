using System.Runtime.CompilerServices;
using WasmSharp.Modules.Definitions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal class WasmStruct_CreateDefaultTests
{
    [Test]
    public async Task 空の構造体を繰り返し生成する_実体のほかにフィールド配列を割り当てない()
    {
        // Arrange
        var type = (WasmStructType)WasmDefinedType.FromDecodedGroup([new TypeDeclaration([], true, [])], firstIndex: 0);
        // 同じCLR型のインスタンスだけを割り当て、オブジェクトのサイズやアラインメントを固定せずに比較する。
        var instanceAllocation = ObjectAllocation.Measure(() => RuntimeHelpers.GetUninitializedObject(typeof(WasmStruct)));

        // Act
        var allocated = ObjectAllocation.Measure(() => WasmStruct.CreateDefault(type).AsStructRef());

        // Assert
        await Assert.That(allocated).IsLessThanOrEqualTo(instanceAllocation);
    }
}
