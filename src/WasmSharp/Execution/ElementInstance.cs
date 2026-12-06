namespace WasmSharp.Execution;

/// <summary>
/// インスタンスごとの評価済み要素列と破棄状態
/// </summary>
/// <param name="values">要素型が検証済みの参照列</param>
internal sealed class ElementInstance(ReadOnlySpan<WasmValue> values)
{
    /// <summary>
    /// 現在保持している参照列
    /// </summary>
    private WasmValue[] _values = values.ToArray();

    /// <summary>
    /// 現在保持している要素数 破棄後は0
    /// </summary>
    internal uint Length => (uint)_values.Length;

    /// <summary>
    /// 指定範囲をtableへ転送し、供給元の参照列を保持する
    /// </summary>
    /// <param name="table">要素型が一致する転送先table</param>
    /// <param name="destination">table内のコピー先の先頭要素位置</param>
    /// <param name="source">要素列内のコピー元の先頭要素位置</param>
    /// <param name="length">コピーする要素数</param>
    /// <returns>転送に成功した場合はtrue いずれかの範囲が無効な場合はtableを変更せずfalse</returns>
    internal bool TryInitialize(WasmTable table, ulong destination, uint source, uint length)
    {
        return TryGetValues(source, length, out var values) && table.TryWrite(destination, values);
    }

    /// <summary>
    /// 要素セグメントの指定範囲から評価済みの参照を取得します。
    /// </summary>
    /// <param name="source">要素セグメント内の先頭要素の添字</param>
    /// <param name="length">読み取る要素数</param>
    /// <param name="values">成功時は指定範囲の参照列、失敗時は空の参照列</param>
    /// <returns>指定範囲が現在の要素セグメントに収まる場合はtrue、それ以外はfalse</returns>
    internal bool TryGetValues(uint source, uint length, out ReadOnlySpan<WasmValue> values)
    {
        if (!UnsignedRange.Fits(source, length, Length))
        {
            values = default;
            return false;
        }

        values = _values.AsSpan((int)source, (int)length);
        return true;
    }

    /// <summary>
    /// 保持する参照列を空にする 繰り返し呼び出しても成功する
    /// </summary>
    internal void Drop()
    {
        _values = [];
    }
}
