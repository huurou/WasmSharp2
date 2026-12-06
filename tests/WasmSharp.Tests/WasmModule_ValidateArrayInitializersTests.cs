using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmModule_ValidateTests
{
    [Test]
    [Arguments("FB0603", "unknown type 3")]
    [Arguments("FB080200", "non-array type 2")]
    [Arguments("4100FB0701", "array type is not defaultable")] // 長さ0でも非null参照の既定値はない
    [Arguments("41004102FB0600", "type mismatch")] // i64の要素にi32を指定
    [Arguments("42014202FB0600", "type mismatch")] // 長さがi64
    [Arguments("FB0700", "type mismatch")] // 長さがない
    [Arguments("4201FB080002", "type mismatch")] // 固定要素が1個足りない
    [Arguments("D000FB080101", "type mismatch")] // 非null要素にref.nullを指定
    [Arguments("FB0603FB0B00", "constant expression required")] // 型番号の検査より先にarray.getを拒否する
    [Arguments("FB080000FB0E00", "constant expression required")] // array.set
    [Arguments("FB080000FB0F", "constant expression required")] // array.len
    public async Task 配列の定数式が不正である_違反した命令の位置と理由を返す(string instructions, string diagnostic)
    {
        // Arrange
        byte[] array = [0x5E, 0x7E, 1]; // (array (mut i64))
        byte[] references = [0x5E, 0x64, 0, 0]; // (array (ref 0))
        var binary = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [3, .. array, .. references, 0x60, 0, 0]),
            HostLinkingModuleBinary.Section(6, [1, 0x64, 0, 0, .. Convert.FromHexString(instructions), 0x0B])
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
                .IsEqualTo(new WasmFailureLocation(WasmProcessingStage.Validate, offset, null, 6));
        }
    }
}
