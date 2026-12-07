namespace WasmSharp.Instructions;

/// <summary>
/// 命令のスタック効果
/// </summary>
internal enum StackEffectKind
{
    /// <summary>
    /// スタック効果の処理が未対応
    /// </summary>
    Unsupported,

    /// <summary>
    /// 32ビット整数をスタックに積む
    /// </summary>
    PushI32,

    /// <summary>
    /// 64ビット整数をスタックに積む
    /// </summary>
    PushI64,

    /// <summary>
    /// 32ビット浮動小数点数をスタックに積む
    /// </summary>
    PushF32,

    /// <summary>
    /// 64ビット浮動小数点数をスタックに積む
    /// </summary>
    PushF64,

    /// <summary>
    /// 関数の終端で戻り値を確定する
    /// </summary>
    FunctionEnd,

    /// <summary>
    /// 実行を中断し、型スタックを到達不能にする
    /// </summary>
    Unreachable,

    /// <summary>
    /// 関数型に従って引数を取り除き結果を積む
    /// </summary>
    Call,

    /// <summary>
    /// 関数の宣言結果を取り出して到達不能にする
    /// </summary>
    Return,

    /// <summary>
    /// 任意の型の値を1個取り除く
    /// </summary>
    Drop,

    /// <summary>
    /// 指定localの型の値を積む
    /// </summary>
    LocalGet,

    /// <summary>
    /// 指定localの型の値を取り除く
    /// </summary>
    LocalSet,

    /// <summary>
    /// 指定localの型の値を確認しスタックに残す
    /// </summary>
    LocalTee,

    /// <summary>
    /// 指定globalの型の値を積む
    /// </summary>
    GlobalGet,

    /// <summary>
    /// 指定したmutable globalの型の値を取り除く
    /// </summary>
    GlobalSet,

    /// <summary>
    /// 型スタックを変更しない
    /// </summary>
    None,

    /// <summary>
    /// 数値signatureの入力を取り除き結果を1個積む
    /// </summary>
    Numeric,

    /// <summary>
    /// block型の引数と結果を持つ制御frameを開始する
    /// </summary>
    Block,

    /// <summary>
    /// loop型の引数と結果を持つ制御frameを開始する
    /// </summary>
    Loop,

    /// <summary>
    /// i32条件を取り除き、if型の制御frameを開始する
    /// </summary>
    If,

    /// <summary>
    /// thenの結果を確定し、elseの入力へ戻す
    /// </summary>
    Else,

    /// <summary>
    /// 現在の制御frameを終了し、その結果を外側へ積む
    /// </summary>
    ControlEnd,

    /// <summary>
    /// ラベルの値を取り出して到達不能にする
    /// </summary>
    Branch,

    /// <summary>
    /// i32条件を取り除き、非分岐経路にラベルの値を残す
    /// </summary>
    BranchIf,

    /// <summary>
    /// nullを取り除いて分岐し、非nullなら参照を残す
    /// </summary>
    BranchOnNull,

    /// <summary>
    /// 非nullなら参照を含めて分岐し、nullなら取り除く
    /// </summary>
    BranchOnNonNull,

    /// <summary>
    /// キャストが成功したら対象型をラベルに渡し、失敗したら元の型の参照を残す
    /// </summary>
    BranchOnCast,

    /// <summary>
    /// キャストが失敗したら元の型の参照をラベルに渡し、成功したら対象型の参照を残す
    /// </summary>
    BranchOnCastFail,

    /// <summary>
    /// i32選択値とラベルの値を取り出して到達不能にする
    /// </summary>
    BranchTable,

    /// <summary>
    /// i32条件と同じ数値型の2候補を取り除き、候補型の値を積む
    /// </summary>
    Select,

    /// <summary>
    /// i32条件と注釈型の2候補を取り除き、注釈型の値を積む
    /// </summary>
    TypedSelect,

    /// <summary>
    /// 対象メモリのアドレス型の値を取り除き、読み出した値を積む
    /// </summary>
    MemoryLoad,

    /// <summary>
    /// 書き込む値と対象メモリのアドレス型の値を取り除く
    /// </summary>
    MemoryStore,

    /// <summary>
    /// 指定したメモリのアドレス型で現在のページ数を積む
    /// </summary>
    MemorySize,

    /// <summary>
    /// 指定したメモリのアドレス型で増分を取り除き、同じ型で拡張前のページ数を積む
    /// </summary>
    MemoryGrow,

    /// <summary>
    /// 宛先、コピー元または充填値、長さを表す3つの整数を取り除く
    /// </summary>
    MemoryBulk,

    /// <summary>
    /// 即値の参照型を持つnullを積む
    /// </summary>
    PushReference,

    /// <summary>
    /// 参照型の値を取り除き、null判定の結果をi32で積む
    /// </summary>
    RefIsNull,

    /// <summary>
    /// 2個のeq参照を取り除き、同一性の判定結果をi32で積む
    /// </summary>
    RefEq,

