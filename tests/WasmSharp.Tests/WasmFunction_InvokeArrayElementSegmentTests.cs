using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmFunction_InvokeTests
{
    [Test]
    [Arguments(false)]
    [Arguments(true)]
    public async Task ArrayNewElemでセグメントの一部を取り込む_元の関数を指す参照が順番どおりに並ぶ(bool expressions)
    {
        // Arrange
        var context = new WasmExecutionContext();
        var instance = CreateArrayElementInstance(context, expressions);
        var create = instance.GetFunction("new");
        var get = instance.GetFunction("get");

        // Act
        var array = create.Invoke(context, [WasmValue.FromI32(1), WasmValue.FromI32(2)]).Values.Single();
        var first = get.Invoke(context, [array, WasmValue.FromI32(0)]).Values.Single();
        var second = get.Invoke(context, [array, WasmValue.FromI32(1)]).Values.Single();

        // Assert
        using (Assert.Multiple())
        {
            await Assert.That(first.AsFuncRef()).IsSameReferenceAs(get);
            await Assert.That(second.AsFuncRef()).IsSameReferenceAs(create);
        }
    }

    [Test]
    public async Task ArrayNewElemとArrayInitElemで空配列の参照を取り込む_同じセグメント要素を選んだときだけ参照が等しい()
    {
        // Arrange
        byte[] empty = [0xFB, 8, 0, 0, 0x0B]; // array.new_fixed 0 0
        var binary = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [3, 0x5E, 0x7F, 0, 0x5E, 0x63, 0, 1, 0x60, 1, 0x7F, 1, 0x7F]),
            HostLinkingModuleBinary.Functions(2),
            // global 0は空配列への参照を書き込む長さ1の配列
            HostLinkingModuleBinary.Section(6, [1, 0x64, 1, 0, 0x41, 1, 0xFB, 7, 1, 0x0B]),
            HostLinkingModuleBinary.Exports(("same", 0, 0)),
            // 2つの初期化式はそれぞれ新しい空配列を生成する。
            HostLinkingModuleBinary.Section(9, [1, 5, 0x64, 0, 2, .. empty, .. empty]),
            HostLinkingModuleBinary.Code(
                (
                    [],
                    Convert.FromHexString(
                        "2300410020004101FB130100" // array.init_elemで引数が指す要素をglobal 0の先頭に転記する。
                            + "41004101FB0A01004100FB0B01" // array.new_elemでセグメントの先頭から取り込んだ参照を読む。
                            + "23004100FB0B01D30B" // global 0の先頭の参照とref.eqで比較する。
                    )
                )
            )
        );
        var context = new WasmExecutionContext();
        var same = WasmModule.Decode(binary, WasmSpecVersion.Core3).Validate().Instantiate(context, []).GetFunction("same");

        // Act
        var first = same.Invoke(context, [WasmValue.FromI32(0)]).Values.Single().AsI32();
        var second = same.Invoke(context, [WasmValue.FromI32(1)]).Values.Single().AsI32();

        // Assert
        await Assert.That((first, second)).IsEqualTo((1, 0));
    }

    [Test]
    public async Task ArrayInitElemで配列の一部を初期化する_指定範囲だけがセグメント内のnullと関数を指す()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var instance = CreateArrayElementInstance(context, expressions: true);
        var create = instance.GetFunction("new");
        var get = instance.GetFunction("get");
        var array = create.Invoke(context, [WasmValue.FromI32(0), WasmValue.FromI32(4)]).Values.Single();

        // Act
        instance
            .GetFunction("init")
            .Invoke(context, [array, WasmValue.FromI32(1), WasmValue.FromI32(0), WasmValue.FromI32(2)]);

        // Assert
        WasmFunction? Read(int index)
        {
            return get.Invoke(context, [array, WasmValue.FromI32(index)]).Values.Single().AsFuncRef();
        }

        using (Assert.Multiple())
        {
            await Assert.That(Read(0)).IsNull();
            await Assert.That(Read(1)).IsNull();
            await Assert.That(Read(2)).IsSameReferenceAs(get);
            await Assert.That(Read(3)).IsSameReferenceAs(create);
        }
    }

    [Test]
    [Arguments(true, -1, -1, 0, WasmTrapReason.NullArrayReference)]
    [Arguments(false, 1, 0, 2, WasmTrapReason.ArrayOutOfBounds)]
    [Arguments(false, 0, 3, 2, WasmTrapReason.TableOutOfBounds)]
    [Arguments(false, 1, 3, 2, WasmTrapReason.ArrayOutOfBounds)]
    [Arguments(false, -1, 0, 1, WasmTrapReason.ArrayOutOfBounds)]
    [Arguments(false, 0, -1, 1, WasmTrapReason.TableOutOfBounds)]
    public async Task ArrayInitElemの転送ができない_nullと両側の範囲外を区別して配列を変更せずにtrapする(
        bool useNull,
        int destination,
        int source,
        int length,
        WasmTrapReason reason
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var instance = CreateArrayElementInstance(context, expressions: true);
        var create = instance.GetFunction("new");
        var get = instance.GetFunction("get");
        var array = create.Invoke(context, [WasmValue.FromI32(1), WasmValue.FromI32(2)]).Values.Single();
        WasmValue[] args =
        [
            useNull ? WasmValue.FromNullReference(WasmValueKind.ArrayRef) : array,
            WasmValue.FromI32(destination),
            WasmValue.FromI32(source),
            WasmValue.FromI32(length),
        ];

        // Act & Assert
        var error = await Assert
            .That(() => instance.GetFunction("init").Invoke(context, args))
            .ThrowsExactly<WasmTrapException>();
        using (Assert.Multiple())
        {
            await Assert.That(error!.Reason).IsEqualTo(reason);
            await Assert
                .That(get.Invoke(context, [array, WasmValue.FromI32(0)]).Values.Single().AsFuncRef())
                .IsSameReferenceAs(get);
            await Assert
                .That(get.Invoke(context, [array, WasmValue.FromI32(1)]).Values.Single().AsFuncRef())
                .IsSameReferenceAs(create);
        }
    }

    [Test]
    public async Task 破棄した要素セグメントの先頭から長さ0で取り込む_空配列を生成し初期化先の要素は変わらない()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var instance = CreateArrayElementInstance(context, expressions: false);
        var create = instance.GetFunction("new");
        var init = instance.GetFunction("init");
        var zero = WasmValue.FromI32(0);
        var one = WasmValue.FromI32(1);
        var array = create.Invoke(context, [one, one]).Values.Single();
        instance.GetFunction("drop").Invoke(context, []);

        // Act
        var empty = create.Invoke(context, [zero, zero]).Values.Single();
        init.Invoke(context, [array, one, zero, zero]);

        // Assert
        var get = instance.GetFunction("get");
        using (Assert.Multiple())
        {
            await Assert.That(instance.GetFunction("len").Invoke(context, [empty]).Values.Single().AsI32()).IsEqualTo(0);
            await Assert.That(get.Invoke(context, [array, zero]).Values.Single().AsFuncRef()).IsSameReferenceAs(get);
        }
    }

    [Test]
    [Arguments(0, 1)]
    [Arguments(1, 0)]
    public async Task 破棄した要素セグメントの読み取り範囲が末尾を超える_配列の生成と初期化がともにtrapする(
        int start,
        int length
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var instance = CreateArrayElementInstance(context, expressions: false);
        var create = instance.GetFunction("new");
        var init = instance.GetFunction("init");
        var zero = WasmValue.FromI32(0);
        var array = create.Invoke(context, [zero, WasmValue.FromI32(1)]).Values.Single();
        instance.GetFunction("drop").Invoke(context, []);
        var source = WasmValue.FromI32(start);
        var count = WasmValue.FromI32(length);

        // Act & Assert
        using (Assert.Multiple())
        {
            var newError = await Assert
                .That(() => create.Invoke(context, [source, count]))
                .ThrowsExactly<WasmTrapException>();
            var initError = await Assert
                .That(() => init.Invoke(context, [array, zero, source, count]))
                .ThrowsExactly<WasmTrapException>();
            await Assert.That(newError?.Reason).IsEqualTo(WasmTrapReason.TableOutOfBounds);
            await Assert.That(initError?.Reason).IsEqualTo(WasmTrapReason.TableOutOfBounds);
        }
    }

    private static WasmInstance CreateArrayElementInstance(WasmExecutionContext context, bool expressions)
    {
        byte[] segment = expressions
            ? [5, 0x70, 4, 0xD0, 0x70, 0x0B, 0xD2, 1, 0x0B, 0xD2, 0, 0x0B, 0xD2, 0, 0x0B] // null, get, new, new
            : [1, 0, 4, 0, 1, 0, 0]; // new, get, new, new
        var bytes = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(
                1,
                Convert.FromHexString(
                    "06"
                        + "5E7001" // 0: (array (mut funcref))
                        + "60027F7F016400" // 1: (i32, i32) -> (ref 0)
                        + "600263007F0170" // 2: ((ref null 0), i32) -> funcref
                        + "600463007F7F7F00" // 3: ((ref null 0), i32, i32, i32) -> ()
                        + "600000" // 4: () -> ()
                        + "60016300017F" // 5: ((ref null 0)) -> i32
                )
            ),
            HostLinkingModuleBinary.Functions(1, 2, 3, 4, 5),
            HostLinkingModuleBinary.Exports(("new", 0, 0), ("get", 0, 1), ("init", 0, 2), ("drop", 0, 3), ("len", 0, 4)),
            HostLinkingModuleBinary.Section(9, [2, 1, 0, 0, .. segment]), // 空のセグメント0と転送元のセグメント1
            HostLinkingModuleBinary.Code(
                ([], [0x20, 0, 0x20, 1, 0xFB, 0x0A, 0, 1, 0x0B]), // array.new_elem 0 1
                ([], [0x20, 0, 0x20, 1, 0xFB, 0x0B, 0, 0x0B]), // array.get 0
                ([], [0x20, 0, 0x20, 1, 0x20, 2, 0x20, 3, 0xFB, 0x13, 0, 1, 0x0B]), // array.init_elem 0 1
                ([], [0xFC, 0x0D, 1, 0x0B]), // elem.drop 1
                ([], [0x20, 0, 0xFB, 0x0F, 0x0B]) // array.len
            )
        );
        return WasmModule.Decode(bytes, WasmSpecVersion.Core3).Validate().Instantiate(context, []);
    }
}
