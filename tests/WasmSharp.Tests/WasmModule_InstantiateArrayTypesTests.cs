using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmModule_InstantiateTests
{
    [Test]
    public async Task 相互参照する配列型の型番号がモジュール間で異なる_関数をリンクして配列のnullを受け渡せる()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var (consumer, provider) = CreateArrayIdentityImport(context, [0x64, 0, 1], [0x64, 1, 1]);

        // Act
        var function = consumer.Instantiate(context, [provider]).GetFunction("identity");
        var result = function.Invoke(context, [WasmValue.FromNullReference(WasmValueKind.ArrayRef)]);

        // Assert
        await Assert.That(result.Values.Single().IsNullReference).IsTrue();
    }

    [Test]
    [Arguments("640001", "640201")] // 相手の配列ではなく自分自身を参照する
    [Arguments("640001", "630101")] // 要素のnull可否が異なる
    [Arguments("640001", "640100")] // 要素の可変性が異なる
    [Arguments("7801", "7701")] // 値型はともにi32だが詰め込み幅が異なる
    public async Task 再帰グループの二つ目の配列だけが異なる_一つ目の配列を受け渡す関数のリンクが不成立になる(
        string providedElement,
        string requiredElement
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var (consumer, provider) = CreateArrayIdentityImport(
            context,
            Convert.FromHexString(providedElement),
            Convert.FromHexString(requiredElement)
        );

        // Act & Assert
        var error = await Assert
            .That(() => consumer.Instantiate(context, [provider]))
            .ThrowsExactly<WasmInstantiateException>();
        await Assert.That(error!.Reason).IsEqualTo(WasmInstantiateReason.TypeMismatch);
    }

    private static (WasmModule Consumer, WasmHostModule Provider) CreateArrayIdentityImport(
        WasmExecutionContext context,
        byte[] providedSecondElement,
        byte[] requiredSecondElement
    )
    {
        // 配列0は配列1への参照を格納する。関数は配列0への参照を受け取って返す。
        byte[] providedGroup = [0x4E, 2, 0x5E, 0x63, 1, 0, 0x5E, .. providedSecondElement];
        var source = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [2, .. providedGroup, 0x60, 1, 0x63, 0, 1, 0x63, 0]),
            HostLinkingModuleBinary.Functions(2),
            HostLinkingModuleBinary.Exports(("identity", 0, 0)),
            HostLinkingModuleBinary.Code(([], [0x20, 0, 0x0B]))
        );
        var instance = WasmModule.Decode(source, WasmSpecVersion.Core3).Validate().Instantiate(context, []);
        var provider = new WasmHostModule("source");
        provider.Define("identity", instance.GetFunction("identity"));

        // 利用側では先頭に空の関数型があり、対応する配列の型番号は1と2になる。
        byte[] requiredGroup = [0x4E, 2, 0x5E, 0x63, 2, 0, 0x5E, .. requiredSecondElement];
        var destination = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [3, 0x60, 0, 0, .. requiredGroup, 0x60, 1, 0x63, 1, 1, 0x63, 1]),
            HostLinkingModuleBinary.Imports(("source", "identity", 0, [3])),
            HostLinkingModuleBinary.Exports(("identity", 0, 0))
        );
        return (WasmModule.Decode(destination, WasmSpecVersion.Core3).Validate(), provider);
    }
}
