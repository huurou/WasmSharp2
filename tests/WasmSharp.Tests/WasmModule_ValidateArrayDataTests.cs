using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmModule_ValidateTests
{
    [Test]
    [Arguments(
        "00FB0900001A",
        "array type is not numeric or vector: 参照型の配列要素はデータセグメントから初期化できません"
    )]
    [Arguments("00FB120100", "array type is not numeric or vector")]
    [Arguments("00FB120001", "array is immutable")] // 不変配列ではデータ番号や要素型より可変性を先に検査する
    [Arguments("00FB0901011A", "unknown data segment 1")]
    [Arguments("00FB120301", "non-array type 3")]
    [Arguments("41004200FB0902001A", "type mismatch")] // 要素数がi64
    [Arguments("D001410041004100FB120200", "type mismatch")] // 宛先の配列型が異なる
    public async Task ArrayData命令の即値またはオペランドが不正である_検証時に原因と命令の位置を返す(
        string body,
        string diagnostic
    )
    {
        // Arrange
        var binary = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [4, 0x5E, 0x6F, 0, 0x5E, 0x6F, 1, 0x5E, 0x78, 1, 0x60, 0, 0]),
            HostLinkingModuleBinary.Functions(3),
            HostLinkingModuleBinary.Section(12, [1]),
            HostLinkingModuleBinary.Code(([], [.. Convert.FromHexString(body), 0x0B])),
            HostLinkingModuleBinary.Section(11, [1, 1, 0])
        );
        var module = WasmModule.Decode(binary, WasmSpecVersion.Core3);
        var offset = Array.IndexOf(binary, (byte)0xFB);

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
