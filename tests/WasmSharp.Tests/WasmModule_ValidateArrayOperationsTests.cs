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
    [Arguments("4200FB0800021A")] // i64を1個積み、2個要求する
    [Arguments("41084200FB0800011A1A")] // i32とi64を積み、最後のi64だけを要求する
    public async Task 到達不能なブロックでArrayNewFixedを検証する_ブロック内で積んだ値を指定個数まで初期値に使う(string body)
    {
        // Arrange
        var module = ReferenceControlModule.Create(
            [2, 0x5E, 0x7E, 0, 0x60, 0, 1, 0x7F],
            [0x41, 7, 0x02, 0x40, 0x00, .. Convert.FromHexString(body), 0x0B],
            typeIndex: 1
        );

        // Act
        var validated = module.Validate();

        // Assert
        await Assert.That(validated).IsSameReferenceAs(module);
    }

    [Test]
    [Arguments("FB0604", "unknown type 4: 参照する配列型が存在しません")]
    [Arguments("FB080300", "non-array type 3: 指定した型は配列型ではありません")]
    [Arguments("4100FB0702", "array type is not defaultable: 非nullの参照要素には初期値が必要")] // 要素数0でも非null参照は既定値にできない
    [Arguments("D00041004200FB0E00", "array is immutable: この配列の要素は変更できません")]
    [Arguments("D0014100FB0B01", "array is packed: 詰め込み要素の読み取りには拡張方法が必要")]
    [Arguments("D0004100FB0C00", "array is unpacked: 詰め込み要素だけを拡張できます")]
    [Arguments("D0004100FB0D00", "array is unpacked")]
    [Arguments("41004102FB0600", "type mismatch")] // i64の初期値にi32を渡す
    [Arguments("42004202FB0600", "type mismatch")] // 個数にi64を渡す
    [Arguments("4200FB080002", "type mismatch: 命令の入力値が不足")] // 固定要素が1個足りない
    [Arguments("4100FB080002", "type mismatch: 命令の入力型が一致しません")]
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
