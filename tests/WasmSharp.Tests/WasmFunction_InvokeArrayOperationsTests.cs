using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmFunction_InvokeTests
{
    [Test]
    [Arguments(0)]
    [Arguments(3)]
    public async Task 指定した長さのGC配列を生成する_空配列を含めてArrayLenが指定した長さを返す(int length)
    {
        // Arrange
        var context = new WasmExecutionContext();
        var function = CreateArrayFunction(
            context,
            [0x7E, 0], // (array i64)
            [1, 0x7F, 1, 0x7F], // (i32) -> i32
            [0x42, 37, 0x20, 0, 0xFB, 6, 0, 0xFB, 15] // i64.const 37; local.get 0; array.new 0; array.len
        );

        // Act
        var result = function.Invoke(context, [WasmValue.FromI32(length)]);

        // Assert
        await Assert.That(result.Values.Single().AsI32()).IsEqualTo(length);
    }

    [Test]
    public async Task 関数内で生成する配列の要素数が保持上限を超える_命令位置を報告し同じコンテキストで次の呼び出しが成功する()
    {
        // Arrange
        var binary = ReferenceControlModule.CreateBinary(
            [2, 0x5E, 0x7F, 0, 0x60, 1, 0x7F, 1, 0x7F],
            [0x20, 0, 0xFB, 7, 0, 0xFB, 15], // local.get 0; array.new_default 0; array.len
            typeIndex: 1
        );
        var context = new WasmExecutionContext();
        var function = WasmModule.Decode(binary, WasmSpecVersion.Core3).Validate().Instantiate(context, []).GetFunction("f");
        var offset = Array.IndexOf(binary, (byte)0xFB);

        // Act & Assert
        var error = await Assert
            .That(() => function.Invoke(context, [WasmValue.FromI32(-1)]))
            .ThrowsExactly<WasmImplementationLimitException>();
        var next = function.Invoke(context, [WasmValue.FromI32(1)]);
        using (Assert.Multiple())
        {
            await Assert.That(error!.Reason).IsEqualTo(WasmImplementationLimitReason.CollectionSize);
            await Assert.That(error.Message).Contains("配列の長さがコレクションの保持上限を超え");
            await Assert.That(error.Limit).IsEqualTo(Array.MaxLength);
            await Assert.That(error.Location).IsEqualTo(new WasmFailureLocation(WasmProcessingStage.Invoke, offset, 0));
            await Assert.That(next.Values.Single().AsI32()).IsEqualTo(1);
        }
    }

    [Test]
    public async Task 指定した参照を不変のGC配列に格納する_先頭と末尾から同じ参照を読み取れる()
    {
        // Arrange
        var context = new WasmExecutionContext();
        byte[] element = [0x64, 0x6F, 0]; // (array (ref extern))
        var create = CreateArrayFunction(context, element, [1, 0x64, 0x6F, 1, 0x64, 0], [0x20, 0, 0x41, 3, 0xFB, 6, 0]);
        var get = CreateArrayFunction(context, element, [2, 0x63, 0, 0x7F, 1, 0x64, 0x6F], [0x20, 0, 0x20, 1, 0xFB, 11, 0]);
        var initial = new object();

        // Act
        var array = create.Invoke(context, [WasmValue.FromExternRef(initial)]).Values.Single();
        var first = get.Invoke(context, [array, WasmValue.FromI32(0)]).Values.Single();
        var last = get.Invoke(context, [array, WasmValue.FromI32(2)]).Values.Single();

        // Assert
        using (Assert.Multiple())
        {
            await Assert.That(first.AsExternRef()).IsSameReferenceAs(initial);
            await Assert.That(last.AsExternRef()).IsSameReferenceAs(initial);
        }
    }

    [Test]
    public async Task 既定値でGC配列を生成する_ベクトル要素はゼロで参照要素はnullになる()
    {
        // Arrange
        var context = new WasmExecutionContext();
        WasmFunction CreateReader(byte element)
        {
            return CreateArrayFunction(
                context,
                [element, 0],
                [0, 1, element],
                [0x41, 2, 0xFB, 7, 0, 0x41, 1, 0xFB, 11, 0] // 要素数2の配列を生成して添字1を読む
            );
        }

        var readVector = CreateReader(0x7B);
        var readReference = CreateReader(0x6F);

        // Act
        var vector = readVector.Invoke(context, []).Values.Single();
        var reference = readReference.Invoke(context, []).Values.Single();

        // Assert
        using (Assert.Multiple())
        {
            await Assert.That(vector.AsV128()).IsEqualTo((0UL, 0UL));
            await Assert.That(reference.AsExternRef()).IsNull();
        }
    }

    [Test]
    [Arguments(0, 29L)]
    [Arguments(1, 41L)]
    [Arguments(2, 53L)]
    public async Task 固定個数の値からGC配列を生成する_指定した値だけを順番どおりに格納する(int index, long expected)
    {
        // Arrange
        var context = new WasmExecutionContext();
        var function = CreateArrayFunction(
            context,
            [0x7E, 1],
            [1, 0x7F, 2, 0x7E, 0x7E],
            [
                0x42,
                17, // 配列に含めず、第1の結果として返す
                0x42,
                29,
                0x42,
                41,
                0x42,
                53,
                0xFB,
                8,
                0,
                3, // array.new_fixed 0 3
                0x20,
                0,
                0xFB,
                11,
                0, // local.get 0; array.get 0
            ]
        );

        // Act
        var values = function.Invoke(context, [WasmValue.FromI32(index)]).Values;

        // Assert
        await Assert.That((values[0].AsI64(), values[1].AsI64())).IsEqualTo((17L, expected));
    }

    [Test]
    public async Task 可変のGC配列に浮動小数点数を書き込む_指定した要素だけが新しいビット列を保持する()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var function = CreateArrayFunction(
            context,
            [0x7C, 1], // (array (mut f64))
            [2, 0x7C, 0x7C, 2, 0x7C, 0x7C],
            Convert.FromHexString(
                "20004102FB06002202" // 第1引数を2個格納し、配列をlocal 2に保存する
                    + "41012001FB0E00" // array.setで添字1に第2引数を書き込む
                    + "20024100FB0B0020024101FB0B00" // array.getで添字0と1を読み取る
            ),
            locals: [1, 1, 0x64, 0]
        );
        var initial = WasmValue.FromF64Bits(0x8000_0000_0000_0000);
        var replacement = WasmValue.FromF64Bits(0x7FF8_0000_0000_0035);

        // Act
        var values = function.Invoke(context, [initial, replacement]).Values;

        // Assert
        await Assert.That((values[0], values[1])).IsEqualTo((initial, replacement));
    }

    [Test]
    [Arguments((byte)0x78, "4101FB0600", -128, 128, -1, 255)] // i8: i32.const 1; array.new
    [Arguments((byte)0x77, "FB080001", -32640, 32896, 32767, 32767)] // i16: array.new_fixed 0 1
    public async Task 詰め込み型のGC配列を初期化して更新する_格納幅に従って符号拡張またはゼロ拡張する(
        byte packedType,
        string creation,
        int signedInitial,
        int unsignedInitial,
        int signedAfterSet,
        int unsignedAfterSet
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        const string ReadBoth = "20024100FB0C0020024100FB0D00"; // array.get_sとarray.get_uで要素0を読む
        var function = CreateArrayFunction(
            context,
            [packedType, 1],
            [2, 0x7F, 0x7F, 4, 0x7F, 0x7F, 0x7F, 0x7F],
            Convert.FromHexString("2000" + creation + "2102" + ReadBoth + "200241002001FB0E00" + ReadBoth),
            locals: [1, 1, 0x64, 0]
        );

        // Act
        var values = function.Invoke(context, [WasmValue.FromI32(0x1_8080), WasmValue.FromI32(0x3_7FFF)]).Values;

        // Assert
        var actual = (values[0].AsI32(), values[1].AsI32(), values[2].AsI32(), values[3].AsI32());
        await Assert.That(actual).IsEqualTo((signedInitial, unsignedInitial, signedAfterSet, unsignedAfterSet));
    }

    [Test]
    [Arguments("D06AFB0F1A", WasmTrapReason.NullArrayReference)] // array.len
    [Arguments("D0004100FB0B001A", WasmTrapReason.NullArrayReference)] // array.get
    [Arguments("D0014100FB0C011A", WasmTrapReason.NullArrayReference)] // array.get_s
    [Arguments("D00041004101FB0E00", WasmTrapReason.NullArrayReference)] // array.set
    [Arguments("FB0800004100FB0B001A", WasmTrapReason.ArrayOutOfBounds)] // 空配列の添字0
    [Arguments("4101FB0701417FFB0D011A", WasmTrapReason.ArrayOutOfBounds)] // array.get_uの添字は符号なしのi32
    [Arguments("4101FB070041014101FB0E00", WasmTrapReason.ArrayOutOfBounds)] // array.setの添字が配列の長さと同じ
    public async Task GC配列へのアクセスがnullまたは範囲外である_原因と命令の位置を示してtrapする(
        string body,
        WasmTrapReason reason
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var binary = ReferenceControlModule.CreateBinary(
            [3, 0x5E, 0x7F, 1, 0x5E, 0x78, 1, 0x60, 0, 0],
            Convert.FromHexString(body),
            typeIndex: 2
        );
        var function = WasmModule.Decode(binary, WasmSpecVersion.Core3).Validate().Instantiate(context, []).GetFunction("f");
        var offset = Array.LastIndexOf(binary, (byte)0xFB);
        var diagnostic = reason == WasmTrapReason.NullArrayReference ? "null array reference" : "out of bounds array access";

        // Act & Assert
        var error = await Assert.That(() => function.Invoke(context, [])).ThrowsExactly<WasmTrapException>();
        using (Assert.Multiple())
        {
            await Assert.That(error!.Reason).IsEqualTo(reason);
            await Assert.That(error.Message).StartsWith(diagnostic);
            await Assert.That(error.Location).IsEqualTo(new WasmFailureLocation(WasmProcessingStage.Invoke, offset, 0));
        }
    }

    private static WasmFunction CreateArrayFunction(
        WasmExecutionContext context,
        byte[] element,
        byte[] signature,
        byte[] body,
        byte[]? locals = null
    )
    {
        return ReferenceControlModule
            .Create([2, 0x5E, .. element, 0x60, .. signature], body, typeIndex: 1, locals: locals)
            .Validate()
            .Instantiate(context, [])
            .GetFunction("f");
    }
}
