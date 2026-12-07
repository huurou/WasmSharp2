using WasmSharp.Modules.Definitions;

namespace WasmSharp.Tests;

internal class WasmArrayType_ToStringTests
{
    [Test]
    [Arguments(15, "(array (mut i16))")]
    [Arguments(16, "(array …)")]
    public async Task 配列の要素型が入れ子になっている_16個目の要素型まで表示し残りは省略する(int depth, string leaf)
    {
        // Arrange
        var type = ArrayOf(new WasmFieldType(WasmValueKind.I32, true, WasmPackedType.I16));
        for (var index = 0; index < depth; index++)
        {
            type = ArrayOf(new WasmFieldType(WasmValueType.ArrayReference(type, false), false, WasmPackedType.None));
        }
        var expected = string.Concat(Enumerable.Repeat("(array (ref ", depth)) + leaf + new string(')', 2 * depth);

        // Act
        var description = type.ToString();

        // Assert
        await Assert.That(description).IsEqualTo(expected);
    }

    private static WasmArrayType ArrayOf(WasmFieldType element)
    {
        return (WasmArrayType)WasmDefinedType.FromDecodedGroup([new TypeDeclaration(element, true, [])], firstIndex: 0);
    }
}
