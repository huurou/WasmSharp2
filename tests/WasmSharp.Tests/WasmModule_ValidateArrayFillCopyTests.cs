using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmModule_ValidateTests
{
    [Test]
    [Arguments("D000410041074100FB1000", "array is immutable")]
    [Arguments("D001410042074100FB1001", "type mismatch")] // i8にi64を書き込む
    [Arguments("D000410041074100FB1001", "type mismatch")] // 型番号1の指定に対して型番号0の配列参照を渡す
    [Arguments("00FB110001", "array is immutable")]
    [Arguments("00FB110102", "array types do not match: コピー元の要素をコピー先の格納型に代入できません")] // i16からi8へはコピーできない
    [Arguments("00FB110103", "array types do not match")] // i32からi8へはコピーできない
    [Arguments("00FB110405", "array types do not match")] // eqrefから非nullのi31参照へはコピーできない
    [Arguments("00FB110007", "unknown type 7")] // コピー先の可変性より先にコピー元の型番号を検証する
    [Arguments("D0014100D00141004100FB110100", "type mismatch")] // コピー元の参照が即値の型番号0に適合しない
    public async Task ArrayFillまたはArrayCopyの型が不適切である_検証時に命令位置と理由を返す(string body, string diagnostic)
    {
        // Arrange
        var binary = ReferenceControlModule.CreateBinary(
            [
                7,
                .. Convert.FromHexString("5E78005E7801"), // 0: (array i8), 1: (array (mut i8))
                .. Convert.FromHexString("5E77005E7F00"), // 2: (array i16), 3: (array i32)
                .. Convert.FromHexString("5E646C015E6D00"), // 4: (array (mut (ref i31))), 5: (array eqref)
                0x60,
                0,
                0, // 6: (func)
            ],
            Convert.FromHexString(body),
            typeIndex: 6
        );
        var module = WasmModule.Decode(binary, WasmSpecVersion.Core3);
        var offset = Array.LastIndexOf(binary, (byte)0xFB);

        // Act & Assert
        var error = await Assert.That(() => module.Validate()).ThrowsExactly<WasmValidateException>();
        using (Assert.Multiple())
        {
            await Assert.That(error!.Message).StartsWith(diagnostic);
            await Assert
                .That(error.Location)
                .IsEqualTo(new WasmFailureLocation(WasmProcessingStage.Validate, offset, 0, 10));
        }
    }
}
