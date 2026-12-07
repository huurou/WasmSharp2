namespace WasmSharp.Tests;

internal class WasmArray_ExceedsStorageLimitTests
{
    [Test]
    [Arguments(-1, false)]
    [Arguments(0, false)]
    [Arguments(1, true)]
    public async Task 配列の要素数がArrayのMaxLengthに近い_上限を超えた場合だけtrueを返す(int offset, bool expected)
    {
        // Arrange
        var length = (uint)(Array.MaxLength + offset);

        // Act
        var exceeds = WasmArray.ExceedsStorageLimit(length);

        // Assert
        await Assert.That(exceeds).IsEqualTo(expected);
    }
}
