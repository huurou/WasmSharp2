using TUnit.Assertions.Enums;
using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmFunction_InvokeTests
{
    [Test]
    public async Task ArrayFillでi8配列の一部を埋める_指定範囲だけに下位8ビットを格納する()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var (instance, array) = CreatePackedArrayFixture(context);
        var fill = instance.GetFunction("fill");

        // Act
        fill.Invoke(context, [array, WasmValue.FromI32(1), WasmValue.FromI32(0x1FE), WasmValue.FromI32(2)]);

        // Assert
        await Assert
            .That(ReadPackedElements(context, instance, array))
            .IsEquivalentTo([1, 254, 254, 4], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(1, 0, new int[] { 1, 1, 2, 3 })]
    [Arguments(0, 1, new int[] { 2, 3, 4, 4 })]
    public async Task ArrayCopyで同じ配列内の範囲が重なる_どちらの方向でもコピー前の値を順番どおり転記する(
        int destination,
        int source,
        int[] expected
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var (instance, array) = CreatePackedArrayFixture(context);
        var copy = instance.GetFunction("copy");

        // Act
        copy.Invoke(
            context,
            [array, WasmValue.FromI32(destination), array, WasmValue.FromI32(source), WasmValue.FromI32(3)]
        );

        // Assert
        await Assert
            .That(ReadPackedElements(context, instance, array))
            .IsEquivalentTo(expected, CollectionOrdering.Matching);
    }

    [Test]
    public async Task ArrayFillで埋めたeqref配列へ不変のi31参照配列からArrayCopyする_指定した要素だけが置き換わる()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var copy = ReferenceControlModule
            .Create(
                [
                    3,
                    .. Convert.FromHexString("5E6D01"), // 0: (array (mut eqref))
                    .. Convert.FromHexString("5E646C00"), // 1: (array (ref i31))
                    .. Convert.FromHexString("6002646C646C026D6D"), // ((ref i31), (ref i31)) -> (eqref, eqref)
                ],
                Convert.FromHexString(
                    "4102FB07002202410020004102FB1000" // array.fillでコピー先の2要素に第1引数の参照を書き込む
                        + "20024100" // コピー先の配列と開始位置0を積む
                        + "200020002001FB080103" // 第1引数、第1引数、第2引数の順にコピー元の要素を並べる
                        + "41024101FB110001" // array.copy 0 1でコピー元の添字2から1個転記する
                        + "20024100FB0B0020024101FB0B00" // コピー先の両要素を読み戻す
                ),
                typeIndex: 2,
                locals: [1, 1, 0x64, 0]
            )
            .Validate()
            .Instantiate(context, [])
            .GetFunction("f");
        var first = WasmValue.FromI31(17);
        var last = WasmValue.FromI31(31);

        // Act
        var values = copy.Invoke(context, [first, last]).Values;

        // Assert
        await Assert.That((values[0], values[1])).IsEqualTo((last, first));
    }

    [Test]
    public async Task ArrayFillとArrayCopyで配列末尾から0個書き込む_すべての要素が元のまま残る()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var (instance, array) = CreatePackedArrayFixture(context);
        var end = WasmValue.FromI32(4);
        var zero = WasmValue.FromI32(0);

        // Act
        instance.GetFunction("fill").Invoke(context, [array, end, WasmValue.FromI32(99), zero]);
        instance.GetFunction("copy").Invoke(context, [array, end, array, end, zero]);

        // Assert
        await Assert
            .That(ReadPackedElements(context, instance, array))
            .IsEquivalentTo([1, 2, 3, 4], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments("fill", 3, 99, 2)]
    [Arguments("fill", 5, 99, 0)]
    [Arguments("fill", 1, 99, -1)]
    [Arguments("copy", 3, 0, 2)]
    [Arguments("copy", 0, 3, 2)]
    [Arguments("copy", 0, 5, 0)]
    [Arguments("copy", 5, 0, 0)]
    public async Task ArrayFillまたはArrayCopyの範囲が配列を超える_要素を変更せずに範囲外のtrapを返す(
        string operation,
        int destination,
        int valueOrSource,
        int length
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var (instance, array) = CreatePackedArrayFixture(context);
        var function = instance.GetFunction(operation);
        var offset = WasmValue.FromI32(destination);
        var operand = WasmValue.FromI32(valueOrSource);
        var count = WasmValue.FromI32(length);
        WasmValue[] arguments =
            operation == "fill" ? [array, offset, operand, count] : [array, offset, array, operand, count];

        // Act & Assert
        var error = await Assert.That(() => function.Invoke(context, arguments)).ThrowsExactly<WasmTrapException>();
        using (Assert.Multiple())
        {
            await Assert.That(error!.Reason).IsEqualTo(WasmTrapReason.ArrayOutOfBounds);
            await Assert.That(error.Message).StartsWith("out of bounds array access");
            await Assert
                .That(ReadPackedElements(context, instance, array))
                .IsEquivalentTo([1, 2, 3, 4], CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments("fill", true)]
    [Arguments("copy", true)]
    [Arguments("copy", false)]
    public async Task ArrayFillまたはArrayCopyにnullの配列を渡す_開始位置が範囲外でもnull参照のtrapを返す(
        string operation,
        bool nullDestination
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var (instance, array) = CreatePackedArrayFixture(context);
        var function = instance.GetFunction(operation);
        var missing = WasmValue.FromNullReference(WasmValueKind.ArrayRef);
        var destination = nullDestination ? missing : array;
        var source = nullDestination ? array : missing;
        var offset = WasmValue.FromI32(-1);
        var zero = WasmValue.FromI32(0);
        WasmValue[] arguments =
            operation == "fill" ? [destination, offset, zero, zero] : [destination, offset, source, offset, zero];

        // Act & Assert
        var error = await Assert.That(() => function.Invoke(context, arguments)).ThrowsExactly<WasmTrapException>();
        using (Assert.Multiple())
        {
            await Assert.That(error!.Reason).IsEqualTo(WasmTrapReason.NullArrayReference);
            await Assert.That(error.Message).StartsWith("null array reference");
            if (!nullDestination)
            {
                await Assert
                    .That(ReadPackedElements(context, instance, destination))
                    .IsEquivalentTo([1, 2, 3, 4], CollectionOrdering.Matching);
            }
        }
    }

    private static (WasmInstance Instance, WasmValue Array) CreatePackedArrayFixture(WasmExecutionContext context)
    {
        var binary = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(
                1,
                [
                    5,
                    0x5E,
                    0x78,
                    1, // 0: (array (mut i8))
                    .. Convert.FromHexString("6000016400"), // new: () -> (ref 0)
                    .. Convert.FromHexString("600263007F017F"), // get: ((ref null 0), i32) -> i32
                    .. Convert.FromHexString("600463007F7F7F00"), // fill: ((ref null 0), i32, i32, i32) -> ()
                    .. Convert.FromHexString("600563007F63007F7F00"), // copy: ((ref null 0), i32, (ref null 0), i32, i32) -> ()
                ]
            ),
            HostLinkingModuleBinary.Functions(1, 2, 3, 4),
            HostLinkingModuleBinary.Exports(("new", 0, 0), ("get", 0, 1), ("fill", 0, 2), ("copy", 0, 3)),
            HostLinkingModuleBinary.Code(
                ([], Convert.FromHexString("4101410241034104FB0800040B")), // array.new_fixed 0 4で1, 2, 3, 4を格納する
                ([], Convert.FromHexString("20002001FB0D000B")), // array.get_u 0
                ([], Convert.FromHexString("2000200120022003FB10000B")), // array.fill 0
                ([], Convert.FromHexString("20002001200220032004FB1100000B")) // array.copy 0 0
            )
        );
        var instance = WasmModule.Decode(binary, WasmSpecVersion.Core3).Validate().Instantiate(context, []);
        return (instance, instance.GetFunction("new").Invoke(context, []).Values.Single());
    }

    private static int[] ReadPackedElements(WasmExecutionContext context, WasmInstance instance, WasmValue array)
    {
        var get = instance.GetFunction("get");
        return
        [
            .. Enumerable
                .Range(0, 4)
                .Select(x => get.Invoke(context, [array, WasmValue.FromI32(x)]).Values.Single().AsI32()),
        ];
    }
}
