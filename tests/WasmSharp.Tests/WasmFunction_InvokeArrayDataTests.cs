using TUnit.Assertions.Enums;
using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmFunction_InvokeTests
{
    [Test]
    [Arguments((byte)0x78)] // i8
    [Arguments((byte)0x77)] // i16
    [Arguments((byte)0x7F)] // i32
    [Arguments((byte)0x7E)] // i64
    [Arguments((byte)0x7D)] // f32
    [Arguments((byte)0x7C)] // f64
    [Arguments((byte)0x7B)] // v128
    public async Task ArrayNewDataでバイト位置1から配列を生成する_要素型に応じたビット列を読み取れる(byte element)
    {
        // Arrange
        var expected = element switch
        {
            0x78 => WasmValue.FromI32(0xAB),
            0x77 => WasmValue.FromI32(0xCDAB),
            0x7F => WasmValue.FromI32(unchecked((int)0xFFC1_CDAB)),
            0x7E => WasmValue.FromI64(unchecked((long)0xFFF8_7654_FFC1_CDAB)),
            0x7D => WasmValue.FromF32Bits(0xFFC1_CDAB),
            0x7C => WasmValue.FromF64Bits(0xFFF8_7654_FFC1_CDAB),
            _ => WasmValue.FromV128(0xFFF8_7654_FFC1_CDAB, 0x8070_6050_4030_2010),
        };
        var packed = element is 0x78 or 0x77;
        var get = packed ? (byte)13 : (byte)11; // array.get_uまたはarray.get
        var data = Convert.FromHexString("00ABCDC1FF5476F8FF1020304050607080");
        var bytes = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(1, [2, 0x5E, element, 0, 0x60, 0, 1, packed ? (byte)0x7F : element]),
            HostLinkingModuleBinary.Functions(1),
            HostLinkingModuleBinary.Exports(("read", 0, 0)),
            HostLinkingModuleBinary.Section(12, [2]),
            HostLinkingModuleBinary.Code(([], [.. Convert.FromHexString("41014101FB090001"), 0x41, 0, 0xFB, get, 0, 0x0B])),
            HostLinkingModuleBinary.Section(11, [2, 1, 0, 1, (byte)data.Length, .. data])
        );
        var context = new WasmExecutionContext();
        var read = WasmModule.Decode(bytes, WasmSpecVersion.Core3).Validate().Instantiate(context, []).GetFunction("read");

        // Act
        var actual = read.Invoke(context, []).Values.Single();

        // Assert
        await Assert.That(actual).IsEqualTo(expected);
    }

    [Test]
    public async Task ArrayInitDataで可変配列の途中に書き込む_指定した要素だけが順番どおりに更新される()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var instance = CreateArrayDataInstance(context);
        var array = instance
            .GetFunction("new")
            .Invoke(context, [WasmValue.FromI32(0), WasmValue.FromI32(4)])
            .Values.Single();

        // Act
        instance
            .GetFunction("init")
            .Invoke(context, [array, WasmValue.FromI32(1), WasmValue.FromI32(3), WasmValue.FromI32(2)]);

        // Assert
        await Assert
            .That(ReadArrayDataElements(context, instance, array))
            .IsEquivalentTo([0x2110, 0x5443, 0x7665, 0x8776], CollectionOrdering.Matching);
    }

    [Test]
    [Arguments(true, 5, 10, 0, WasmTrapReason.NullArrayReference)]
    [Arguments(false, 5, 10, 0, WasmTrapReason.ArrayOutOfBounds)]
    [Arguments(false, 3, 0, 2, WasmTrapReason.ArrayOutOfBounds)]
    [Arguments(false, 1, 7, 2, WasmTrapReason.MemoryOutOfBounds)]
    [Arguments(false, 4, -1, 0, WasmTrapReason.MemoryOutOfBounds)]
    public async Task ArrayInitDataの参照または範囲が不正である_原因を区別して配列を変更せずにtrapする(
        bool useNull,
        int destination,
        int source,
        int length,
        WasmTrapReason reason
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var instance = CreateArrayDataInstance(context);
        var array = instance
            .GetFunction("new")
            .Invoke(context, [WasmValue.FromI32(0), WasmValue.FromI32(4)])
            .Values.Single();
        var original = ReadArrayDataElements(context, instance, array);
        var reference = useNull ? WasmValue.FromNullReference(WasmValueKind.ArrayRef) : array;
        var diagnostic = reason switch
        {
            WasmTrapReason.NullArrayReference => "null array reference",
            WasmTrapReason.ArrayOutOfBounds => "out of bounds array access",
            _ => "out of bounds memory access",
        };

        // Act & Assert
        var error = await Assert
            .That(() =>
                instance
                    .GetFunction("init")
                    .Invoke(
                        context,
                        [reference, WasmValue.FromI32(destination), WasmValue.FromI32(source), WasmValue.FromI32(length)]
                    )
            )
            .ThrowsExactly<WasmTrapException>();
        using (Assert.Multiple())
        {
            await Assert.That(error!.Reason).IsEqualTo(reason);
            await Assert.That(error.Message).StartsWith(diagnostic);
            await Assert
                .That(ReadArrayDataElements(context, instance, array))
                .IsEquivalentTo(original, CollectionOrdering.Matching);
        }
    }

    [Test]
    [Arguments(false, 9)]
    [Arguments(true, 0)]
    public async Task データセグメントの末尾から長さ0で取り込む_破棄後も配列の生成と初期化に成功する(bool drop, int end)
    {
        // Arrange
        var context = new WasmExecutionContext();
        var instance = CreateArrayDataInstance(context);
        var create = instance.GetFunction("new");
        var init = instance.GetFunction("init");
        var array = create.Invoke(context, [WasmValue.FromI32(0), WasmValue.FromI32(4)]).Values.Single();
        if (drop)
        {
            instance.GetFunction("drop").Invoke(context, []);
        }
        var source = WasmValue.FromI32(end);
        var zero = WasmValue.FromI32(0);

        // Act
        var empty = create.Invoke(context, [source, zero]).Values.Single();
        var result = init.Invoke(context, [array, WasmValue.FromI32(4), source, zero]);

        // Assert
        using (Assert.Multiple())
        {
            await Assert.That(ReadArrayDataElements(context, instance, empty)).IsEmpty();
            await Assert.That(result.Values.IsEmpty).IsTrue();
        }
    }

    [Test]
    [Arguments(false, 9, 1)]
    [Arguments(true, 0, 1)]
    [Arguments(true, 1, 0)]
    public async Task データセグメントの読み取り範囲が末尾を超える_配列の生成と初期化がともにtrapする(
        bool drop,
        int start,
        int length
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var instance = CreateArrayDataInstance(context);
        var create = instance.GetFunction("new");
        var init = instance.GetFunction("init");
        var zero = WasmValue.FromI32(0);
        var array = create.Invoke(context, [zero, WasmValue.FromI32(1)]).Values.Single();
        if (drop)
        {
            instance.GetFunction("drop").Invoke(context, []);
        }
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
            await Assert.That(newError?.Reason).IsEqualTo(WasmTrapReason.MemoryOutOfBounds);
            await Assert.That(initError?.Reason).IsEqualTo(WasmTrapReason.MemoryOutOfBounds);
        }
    }

    [Test]
    public async Task ArrayNewDataで必要なバイト数が32ビットを超える_セグメントの範囲外としてtrapする()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var create = CreateArrayDataInstance(context).GetFunction("new");

        // Act & Assert
        var error = await Assert
            .That(() => create.Invoke(context, [WasmValue.FromI32(0), WasmValue.FromI32(int.MinValue)]))
            .ThrowsExactly<WasmTrapException>();
        await Assert.That(error!.Reason).IsEqualTo(WasmTrapReason.MemoryOutOfBounds);
    }

    private static int[] ReadArrayDataElements(WasmExecutionContext context, WasmInstance instance, WasmValue array)
    {
        var length = instance.GetFunction("len").Invoke(context, [array]).Values.Single().AsI32();
        var get = instance.GetFunction("get");
        return
        [
            .. Enumerable
                .Range(0, length)
                .Select(x => get.Invoke(context, [array, WasmValue.FromI32(x)]).Values.Single().AsI32()),
        ];
    }

    private static WasmInstance CreateArrayDataInstance(WasmExecutionContext context)
    {
        var bytes = HostLinkingModuleBinary.Create(
            HostLinkingModuleBinary.Section(
                1,
                [
                    6,
                    0x5E,
                    0x77,
                    1, // 0: (array (mut i16))
                    .. Convert.FromHexString("60027F7F016400"), // new: (i32, i32) -> (ref 0)
                    .. Convert.FromHexString("600463007F7F7F00"), // init: ((ref null 0), i32, i32, i32) -> ()
                    .. Convert.FromHexString("600263007F017F"), // get: ((ref null 0), i32) -> i32
                    0x60,
                    0,
                    0, // drop: () -> ()
                    .. Convert.FromHexString("60016300017F"), // len: ((ref null 0)) -> i32
                ]
            ),
            HostLinkingModuleBinary.Functions(1, 2, 3, 4, 5),
            HostLinkingModuleBinary.Exports(("new", 0, 0), ("init", 0, 1), ("get", 0, 2), ("drop", 0, 3), ("len", 0, 4)),
            HostLinkingModuleBinary.Section(12, [2]),
            HostLinkingModuleBinary.Code(
                ([], Convert.FromHexString("20002001FB0900010B")),
                ([], Convert.FromHexString("2000200120022003FB1200010B")),
                ([], Convert.FromHexString("20002001FB0D000B")),
                ([], [0xFC, 9, 1, 0x0B]),
                ([], [0x20, 0, 0xFB, 15, 0x0B])
            ),
            HostLinkingModuleBinary.Section(11, [2, 1, 0, 1, 9, .. Convert.FromHexString("102132435465768798")])
        );
        return WasmModule.Decode(bytes, WasmSpecVersion.Core3).Validate().Instantiate(context, []);
    }
}
