using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmFunction_InvokeTests
{
    private const byte BaseArray = 0;
    private const byte DerivedArray = 1;
    private const byte UnrelatedArray = 2;

    [Test]
    [Arguments(DerivedArray, DerivedArray, true, true)]
    [Arguments(DerivedArray, BaseArray, false, true)]
    [Arguments(BaseArray, DerivedArray, false, false)]
    [Arguments(UnrelatedArray, BaseArray, true, false)]
    [Arguments(UnrelatedArray, (byte)0x6A, false, true)] // (ref array)
    [Arguments(UnrelatedArray, (byte)0x6D, false, true)] // (ref eq)
    [Arguments(null, BaseArray, true, true)]
    [Arguments(null, BaseArray, false, false)]
    public async Task 配列参照の型を調べてキャストする_生成時の型と継承関係とnull可否で成否が決まる(
        byte? sourceType,
        byte targetType,
        bool nullable,
        bool expectedMatch
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var value = CreateArrayCastOperand(context, sourceType);
        var test = CreateArrayHierarchyFunction(
            context,
            [1, 0x6E, 1, 0x7F],
            [0x20, 0, 0xFB, nullable ? (byte)0x15 : (byte)0x14, targetType]
        );
        var cast = CreateArrayHierarchyFunction(
            context,
            [1, 0x6E, 1, 0x6E],
            [0x20, 0, 0xFB, nullable ? (byte)0x17 : (byte)0x16, targetType]
        );

        // Act
        var result = test.Invoke(context, [value]).Values.Single().AsI32();
        if (expectedMatch)
        {
            var castValue = cast.Invoke(context, [value]).Values.Single();

            // Assert
            using (Assert.Multiple())
            {
                await Assert.That(result).IsEqualTo(1);
                await Assert.That(castValue).IsEqualTo(value);
            }
            return;
        }

        // Act & Assert
        var error = await Assert.That(() => cast.Invoke(context, [value])).ThrowsExactly<WasmTrapException>();
        using (Assert.Multiple())
        {
            await Assert.That(result).IsEqualTo(0);
            await Assert.That(error!.Reason).IsEqualTo(WasmTrapReason.CastFailure);
            await Assert.That(error.Message).StartsWith("cast failure");
        }
    }

    [Test]
    [Arguments(DerivedArray, false, true)]
    [Arguments(UnrelatedArray, true, false)]
    [Arguments(null, true, true)]
    [Arguments(null, false, false)]
    public async Task 配列参照のキャストで分岐する_両命令が元の参照を保ち互いに逆の経路を選ぶ(
        byte? sourceType,
        bool nullable,
        bool matches
    )
    {
        // Arrange
        var context = new WasmExecutionContext();
        var value = CreateArrayCastOperand(context, sourceType);
        WasmFunction Branch(byte opcode)
        {
            // blockから分岐したら元の参照と1を返し、分岐しなければblock内で元の参照と0を返す。
            var flags = nullable ? (byte)3 : (byte)1;
            return CreateArrayHierarchyFunction(
                context,
                [1, 0x6E, 2, 0x6E, 0x7F],
                [0x02, 0x6E, 0x20, 0, 0xFB, opcode, flags, 0, 0x6E, BaseArray, 0x41, 0, 0x0F, 0x0B, 0x41, 1]
            );
        }
        var onCast = Branch(0x18);
        var onCastFail = Branch(0x19);

        // Act
        var onCastResult = onCast.Invoke(context, [value]).Values;
        var onCastFailResult = onCastFail.Invoke(context, [value]).Values;

        // Assert
        using (Assert.Multiple())
        {
            await Assert.That((onCastResult[0], onCastResult[1].AsI32())).IsEqualTo((value, matches ? 1 : 0));
            await Assert.That((onCastFailResult[0], onCastFailResult[1].AsI32())).IsEqualTo((value, matches ? 0 : 1));
        }
    }

    [Test]
    public async Task 配列参照をref_eqで比較する_要素が同じでも同じ配列への参照だけが等しい()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var allocate = CreateArrayAllocator(context, BaseArray);
        var compare = CreateArrayHierarchyFunction(context, [2, 0x6D, 0x6D, 1, 0x7F], [0x20, 0, 0x20, 1, 0xD3]);
        var first = allocate.Invoke(context, []).Values.Single();
        var second = allocate.Invoke(context, []).Values.Single();

        // Act
        var same = compare.Invoke(context, [first, first]).Values.Single().AsI32();
        var different = compare.Invoke(context, [first, second]).Values.Single().AsI32();

        // Assert
        await Assert.That((same, different)).IsEqualTo((1, 0));
    }

    [Test]
    public async Task 同じ配列を指す配列参照とホスト参照を外部化して戻す_参照の種類を区別しどちらからも元の配列を取得できる()
    {
        // Arrange
        var context = new WasmExecutionContext();
        var array = CreateArrayCastOperand(context, DerivedArray);
        var target = array.AsArrayRef();
        var host = WasmValue.FromHostRef(target);
        var (internalize, externalize) = CreateNonNullExternConversions(context);

        // Act
        var externalArray = externalize.Invoke(context, [array]).Values.Single();
        var restoredArray = internalize.Invoke(context, [externalArray]).Values.Single();
        var externalHost = externalize.Invoke(context, [host]).Values.Single();
        var restoredHost = internalize.Invoke(context, [externalHost]).Values.Single();

        // Assert
        using (Assert.Multiple())
        {
            await Assert.That(externalArray.AsExternRef()).IsSameReferenceAs(target);
            await Assert.That(restoredArray.AsArrayRef()).IsSameReferenceAs(target);
            await Assert.That(restoredHost.AsHostRef()).IsSameReferenceAs(target);
        }
    }

    private static WasmValue CreateArrayCastOperand(WasmExecutionContext context, byte? sourceType)
    {
        return sourceType is { } type
            ? CreateArrayAllocator(context, type).Invoke(context, []).Values.Single()
            : WasmValue.FromNullReference(WasmValueKind.ArrayRef);
    }

    private static WasmFunction CreateArrayAllocator(WasmExecutionContext context, byte typeIndex)
    {
        // (result arrayref) (array.new_fixed typeIndex 1 (i32.const 42))
        return CreateArrayHierarchyFunction(context, [0, 1, 0x6A], [0x41, 42, 0xFB, 8, typeIndex, 1]);
    }

    private static WasmFunction CreateArrayHierarchyFunction(WasmExecutionContext context, byte[] signature, byte[] body)
    {
        var arrays = Convert.FromHexString(
            "50005E7F00" // 0: (sub (array i32))
                + "4F01005E7F00" // 1: (sub final 0 (array i32))
                + "5E7F00" // 2: (array i32)
        );
        return ReferenceControlModule
            .Create([4, .. arrays, 0x60, .. signature], body, typeIndex: 3)
            .Validate()
            .Instantiate(context, [])
            .GetFunction("f");
    }
}
