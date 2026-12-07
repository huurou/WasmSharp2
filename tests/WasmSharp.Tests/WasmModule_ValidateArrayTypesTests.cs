using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmModule_ValidateTests
{
    [Test]
    [Arguments("630000", "640100")] // 読み取り専用なら親への参照を子への非null参照に狭められる
    [Arguments("630001", "630001")] // 書き込み可能なら親と同じ参照型を使う
    public async Task 配列要素の宣言が可変性に応じた型の条件を満たす_サブタイプとして検証できる(string parent, string child)
    {
        // Arrange
        var module = DecodeArraySubtype(parent, child);

        // Act
        var validated = module.Validate();

        // Assert
        await Assert.That(validated).IsSameReferenceAs(module);
    }

    [Test]
    [Arguments("630001", "630101")] // 可変要素の参照先を親から子へ狭める
    [Arguments("640000", "630000")] // 読み取り専用の要素で新たにnullを許す
    [Arguments("7F00", "7F01")] // 可変性が異なる
    [Arguments("7801", "7701")] // 詰め込み幅が異なる
    [Arguments("7800", "7F00")] // i8とi32は同じ格納型ではない
    public async Task 配列要素の宣言が継承の条件を満たさない_上位型との不一致を報告する(string parent, string child)
    {
        // Arrange
        var module = DecodeArraySubtype(parent, child);

        // Act & Assert
        var error = await Assert.That(() => module.Validate()).ThrowsExactly<WasmValidateException>();
        using (Assert.Multiple())
        {
            await Assert.That(error!.Message).StartsWith("sub type 1 does not match super type 0");
            await Assert.That(error.Message).Contains("要素の可変性と詰め込み型が一致する配列型");
            await Assert.That(error.Message).Contains("書き込み可能な要素には親と同値の値型");
        }
    }

    [Test]
    [Arguments("025E7F004F01005E7F00", "sub type 1 has final super type 0: finalな配列型", 16L)]
    [Arguments("014E025E7F004F01005E7F00", "sub type 1 has final super type 0: finalな配列型", 18L)]
    [Arguments("025E6301005E7F00", "unknown type 1", 13L)] // 要素型が後続グループを参照する
    [Arguments("014E025E6301005E630200", "unknown type 2", 19L)] // 再帰グループの2番目の配列が存在しない型を参照する
    public async Task 配列の親がfinalであるか要素の型番号を解決できない_検証で型番号の位置を報告する(
        string declarations,
        string diagnostic,
        long offset
    )
    {
        // Arrange
        var binary = HostLinkingModuleBinary.Create(HostLinkingModuleBinary.Section(1, Convert.FromHexString(declarations)));
        var module = WasmModule.Decode(binary, WasmSpecVersion.Core3);

        // Act & Assert
        var error = await Assert.That(() => module.Validate()).ThrowsExactly<WasmValidateException>();
        using (Assert.Multiple())
        {
            await Assert.That(error!.Message).StartsWith(diagnostic);
            await Assert
                .That(error.Location)
                .IsEqualTo(new WasmFailureLocation(WasmProcessingStage.Validate, offset, null, 1));
        }
    }

    private static WasmModule DecodeArraySubtype(string parentElement, string childElement)
    {
        byte[] parent = [0x50, 0, 0x5E, .. Convert.FromHexString(parentElement)];
        byte[] child = [0x4F, 1, 0, 0x5E, .. Convert.FromHexString(childElement)];
        var binary = HostLinkingModuleBinary.Create(HostLinkingModuleBinary.Section(1, [2, .. parent, .. child]));
        return WasmModule.Decode(binary, WasmSpecVersion.Core3);
    }
}