    /// <summary>
    /// 対象型と同じ参照階層の値を取り除き、型判定の結果をi32で積む
    /// </summary>
    RefTest,

    /// <summary>
    /// 対象型と同じ参照階層の値を取り除き、対象型の参照として積む
    /// </summary>
    RefCast,

    /// <summary>
    /// 定数式と共有する単項演算の入力型を検証し、入力のnull可否を引き継いだ参照型を積む
    /// </summary>
    ConstantReference,

    /// <summary>
    /// nullを許可するi31参照を取り除き、i32を積む
    /// </summary>
    I31Get,

    /// <summary>
    /// 宣言順のフィールド値を取り除き、非nullの構造体参照を積む
    /// </summary>
    StructNew,

    /// <summary>
    /// フィールドを既定値で初期化した非nullの構造体参照を積む
    /// </summary>
    StructNewDefault,

    /// <summary>
    /// 構造体参照を取り除き、指定したフィールドの値を積む
    /// </summary>
    StructGet,

    /// <summary>
    /// フィールドの値と書き込み先の構造体参照を取り除く
    /// </summary>
    StructSet,

    /// <summary>
    /// 初期値と要素数を取り除き、非nullの配列参照を積むスタック効果
    /// </summary>
    ArrayNew,

    /// <summary>
    /// 要素数を取り除き、既定値で初期化した配列への非null参照を積むスタック効果
    /// </summary>
    ArrayNewDefault,

    /// <summary>
    /// 即値で指定した個数の値を取り除き、非nullの配列参照を積むスタック効果
    /// </summary>
    ArrayNewFixed,

    /// <summary>
    /// セグメント内の開始位置と要素数を取り除き、非nullの配列参照を積むスタック効果
    /// </summary>
    ArrayNewSegment,

    /// <summary>
    /// 配列参照と添字を取り除き、要素の値を積むスタック効果
    /// </summary>
    ArrayGet,

    /// <summary>
    /// 配列参照、添字、書き込む値を消費するスタック効果
    /// </summary>
    ArraySet,

    /// <summary>
    /// 配列参照を取り除き、要素数をi32として積むスタック効果
    /// </summary>
    ArrayLen,

    /// <summary>
    /// 配列参照、開始位置、書き込む値、要素数を消費するスタック効果
    /// </summary>
    ArrayFill,

    /// <summary>
    /// コピー先とコピー元の配列参照と開始位置、およびコピーする要素数を消費するスタック効果
    /// </summary>
    ArrayCopy,

    /// <summary>
    /// 配列参照、書き込み先の添字、セグメント内の開始位置、要素数を消費するスタック効果
    /// </summary>
    ArrayInitSegment,

    /// <summary>
    /// 最上位の参照を非nullに絞り込む
    /// </summary>
    RefAsNonNull,

    /// <summary>
    /// 指定関数のfuncrefを積む
    /// </summary>
    RefFunc,

    /// <summary>
    /// テーブルのアドレス型の要素添字を取り除き、要素の参照型の値を積む
    /// </summary>
    TableGet,

    /// <summary>
    /// テーブルの参照型の値とアドレス型の要素添字を取り除く
    /// </summary>
    TableSet,

    /// <summary>
    /// 長さとセグメント内の開始位置をi32で取り除き、コピー先の開始位置をテーブルのアドレス型で取り除く
    /// </summary>
    TableInit,

    /// <summary>
    /// 要素セグメントを破棄し、スタックを変更しない
    /// </summary>
    ElementDrop,

    /// <summary>
    /// 両テーブルのうち幅が小さい方のアドレス型でコピーの長さを取り除く。
    /// 次にコピー元、コピー先の開始位置をそれぞれのアドレス型で取り除く
    /// </summary>
    TableCopy,

    /// <summary>
    /// アドレス型の増分と参照型の初期値を取り除き、増大前の要素数をアドレス型で積む
    /// </summary>
    TableGrow,

    /// <summary>
    /// テーブルの要素数をアドレス型で積む
    /// </summary>
    TableSize,

    /// <summary>
    /// テーブルのアドレス型の長さ、要素の参照型の値、同じアドレス型の開始位置を順に取り除く
    /// </summary>
    TableFill,

    /// <summary>
    /// テーブルのアドレス型の要素添字と指定した関数型の引数を取り除き、結果を積む
    /// </summary>
    CallIndirect,

    /// <summary>
    /// 関数参照と指定した関数型の引数を取り除き、結果を積む
    /// </summary>
    CallRef,

    /// <summary>
    /// 128ビットvectorをスタックに積む
    /// </summary>
    PushV128,

    /// <summary>
    /// v128と対象メモリのアドレス型の値を取り除き、指定したlaneを置き換えたv128を積む
    /// </summary>
    MemoryLoadLane,

    /// <summary>
    /// v128と対象メモリのアドレス型の値を取り除き、指定したlaneを書き込む
    /// </summary>
    MemoryStoreLane,
}
