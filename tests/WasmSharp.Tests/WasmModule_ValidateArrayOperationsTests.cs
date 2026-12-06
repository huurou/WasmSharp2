using WasmSharp.Exceptions;
using WasmSharp.Tests.Fixtures;

namespace WasmSharp.Tests;

internal partial class WasmModule_ValidateTests
{
    [Test]
    public async Task 到達不能な位置でArrayNewFixedの初期値が不足する_積まれた値の型が正しければ検証に成功する()
    {
        // Arrange
        var module = ReferenceControlModule.Create(
            [2, 0x5E, 0x7E, 0, 0x60, 0, 1, 0x64, 0], // (array i64), (func (result (ref 0)))
            [0x00, 0x42, 0, 0xFB, 8, 0, 2], // unreachable; i64.const 0; array.new_fixed 0 2
            typeIndex: 1
        );

        // Act
        var validated = module.Validate();

        // Assert
        await Assert.That(validated).IsSameReferenceAs(module);
    }

    [Test]
    [Arguments("FB0604", "unknown type 4")]
    [Arguments("FB080300", "non-array type 3")]
    [Arguments("4100FB0702", "array type is not defaultable")] // 要素数0でも非null参照は既定値にできない
    [Arguments("D00041004200FB0E00", "array is immutable")]
    [Arguments("D0014100FB0B01", "array is packed")]
    [Arguments("D0004100FB0C00", "array is unpacked")]
    [Arguments("D0004100FB0D00", "array is unpacked")]
    [Arguments("41004102FB0600", "type mismatch")] // i64の初期値にi32を渡す
    [Arguments("42004202FB0600", "type mismatch")] // 個数にi64を渡す
    [Arguments("4200FB080002", "type mismatch")] // 固定要素が1個足りない
    [Arguments("004200FB080102", "type mismatch")] // 到達不能でもスタック上のi64はi8に格納できない
    [Arguments("D0014100FB0B00", "type mismatch")] // 別の配列型の参照から読む
    [Arguments("D0004200FB0B00", "type mismatch")] // 添字にi64を渡す
    [Arguments("D00141004200FB0E01", "type mismatch")] // i8にi64を書き込む
    [Arguments("D06DFB0F", "type mismatch")] // array.lenにeqrefを渡す
    public async Task GC配列命令の型またはオペランドが不正である_検証時に命令の位置と理由を返す(
        string body,
        string diagnostic
    )
    {
        // Arrange
        var binary = ReferenceControlModule.CreateBinary(
            [
                4,
                0x5E,
                0x7E,
                0, // 0: (array i64)
                0x5E,
                0x78,
                1, // 1: (array (mut i8))
                0x5E,
                0x64,
                0x6F,
                1, // 2: (array (mut (ref extern)))
                0x60,
                0,
                0, // 3: (func)
            ],
            Convert.FromHexString(body),
            typeIndex: 3
        );
        var module = WasmModule.Decode(binary, WasmSpecVersion.Core3);
        var offset = Array.LastIndexOf(binary, (byte)0xFB);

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
