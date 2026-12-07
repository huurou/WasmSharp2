using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmModule_InstantiateTests
{
    [Test]
    [Arguments("42114225FB080002", 17L, 37L)] // array.new_fixed 0 2
    [Arguments("42294102FB0600", 41L, 41L)] // array.new 0
    public async Task 定数式でi64配列を生成する_globalから長さと格納順の値を読める(
        string initializer,
        long first,
        long second
    )
    {
        // Arrange
        var binary = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [2, 0x5E, 0x7E, 0, 0x60, 0, 3, 0x7F, 0x7E, 0x7E]),
            HostLinkingModuleBinary.Functions(1),
            HostLinkingModuleBinary.Section(6, [1, 0x64, 0, 0, .. Convert.FromHexString(initializer), 0x0B]),
            HostLinkingModuleBinary.Exports(("read", 0, 0)),
            // global 0の長さ、添字0の値、添字1の値を返す
            HostLinkingModuleBinary.Code(([], Convert.FromHexString("2300FB0F23004100FB0B0023004101FB0B000B")))
        );
        var context = new WasmExecutionContext();
        var module = WasmModule.Decode(binary, WasmSpecVersion.Core3).Validate();

        // Act
        var instance = module.Instantiate(context, []);
        var values = instance.GetFunction("read").Invoke(context, []).Values;

        // Assert
        await Assert.That((values[0].AsI32(), values[1].AsI64(), values[2].AsI64())).IsEqualTo((2, first, second));
    }

    [Test]
    [Arguments((byte)0x64)] // (ref 0)
    [Arguments((byte)0x63)] // (ref null 0)
    public async Task 空配列と詰め込み配列を定数式で並べる_先頭の配列は空で次の配列から格納幅どおりに値を読める(
        byte elementRefType
    )
    {
        // Arrange
        byte[] empty = [0xFB, 8, 0, 0, 0x0B]; // array.new_fixed 0 0
        byte[] pair = [0x23, 0, 0x41, 0x7F, 0xFB, 8, 0, 1, 0xFB, 8, 1, 2, 0x0B]; // [global 0, [-1]]
        byte[] first = [0x23, 1, 0x41, 0, 0xFB, 11, 1]; // global 1の添字0に格納した配列
        byte[] second = [0x23, 1, 0x41, 1, 0xFB, 11, 1]; // global 1の添字1に格納した配列
        var binary = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [3, 0x5E, 0x78, 0, 0x5E, elementRefType, 0, 0, 0x60, 0, 2, 0x7F, 0x7F]),
            HostLinkingModuleBinary.Functions(2),
            HostLinkingModuleBinary.Section(6, [2, 0x64, 0, 0, .. empty, 0x64, 1, 0, .. pair]),
            HostLinkingModuleBinary.Exports(("read", 0, 0)),
            HostLinkingModuleBinary.Code(([], [.. first, 0xFB, 15, .. second, 0x41, 0, 0xFB, 13, 0, 0x0B]))
        );
        var module = WasmModule.Decode(binary, WasmSpecVersion.Core3).Validate();
        var context = new WasmExecutionContext();

        // Act
        var instance = module.Instantiate(context, []);
        var values = instance.GetFunction("read").Invoke(context, []).Values;

        // Assert
        await Assert.That((values[0].AsI32(), values[1].AsI32())).IsEqualTo((0, 255));
    }

    [Test]
    public async Task 配列でテーブルを初期化する_同じテーブルの要素は配列を共有し別のインスタンスでは共有しない()
    {
        // Arrange
        var binary = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [1, 0x5E, 0x7F, 0]),
            // (table 2 (ref 0) (array.new_fixed 0 0))
            HostLinkingModuleBinary.Section(4, [1, 0x40, 0, 0x64, 0, 0, 2, 0xFB, 8, 0, 0, 0x0B]),
            HostLinkingModuleBinary.Exports(("items", 1, 0))
        );
        var module = WasmModule.Decode(binary, WasmSpecVersion.Core3).Validate();
        var context = new WasmExecutionContext();

        // Act
        var first = module.Instantiate(context, []).GetTable("items");
        var second = module.Instantiate(context, []).GetTable("items");

        // Assert
        var initial = first[0].AsArrayRef();
        using (Assert.Multiple())
        {
            await Assert.That(first[1].AsArrayRef()).IsSameReferenceAs(initial);
            await Assert.That(second[0].AsArrayRef()).IsNotSameReferenceAs(initial);
        }
    }

    [Test]
    public async Task テーブル初期化式で配列の要素数が保持上限を超える_配列生成命令の位置を報告する()
    {
        // Arrange
        var binary = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [1, 0x5E, 0x7F, 0]),
            // (table 1 (ref 0) (array.new 0 (i32.const 42) (i32.const -1)))
            HostLinkingModuleBinary.Section(4, [1, 0x40, 0, 0x64, 0, 0, 1, 0x41, 42, 0x41, 0x7F, 0xFB, 6, 0, 0x0B])
        );
        var module = WasmModule.Decode(binary, WasmSpecVersion.Core3).Validate();
        var offset = Array.IndexOf(binary, (byte)0xFB);

        // Act & Assert
        var error = await Assert
            .That(() => module.Instantiate(new WasmExecutionContext(), []))
            .ThrowsExactly<WasmImplementationLimitException>();
        using (Assert.Multiple())
        {
            await Assert.That(error!.Reason).IsEqualTo(WasmImplementationLimitReason.CollectionSize);
            await Assert.That(error.Limit).IsEqualTo(Array.MaxLength);
            await Assert
                .That(error.Location)
                .IsEqualTo(new WasmFailureLocation(WasmProcessingStage.Instantiate, offset, null, 4));
        }
    }

    [Test]
    public async Task 同じ要素セグメントの初期化式を再評価する_一方の配列を書き換えてももう一方は既定値を保つ()
    {
        // Arrange
        byte[] item = [0x41, 0, 0x25, 0]; // table.get 0 (i32.const 0)
        var binary = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [3, 0x5E, 0x7E, 1, 0x60, 0, 2, 0x7F, 0x7E, 0x60, 0, 0]),
            HostLinkingModuleBinary.Functions(1, 2),
            HostLinkingModuleBinary.Section(4, [1, 0x63, 0, 0, 1]), // (table 1 (ref null 0))
            HostLinkingModuleBinary.Exports(("read", 0, 0), ("write", 0, 1)),
            // (elem (table 0) (i32.const 0) (ref 0) (array.new_default 0 (i32.const 2)))
            HostLinkingModuleBinary.Section(9, [1, 6, 0, 0x41, 0, 0x0B, 0x64, 0, 1, 0x41, 2, 0xFB, 7, 0, 0x0B]),
            HostLinkingModuleBinary.Code(
                ([], [.. item, 0xFB, 15, .. item, 0x41, 1, 0xFB, 11, 0, 0x0B]),
                ([], [.. item, 0x41, 1, 0x42, 37, 0xFB, 14, 0, 0x0B])
            )
        );
        var context = new WasmExecutionContext();
        var module = WasmModule.Decode(binary, WasmSpecVersion.Core3).Validate();

        // Act
        var first = module.Instantiate(context, []);
        var second = module.Instantiate(context, []);
        first.GetFunction("write").Invoke(context, []);
        var changed = first.GetFunction("read").Invoke(context, []).Values;
        var unchanged = second.GetFunction("read").Invoke(context, []).Values;

        // Assert
        using (Assert.Multiple())
        {
            await Assert.That((changed[0].AsI32(), changed[1].AsI64())).IsEqualTo((2, 37L));
            await Assert.That((unchanged[0].AsI32(), unchanged[1].AsI64())).IsEqualTo((2, 0L));
        }
    }
}
