using System.Collections.Immutable;
using WasmSharp.Modules.Definitions;

namespace WasmSharp.Execution;

/// <summary>
/// インスタンスごとのデータセグメントの内容と破棄状態
/// </summary>
/// <param name="definition">内容を共有する不変のデータセグメント定義</param>
internal sealed class DataInstance(DataDefinition definition)
{
    /// <summary>
    /// 現在保持している不変のバイト列
    /// </summary>
    private ImmutableArray<byte> _bytes = definition.Bytes;

    /// <summary>
    /// 現在保持しているバイト数 破棄後は0
    /// </summary>
    internal uint Length => (uint)_bytes.Length;

    /// <summary>
    /// 指定範囲をメモリへ転送し、データセグメントの内容を保持する
    /// </summary>
    /// <param name="memory">転送先のメモリ</param>
    /// <param name="destination">メモリ内のコピー先の先頭バイト位置</param>
    /// <param name="source">データセグメント内のコピー元の先頭バイト位置</param>
    /// <param name="length">コピーするバイト数</param>
    /// <returns>転送に成功した場合はtrue いずれかの範囲が無効な場合はメモリを変更せずfalse</returns>
    internal bool TryInitialize(WasmMemory memory, ulong destination, uint source, uint length)
    {
        return TryGetBytes(source, length, 1, out var bytes) && memory.TryWrite(destination, bytes);
    }

    /// <summary>
    /// 指定したバイト位置から、指定個数の要素を格納するバイト列を取得します。
    /// </summary>
    /// <param name="source">データセグメント内の先頭バイト位置</param>
    /// <param name="count">読み取る要素数</param>
    /// <param name="elementWidth">1要素あたりのバイト数</param>
    /// <param name="bytes">成功時は指定範囲のバイト列、失敗時は空のバイト列</param>
    /// <returns>指定範囲が現在のデータセグメントに収まる場合はtrue、それ以外はfalse</returns>
    internal bool TryGetBytes(uint source, uint count, byte elementWidth, out ReadOnlySpan<byte> bytes)
    {
        var byteLength = (ulong)count * elementWidth;
        if (!UnsignedRange.Fits(source, byteLength, Length))
        {
            bytes = default;
            return false;
        }

        bytes = _bytes.AsSpan((int)source, (int)byteLength);
        return true;
    }

    /// <summary>
    /// 内容への参照を空のバイト列へ置き換える 繰り返し呼び出しても成功する
    /// </summary>
    internal void Drop()
    {
        _bytes = [];
    }
}
