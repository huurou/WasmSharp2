using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmModule_ValidateTests
{
    [Test]
    [Arguments("D000410041004100FB130001", "array is immutable")] // 転送元の型も異なるが、不変配列を先に拒否する
    [Arguments("41004100FB0A01001A", "type mismatch: 要素セグメントの参照型を配列の要素型に代入できません")] // nullableのセグメントから非null要素の配列は作れない
    [Arguments("D002410041004100FB130201", "type mismatch")] // externrefのセグメントをfuncrefの配列に書き込めない
    [Arguments("41004100FB0A02021A", "unknown elem segment 2")]
    [Arguments("42004100FB0A02001A", "type mismatch")] // 転送元の開始位置はi32
    [Arguments("D000410041004100FB130200", "type mismatch")] // 指定した配列型とは異なる参照
    [Arguments("D002420041004100FB130200", "type mismatch")] // 転送先の開始位置はi32
    public async Task ArrayElem命令の型か添字が不正である_検証時に命令位置と理由を返す(string body, string diagnostic)
    {
        // Arrange
        var bytes = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(
                1,
                Convert.FromHexString(
                    "04"
                        + "5E7000" // 0: (array funcref)
                        + "5E647001" // 1: (array (mut (ref func)))
                        + "5E7001" // 2: (array (mut funcref))
                        + "600000" // 3: (func)
                )
            ),
            HostLinkingModuleBinary.Functions(3),
            HostLinkingModuleBinary.Section(9, [2, 5, 0x70, 0, 5, 0x6F, 0]), // funcrefとexternrefの空セグメント
            HostLinkingModuleBinary.Code(([], [.. Convert.FromHexString(body), 0x0B]))
        );
        var module = WasmModule.Decode(bytes, WasmSpecVersion.Core3);
        var location = new WasmFailureLocation(WasmProcessingStage.Validate, Array.LastIndexOf(bytes, (byte)0xFB), 0, 10);

        // Act & Assert
        var error = await Assert.That(() => module.Validate()).ThrowsExactly<WasmValidateException>();
        using (Assert.Multiple())
        {
            await Assert.That(error!.Message).StartsWith(diagnostic);
            await Assert.That(error.Location).IsEqualTo(location);
        }
    }
}
