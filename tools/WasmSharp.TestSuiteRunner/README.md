# Test Suite Runner

固定したWebAssembly Core 2.0公式スイートを生成・実行し、保存済み結果との回帰比較を行うCLIです。WasmSharpの公開APIで全commandを処理し、結果と診断をJSONに保存します。Core 3.0では、公式テスト素材の生成・変換結果の比較と、既存のランタイム機能による実行を行えます。

## 準備と起動

.NET 11と、各OS向けの公式配布版の`wasm-tools 1.263.0`を使用します。Core 2.0とCore 3.0の入力は版別の仕様サブモジュールにあり、両版の素材を同じ実行ファイルで変換できます。生成済み素材の実行にはmanifestとそこから参照されるファイルを使用します。[固定入力と変換器の取得手順](../../thirdParties/README.md)

リポジトリルートでReleaseビルドを行い、生成されたapphostを起動します。以下はPowerShellでの例です。

```powershell
dotnet build WasmSharp2.slnx -c Release --warnaserror
$runner = './tools/WasmSharp.TestSuiteRunner/bin/Release/net11.0/WasmSharp.TestSuiteRunner.exe'
& $runner --help
```

Linuxではランナーの実行ファイル名を`WasmSharp.TestSuiteRunner`に、変換器をLinux用の`wasm-tools`に読み替えます。各操作の説明は`<操作> --help`でも表示できます。相対pathは起動時の作業ディレクトリが基準です。

## 操作

| 操作 | 必須引数 | 処理 |
| --- | --- | --- |
| `generate`（既定のCore 2.0） | `--spec-root`、`--wasm-tools`、`--output` | 固定147入力を変換・照合し、出力ディレクトリに`manifest.json`と素材を保存する。 |
| `generate --profile core3` | `--spec-root`、`--wasm-tools`、`--output` | 固定255入力を変換・照合し、出力ディレクトリに`manifest.json`と素材を保存する。 |
| `run` | `--manifest`、`--output` | manifestと相対配置の素材から全commandを実行し、結果JSONを保存する。manifestの`profile.id`に対応する固定profileの仕様の版でDecode・Validateする。 |
| `baseline-save` | `--input`、`--output` | 完了したmanifestまたは実行結果JSONを同じ内容でコピーする。既存baselineの上書きもこの操作で行う。 |
| `compare-conversion` | `--baseline`、`--current`、`--output` | 保存した2つのmanifestの入力・生成物・変換条件を比較する。 |
| `compare-run` | `--baseline`、`--current`、`--output` | 保存した2つの実行結果をケース単位で比較し、以前passedだったケースの変化・欠落を回帰として記録する。 |
| `verify` | `--input` | 保存した1つの実行結果から、固定スイート全体の最終判定と理由を表示する。 |

保存・比較・最終判定は再生成や再実行を行いません。比較はbaselineを変更しません。全件の処理と記録が完了した結果はfailed等を含んでいてもbaselineに保存できますが、未処理・件数未確定・出力失敗が残る結果は保存できません。

生成先は未作成または空の専用ディレクトリにします。固定ソース配下とその祖先は指定できません。JSON出力は入力自身を指定できず、`baseline-save`以外では既存ファイルも上書きできません。繰り返し実行するときは新しい出力先を指定してください。

## Core 3.0の素材生成と比較

[固定入力と変換器の取得手順](../../thirdParties/README.md)に従い、入力と配布版`wasm-tools`を用意します。`--spec-root`には`test/core`を含む親ディレクトリを渡します。以下はWindows x64での例です。各コマンドで終了0を確認してから次へ進みます。

```powershell
$spec3Root = './thirdParties/WebAssembly-spec-core3'
$wasmTools = './artifacts/wasm-tools-1.263.0-x86_64-windows/wasm-tools.exe'
& $runner generate --profile core3 --spec-root $spec3Root --wasm-tools $wasmTools --output artifacts/core3-corpus-1
& $runner generate --profile core3 --spec-root $spec3Root --wasm-tools $wasmTools --output artifacts/core3-corpus-2
& $runner compare-conversion --baseline artifacts/core3-corpus-1/manifest.json --current artifacts/core3-corpus-2/manifest.json --output artifacts/core3-conversion-diff.json
```

manifestは`profile.wasm_tools`に固定版とcommitを、`provenance`に実行ファイルの観測版とSHA-256を記録します。入力ごとに実際の引数、終了値、標準出力・標準エラー、生成物の相対pathとSHA-256、全commandと素材参照の一覧を保存します。変換器が出力したJSON、期待値・期待診断、不正バイナリを含む素材は書き換えません。`module_type: text`はテキスト素材として識別し、`binary_filename`が併記されていれば、そのバイナリも別の参照として保存・照合します。変換や照合に失敗した入力は`runner_error`として残ります。

Windows x64の公式配布版で255入力、65,193command、JSON255件・Wasm5,898件・WAT1,241件を確認しました。異なる出力先での比較では条件差・出典差・入力と素材の差・未比較がいずれも0件でした。Core 3.0の変換成功はWasmSharpでの実行や適合を意味しません。

## Core 3.0の実行

生成したCore 3.0のmanifestは、Core 2.0と同じ`run`で実行します。`run`はmanifestの`profile.id`から固定profileを選び、条件や対象入力が固定profileと一致しない場合は別の版へ読み替えず終了2で拒否します。

```powershell
& $runner run --manifest artifacts/core3-corpus-1/manifest.json --output artifacts/core3-run-1.json
```

結果JSONの`spec_version`には、全moduleのDecode・Validateへ渡した仕様の版（`Core2`または`Core3`）を記録します。この項目がない従来の結果はCore 2.0の実行として読み取ります。`compare-run`は`spec_version`または`profile`が異なる結果を条件差として報告し、ケース単位の回帰を判定しません。

`module_definition`は素材のDecode・Validateだけを行い、リソースの割り当て・importのリンク・startの実行は行いません。`module_instance`は同じ検証済みの定義を再Decode・再Validateせずにインスタンス化し、成功するたびに独立したinstanceを生成します。定義名とmodule識別子は別々に管理し、名前を省略した`module_instance`は直近の定義から直近のinstanceを作ります。通常の`module`も、Validateに成功した定義を後続の`module_instance`へ提供します。定義が成立しなかった場合、それを参照する`module_instance`や、そのinstanceを使う後続commandは`blocked`となり、`cause.origins`から元の定義の分類をたどれます。

公式入力はmanifestの`profile.inputs`に固定した`test/core`配下のWASTと、それを変換した素材だけです。`tests`配下の`core3-script.json`や変換器の代替プログラムはCLIの動作確認用の補助入力であり、公式ケースの結果には含めません。`assert_exception`は未捕捉のWasm例外を期待します。actionの正常終了、trap、exhaustionは`failed`、必要なセットアップの不成立は原因付きの`blocked`として記録します。ランタイムが未対応を報告したケースは`runtime_unsupported`になります。`verify`は引き続きCore 2.0全体の最終判定専用です。

### Core 3.0の初回実行結果baseline

Core 3.0の機能追加前に、WasmSharpとランナーのリビジョン`a092e8211188b9f23ca31061ac68d7e1eb5c3a06`で固定検証プロファイル`core3`（`spec_version`は`Core3`）を実行しました。後続の実行結果と比較できるよう、`baseline-save`が保存した`run-baseline.json`をZIPに収録しています。[Core 3.0の初回実行結果baseline](../../baselines/core3/initial-run.zip)

1回の`run`で固定255入力の65,193ケースを処理しました。元入力の相対パスと0始まりのcommand順序を固定素材と照合し、重複・欠落・未処理・件数未確定はすべて0件でした。全入力で変換に成功し、素材のSHA-256の不一致と入力単位の`runner_error`も0件でした。

| 公式ケース | `passed` | `failed` | `runtime_unsupported` | `runner_error` | `out_of_scope` | `blocked` |
| --- | ---: | ---: | ---: | ---: | ---: | ---: |
| セットアップ | 1,762 | 450 | 31 | 0 | 7 | 59 |
| 単独action | 188 | 0 | 0 | 0 | 0 | 157 |
| assertion | 57,092 | 550 | 32 | 0 | 1,234 | 3,631 |
| 合計 | 59,042 | 1,000 | 63 | 0 | 1,241 | 3,847 |

`runtime_unsupported`の63件では、すべてランタイムが`WasmUnsupportedFeatureException`で未対応の機能を示しています。`out_of_scope`の1,241件はすべて`module_type`が`text`のケースです。`blocked`の3,847件は`cause.direct`をたどった起点がすべて`cause.origins`と一致し、`failed`に起因するものが3,704件、`runtime_unsupported`に起因するものが140件、`out_of_scope`に起因するものが3件でした。

上記の`run`で作成した`artifacts/core3-run-1.json`を比較するには、リポジトリルートでZIPを展開します。展開後の`run-baseline.json`のSHA-256は`d838a6edc90a6a8eb3cc5f3d49eee1a6734917d47b7ba973db91a2419a671aae`です。

```powershell
Expand-Archive -LiteralPath ./baselines/core3/initial-run.zip -DestinationPath ./artifacts/core3-initial-baseline
& $runner compare-run --baseline artifacts/core3-initial-baseline/run-baseline.json --current artifacts/core3-run-1.json --output artifacts/core3-initial-comparison.json
```

展開したbaselineと保存元を比較すると、条件差・出典差・入力と素材の差・ケースの変化・追加・欠落・未比較・回帰はすべて0件でした。`compare-run`は比較を完了し、比較対象に`failed`が1,000件あるため終了値1を返しました。
期待値の照合を更新したリビジョン`5acb4d88f14d1125dd9544a8798ff37ad342f09d`でも同じmanifestを再実行し、全65,193ケースの結果が初回のbaselineと一致することを確認しました。

### GC参照とi31の受入結果

GC参照とi31の実装着手前の`102855a`と、同じ固定素材・検証プロファイルで比較しました。Core 3.0では全65,193件のうち62,879件が成立し、着手前から104件増えました。回帰・欠落・未比較・不一致・ランナー異常はすべて0件でした。[Issue #14](https://github.com/huurou/WasmSharp2/issues/14)・[公式ケースの受入条件](https://github.com/huurou/WasmSharp2/issues/90)

| 公式入力 | 入力内のcommand順序（0始まり、両端を含む） | 着手前の成立件数 | 変更後の成立件数 |
| --- | --- | ---: | ---: |
| `gc/i31.wast` | 0–72 | 2 | 73 |
| `gc/ref_eq.wast` | 83–88 | 0 | 6 |
| `gc/br_on_cast.wast` | 34–36 | 0 | 3 |
| `gc/br_on_cast_fail.wast` | 34–36 | 0 | 3 |
| `gc/type-subtyping.wast` | 17–29、44–51 | 0 | 21 |

この106件のうち、ランタイム未対応だった24件と前提不成立だった80件が成立しました。表の範囲外で分類が変わったケースはありません。`ref_null.wast`のcommand 0と6は、GC参照型をデコードした先で、例外参照型が未対応であることを報告するようになり、診断のバイト位置が変わりました。

`gc/extern.wast`は最初のmoduleで構造体・配列型を定義するため、後続17件はすべて前提不成立でした。`gc/ref_test.wast`と`gc/ref_cast.wast`に残った前提不成立も、すべて構造体・配列の型定義（`aggregate type`）の未対応に起因します。公開CLIの直接テストで、i31の0とnullの区別、番号付きのホスト参照と外部参照の相互変換、内部のホスト参照に対する`ref.test (ref eq)`と`ref.test (ref any)`の結果を確認しました。[参照値の公開CLIテスト](../../tests/WasmSharp.TestSuiteRunner.Tests/RunnerCli_RunTests.References.cs)

Core 3.0全体で残ったランタイム未対応は226件、対象外は1,241件、前提不成立は847件でした。前提不成立のうち844件は未対応機能に依存し、残る3件は従来からテキスト形式で対象外の`comments.wast`のcommand 4に依存するcommand 5–7です。このため`run`は終了1、`compare-run`は終了0でした。Core 2.0では従来どおり全53,907件のうち52,830件が成立し、1,077件が対象外でした。全ケースの分類・期待診断・実際の公開診断が一致し、`run`・`compare-run`・`verify`はいずれも終了0でした。

### GC構造体の受入結果

GC構造体の実装着手前の`522fd1b`と同じ公式テスト素材・検証プロファイルで、Core 3.0の255入力・65,193件を実行しました。構造体の生成・フィールド操作、参照の型判定・キャスト・分岐、再帰グループとサブタイプについて、必要な機能が揃った112件がすべて成立しました。[Issue #15](https://github.com/huurou/WasmSharp2/issues/15)・[公式ケースの受入条件](https://github.com/huurou/WasmSharp2/issues/95)

| 公式入力 | 入力内のcommand順序（0始まり、両端を含む） | 着手前のランタイム未対応 | 着手前の前提不成立 | 変更後の成立 |
| --- | --- | ---: | ---: | ---: |
| `gc/struct.wast` | 0、2–29 | 10 | 19 | 29 |
| `gc/type-subtyping.wast` | 1–5、8–12、34–43、62–76、90、94、97、100、105–108 | 33 | 10 | 43 |
| `type-rec.wast` | 3–22 | 15 | 5 | 20 |
| `gc/br_on_cast.wast` | 27–33 | 5 | 2 | 7 |
| `gc/br_on_cast_fail.wast` | 27–33 | 5 | 2 | 7 |
| `gc/ref_test.wast` | 68–70 | 1 | 2 | 3 |
| `gc/ref_cast.wast` | 42–44 | 1 | 2 | 3 |
| 合計 | | 70 | 42 | 112 |

`gc/struct.wast`のcommand 8では、`struct.new_default`で生成した構造体を`anyref`として返す関数に対し、`structref`の期待値が成立しました。参照先は非nullで、入力内の最初のtokenは0でした。公開CLIの直接テストでは、構造体が`structref`・`eqref`に一致すること、i31とnullを構造体から区別すること、同じ構造体を外部化しても同じtokenを保ち、別々に生成した空の構造体には異なるtokenを割り当てることを確認しました。command 1はテキスト形式の不正な型宣言（`duplicate field`）で、従来どおり対象外です。[参照値の公開CLIテスト](../../tests/WasmSharp.TestSuiteRunner.Tests/RunnerCli_RunTests.References.cs)

Core 3.0全体の成立は62,879件から62,991件に増え、表の範囲外で分類が変わったケースはありません。`compare-run`で記録が変わった135件のうち、残りの23件は診断の差です。

- `gc/br_on_cast.wast`、`gc/br_on_cast_fail.wast`、`gc/extern.wast`、`gc/ref_cast.wast`、`gc/ref_eq.wast`、`gc/ref_test.wast`の各command 0と`gc/type-subtyping.wast`のcommand 95では、構造体型の先の配列型で未対応を報告するため、診断位置と未検査範囲が変わりました。
- `ref.wast`のcommand 1–12、`type-equivalence.wast`のcommand 5、`type-rec.wast`のcommand 1–2では、`unknown type`に続く補足が関数型と構造体型の両方に対応しました。`gc/type-subtyping.wast`のcommand 109では、`sub type`に続く補足に上位型が関数型である条件が加わりました。16件とも期待診断に一致しました。

残ったランタイム未対応156件を公開診断で分類し、前提不成立805件の`cause.direct`を起点までたどって全件で`cause.origins`と照合しました。配列型の56件では、診断位置にある固定バイナリのバイトがすべて`0x5e`（配列型）でした。

| 前提不成立の原因・担当 | ランタイム未対応 | その原因に依存する前提不成立 |
| --- | ---: | ---: |
| GC配列・構造体との混在（[#16](https://github.com/huurou/WasmSharp2/issues/16)・[#21](https://github.com/huurou/WasmSharp2/issues/21)） | 56 | 445 |
| 末尾呼び出し（[#17](https://github.com/huurou/WasmSharp2/issues/17)） | 48 | 117 |
| タグ付きWasm例外（[#18](https://github.com/huurou/WasmSharp2/issues/18)・[#19](https://github.com/huurou/WasmSharp2/issues/19)） | 44 | 171 |
| Relaxed SIMD（[#20](https://github.com/huurou/WasmSharp2/issues/20)） | 8 | 69 |
| テキスト形式の`comments.wast`のcommand 4 | 0 | 3（command 5–7） |

Core 3.0の対象外1,241件はすべてテキスト形式でした。`comments.wast`の3件が対象外に依存するため`run`は終了1で、`compare-run`は終了0でした。入力異常・未処理・不一致・ランナー異常・回帰・欠落・未比較はすべて0件でした。

Core 2.0では147入力・53,907件を実行し、52,830件が成立、1,077件が対象外でした。着手前および保存済みのwasm-tools版baselineと、全ケースの分類・期待診断・実際の公開診断が一致しました。`run`・`compare-run`・`verify`はいずれも終了0でした。

### GC配列の受入結果

[GC配列(#16)](https://github.com/huurou/WasmSharp2/issues/16)の着手前(`fcbf75f`)と実装後(`8a88929`)を版別に比較しました。Core 2.0用とCore 3.0用の固定manifestは別々です。各版では着手前後で同じmanifestを使いました。[受入条件(#104)](https://github.com/huurou/WasmSharp2/issues/104)

セグメント転送と型検証の変更を含む`697bdc8`でも、各版の同じmanifestで再実行しました。`fcbf75f`と比べてCore 2.0は診断を含む全件の記録が一致し、Core 3.0は配列の234件と構造体・配列を併用する267件が新たに成立しました。両版とも回帰・欠落はありませんでした。

| 版 | `profile.id` | この比較に使ったmanifestのSHA-256 |
| --- | --- | --- |
| Core 2.0 | `core2` | `a8ffe33878083e86aa65bcdee95660b264f28510a9be89282444adb1c20a30fb` |
| Core 3.0 | `core3` | `fae0dc8dc654063bc094674fc4aa9ad3df8ba464ec69c06bc97e24a264cfaaf0` |

`compare-run`の比較キーは`(input_path, command_index)`です。以下のパスは`test/core`からの相対パス、番号は入力内の0始まりのcommand順序で、範囲の両端を含みます。

構造体との混在を前提としない配列の公式ケースでは、`gc/array*.wast`の7入力225件と、可変性のバイナリ表現やサブタイプを調べる9件の計234件が新たに成立しました。`gc/array.wast`の0は配列の要素型に抽象型`(ref struct)`を含みますが、構造体の定義や生成は必要ありません。

| 公式入力 | command順序 | 主な確認内容 | 着手前の未対応 | 着手前の前提不成立 | 変更後の成立 |
| --- | --- | --- | ---: | ---: | ---: |
| `gc/array.wast` | 0–53 | 再帰配列型、生成と定数式、読み書き、詰め込み型、長さ、null・範囲外のtrap | 13 | 41 | 54 |
| `gc/array_fill.wast` | 0–16 | 可変配列の指定範囲の更新、末尾から長さ0の操作 | 4 | 13 | 17 |
| `gc/array_copy.wast` | 0–34 | 格納型の照合、両方向の重複コピー | 5 | 30 | 35 |
| `gc/array_new_data.wast` | 0–27 | バイト位置からの生成、リトルエンディアン、非整列読み取り | 5 | 23 | 28 |
| `gc/array_init_data.wast` | 0–45 | データからの初期化、要素幅に応じた範囲検査、破棄後の転送 | 4 | 42 | 46 |
| `gc/array_new_elem.wast` | 0–21 | 式形式・関数添字形式の要素セグメントからの生成 | 4 | 18 | 22 |
| `gc/array_init_elem.wast` | 0–22 | 参照の転送、転送先と転送元のtrapの区別、破棄後の転送 | 4 | 19 | 23 |
| `gc/binary-gc.wast` | 0 | 不正な可変性をDecodeで拒否 | 1 | 0 | 1 |
| `gc/type-subtyping.wast` | 0、96、98–99、101–104 | 配列型の継承、要素の型と可変性が合わない宣言の拒否 | 8 | 0 | 8 |
| 合計 | | | 48 | 186 | 234 |

`gc/array.wast`の5・13ではglobalを、35では要素セグメントを配列の定数式で初期化できました。49–50では定数式に使えない`array.new_data`・`array.new_elem`を`constant expression required`で拒否しました。6–7で別々に生成して返した非nullの配列は、順に`arrayref`・`eqref`の期待値に一致し、記録したtokenは0・1でした。

次の267件も新たに成立しましたが、構造体と配列を同じmoduleで使うため、[#21の混在ケース](https://github.com/huurou/WasmSharp2/issues/21)として上の234件とは分けています。6入力では先頭のmoduleとそれに依存する後続commandが成立し、`gc/type-subtyping.wast`では構造体と配列の間の継承を双方向とも拒否しました。

| 混在する公式入力 | command順序 | 着手前の未対応 | 着手前の前提不成立 | 変更後の成立 |
| --- | --- | ---: | ---: | ---: |
| `gc/ref_test.wast` | 0–67 | 1 | 67 | 68 |
| `gc/ref_cast.wast` | 0–41 | 1 | 41 | 42 |
| `gc/br_on_cast.wast` | 0–26 | 1 | 26 | 27 |
| `gc/br_on_cast_fail.wast` | 0–26 | 1 | 26 | 27 |
| `gc/ref_eq.wast` | 0–82 | 1 | 82 | 83 |
| `gc/extern.wast` | 0–17 | 1 | 17 | 18 |
| `gc/type-subtyping.wast` | 93、95 | 2 | 0 | 2 |
| 合計 | | 8 | 259 | 267 |

`gc/ref_test.wast`の46–47では、nullを許す配列型と許さない配列型のどちらにも、構造体は一致せず、配列は一致しました。`gc/ref_cast.wast`の36–37でも、構造体から配列へのキャストは`cast failure`となり、配列からのキャストは成功しました。`gc/br_on_cast.wast`と`gc/br_on_cast_fail.wast`の各20では、前者は分岐し、後者は分岐せず、どちらも配列の長さ3を返しました。`gc/ref_eq.wast`の72–73では、同じ空配列への参照は等しく、別々に生成した空配列への参照は等しくありませんでした。

固定素材にない境界は次の公開APIの直接テストで確認しました。

- [配列型のリンク](../../tests/WasmSharp.Tests/WasmModule_InstantiateArrayTypesTests.cs)と[配列参照の判定](../../tests/WasmSharp.Tests/WasmFunction_InvokeArrayReferenceTests.cs): 型番号が異なるモジュール間で再帰配列型を照合し、生成時の具体型とnull可否に従ってキャストと分岐の成否を確認する
- [固定要素数の配列生成命令の検証](../../tests/WasmSharp.Tests/WasmModule_ValidateArrayOperationsTests.cs): `array.new_fixed`の初期値が足りなくても、到達不能な位置ではスタック上の値が要素型に適合すれば受理する 到達可能な位置での不足や、到達不能な位置に積まれた値の型違いは拒否する
- [配列の定数式](../../tests/WasmSharp.Tests/WasmModule_InstantiateArrayInitializersTests.cs): テーブルの初期値として生成した配列は全要素で共有し、別のインスタンスには新たに割り当てる
- [要素セグメントからの転送](../../tests/WasmSharp.Tests/WasmFunction_InvokeArrayElementSegmentTests.cs): セグメントで別々に生成した空配列を`array.new_elem`と`array.init_elem`で取り込むと、同じ要素を選んだ場合だけ`ref.eq`が成立する
- [データの読み取り](../../tests/WasmSharp.Tests/WasmFunction_InvokeArrayDataTests.cs)では非整列位置のNaNとv128の全ビットを、[公開CLIの参照値照合](../../tests/WasmSharp.TestSuiteRunner.Tests/RunnerCli_RunTests.References.cs)では配列を外部化したときのtokenの共有と、null・i31と非nullの配列との区別を確認する

| 版 | 入力 | 公式ケース | 着手前の成立 | 変更後の成立 | 不一致 | 未対応 | ランナー異常 | 対象外 | 前提不成立 |
| --- | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: | ---: |
| Core 2.0 | 147 | 53,907 | 52,830 | 52,830 | 0 | 0 | 0 | 1,077 | 0 |
| Core 3.0 | 255 | 65,193 | 62,991 | 63,492 | 0 | 100 | 0 | 1,241 | 360 |

Core 3.0で記録が変わったのは上の501件だけです。未対応56件では配列型(`0x5e`)の診断が解消し、それらを起点とした前提不成立445件も成立しました。残った前提不成立は`cause.direct`をたどった起点が全件で`cause.origins`と一致しました。未対応とそれに依存する前提不成立は、[末尾呼び出し(#17)](https://github.com/huurou/WasmSharp2/issues/17)が48件と117件、タグ付きWasm例外([#18](https://github.com/huurou/WasmSharp2/issues/18)・[#19](https://github.com/huurou/WasmSharp2/issues/19))が44件と171件、[Relaxed SIMD(#20)](https://github.com/huurou/WasmSharp2/issues/20)が8件と69件です。残る3件は従来どおりテキスト形式で対象外の`comments.wast`の4に依存する5–7で、このため`run`は終了1でした。配列の未対応・前提不成立や、対象外へ移したケースはありません。

<details>
<summary>残った未対応100件と前提不成立360件のケースID・担当Issue</summary>

未対応は`diagnostics[].feature`、前提不成立はその起点の診断で分類しました。末尾呼び出しは`return_call`・`return_call_indirect`・`return_call_ref`、タグ付き例外は`tag section`・`tag import`・`try_table`・`throw`・`throw_ref`・例外参照型、Relaxed SIMDは`.relaxed_`を含む命令です。`heap type`の診断は該当バイトが`0x69`(ヒープ型`exn`)であることを確認しました。

| 起点の担当 | 公式入力 | 未対応のcommand順序 | 前提不成立のcommand順序 |
| --- | --- | --- | --- |
| #17 | `return_call.wast` | 0、34–46 | 1–33 |
| #17 | `return_call_indirect.wast` | 0、61–77 | 1–49 |
| #17 | `return_call_ref.wast` | 0、33–40、42、44、46–50 | 1–32、41、43、45 |
| #18・#19 | `exceptions/tag.wast` | 0、2–5、7–9 | 1、6 |
| #18・#19 | `exceptions/throw.wast` | 0、10–12 | 1–9 |
| #18・#19 | `exceptions/throw_ref.wast` | 0、13–14 | 1–12 |
| #18・#19 | `exceptions/try_table.wast` | 0、2、42、46–54、60–61 | 1、3–41、43、55–59 |
| #18・#19 | `exports.wast` | 29 | — |
| #18・#19 | `imports.wast` | 0、10、50–54 | 1、11–12、18–25、27–43、46、63–66、68–80、122、130–131、163、185–186 |
| #18・#19 | `instance.wast` | 0、5、10、15、18 | 1–4、6–9、11–14、16–17、19–22 |
| #18・#19 | `ref_null.wast` | 0、6 | 1–5、7–33 |
| #20 | `relaxed-simd/i16x8_relaxed_q15mulr_s.wast` | 0 | 1–2 |
| #20 | `relaxed-simd/i32x4_relaxed_trunc.wast` | 0 | — |
| #20 | `relaxed-simd/i8x16_relaxed_swizzle.wast` | 0 | 1–5 |
| #20 | `relaxed-simd/relaxed_dot_product.wast` | 0 | 1–10 |
| #20 | `relaxed-simd/relaxed_laneselect.wast` | 0 | 1–11 |
| #20 | `relaxed-simd/relaxed_madd_nmadd.wast` | 0、17 | 1–16、18 |
| #20 | `relaxed-simd/relaxed_min_max.wast` | 0 | 1–24 |
| テキスト形式(対象外) | `comments.wast` | — | 5–7 |

</details>

再確認するときは、着手前と実装後の各ランナーで`run --manifest`にCore 2.0用とCore 3.0用のmanifestをそれぞれ指定し、結果を版別に保存します。`compare-run`には同じ版の着手前の結果を`--baseline`、実装後の結果を`--current`として渡します。Core 2.0ではさらに[固定baseline](../../baselines/core2/wasm-tools-1.263.0.zip)内の`run-baseline.json`とも比較します。両版ともmanifestとの照合でキーの重複・欠落はなく、入力異常・未処理は0件でした。3回の比較はすべて終了0で、条件差・出典差・素材差・追加・欠落・未比較・回帰は0件でした。Core 2.0はどちらの比較元とも全件の分類・期待診断・実際の診断が一致し、`run`と`verify`も終了0でした。

## Core 2.0の初回の生成・実行とbaseline保存

次の各行を個別に実行し、終了値と結果を確認します。`$runner`は上記の起動例で設定した実行ファイルです。

```powershell
$wasmTools = './artifacts/wasm-tools-1.263.0-x86_64-windows/wasm-tools.exe'
& $runner generate --spec-root thirdParties/WebAssembly-spec-core2 --wasm-tools $wasmTools --output artifacts/corpus
& $runner run --manifest artifacts/corpus/manifest.json --output artifacts/run-1.json
& $runner baseline-save --input artifacts/corpus/manifest.json --output artifacts/conversion-baseline.json
& $runner baseline-save --input artifacts/run-1.json --output artifacts/run-baseline.json
```

ランナーの初回受入で確認したspectest・register・共有リソースの公式ケースは、[当時の受入条件](https://github.com/huurou/WasmSharp2/blob/2409d0df7453b281996b27e66a8734ca8e471aa1/.kiro/specs/test-suite-runner/design.md#初回の実cliによる公式受入)を参照してください。現在のランタイムがCore 2.0の対象全件に合格するかは、別途`verify`で判定します。

### Core 2.0の比較基準

Core 2.0の各ZIPには、同じ生成・実行から保存した`conversion-baseline.json`と`run-baseline.json`を収録しています。新しい検証にはwasm-tools版を使用します。[wasm-tools 1.263.0版](../../baselines/core2/wasm-tools-1.263.0.zip)

WABT版には、移行直前のCore 2.0の回帰確認で比較元に使った2026-11-18の結果を収録しています。実行IDは`3f6104ab-052d-4035-8c73-60127a2b5a21`、展開後の`run-baseline.json`のSHA-256は`9a900002c73bff54b6e3b9e59602d5b437c1654f8285096c5c26d18aded2f1b2`です。2026-10-26の受入で使った結果の保存先とSHA-256は、ベンチマークの受入記録にあります。[WABT 1.0.42版（DataCount修正を含む）](../../baselines/core2/wabt-1.0.42.zip)・[移行前の回帰確認](https://github.com/huurou/WasmSharp2/pull/37)・[ベンチマークの受入記録](../WasmSharp.Benchmarks/README.md#2026-10-26の公式受入で使用した比較元)

変換器の移行時は、同じCore 2.0の147入力に対する結果を元のWASTの相対パスとコマンド順序で照合しました。生成物5,821件のうち2,970件でSHA-256が変わりましたが、全53,907ケースの判定は一致しました（成立52,830件、対象外1,077件）。Core 3.0では版別サブモジュールから生成した7,394件のSHA-256と、全65,193ケースの判定が移行前と一致しました。

```powershell
Expand-Archive -LiteralPath ./baselines/core2/wasm-tools-1.263.0.zip -DestinationPath ./artifacts/core2-wasm-tools-baseline
& $runner compare-conversion --baseline artifacts/core2-wasm-tools-baseline/conversion-baseline.json --current artifacts/corpus/manifest.json --output artifacts/core2-conversion-diff.json
& $runner compare-run --baseline artifacts/core2-wasm-tools-baseline/run-baseline.json --current artifacts/run-1.json --output artifacts/core2-run-diff.json
& $runner verify --input artifacts/run-1.json
```

## 機能追加後の実行・比較・更新

```powershell
& $runner run --manifest artifacts/corpus/manifest.json --output artifacts/run-2.json
& $runner compare-run --baseline artifacts/run-baseline.json --current artifacts/run-2.json --output artifacts/run-diff.json
```

比較結果で分類・期待値・実際の値・診断・回帰を確認します。
`run`と`compare-run`の終了0だけでは、追加機能の受入完了を判定できません。
機能の完了確認とbaseline更新の前に、同じ全体実行結果について次を確認します。

- 全対象の記録・出力と比較が完了し、`failed`・入力単位とcommand単位の`runner_error`・回帰・欠落・未比較が0件である。
- 必要なランタイム機能が揃った対象ケースがすべて`passed`であり、各受入基準と公式ケースまたは必要な直接テストとの対応がある。
- 残る`runtime_unsupported`をケースIDと診断の未実装機能から担当仕様へ対応付け、今回の機能自身と原因不明の件数が0件である。
- 残る`blocked`の`cause.direct`を起点まで追跡し、`cause.origins`と一致することを確認する。許容するのは後続仕様の未対応に依存するケースだけとし、今回の機能自身の実装不足や原因不明による件数を0件にする。

件数とケースID、残る未対応・前提不成立の原因を、各機能仕様の受入記録に残します。
ファイル名だけで担当機能を決めると、同じ入力に含まれる他機能のケースを誤って分類するため、診断と依存原因を確認します。
判定条件は[Core 2.0の公式検証方針](https://github.com/huurou/WasmSharp2/blob/2409d0df7453b281996b27e66a8734ca8e471aa1/.kiro/steering/roadmap.md#公式検証の方針と完了条件)、記録例は[linear-memoryの受入記録](https://github.com/huurou/WasmSharp2/blob/2409d0df7453b281996b27e66a8734ca8e471aa1/.kiro/specs/linear-memory/acceptance.md#残る未対応の起因)を参照してください。
この機能別の確認は受入記録で行い、CLIの`verify`はCore 2.0全体の最終判定に使います。

条件を満たさない場合は修正し、新しい出力先で実行と比較を繰り返します。
上記の確認を終えた後、保存済みJSONからbaselineを明示的に更新します。

```powershell
& $runner baseline-save --input artifacts/run-2.json --output artifacts/run-baseline.json
```

素材を再生成したときも、比較してから変換baselineを更新します。

```powershell
& $runner generate --spec-root thirdParties/WebAssembly-spec-core2 --wasm-tools $wasmTools --output artifacts/corpus-2
& $runner compare-conversion --baseline artifacts/conversion-baseline.json --current artifacts/corpus-2/manifest.json --output artifacts/conversion-diff.json
& $runner baseline-save --input artifacts/corpus-2/manifest.json --output artifacts/conversion-baseline.json
```

manifestと生成物の相対配置を保てば、素材ディレクトリを移動しても`run`できます。実行結果JSONは素材の識別情報を含むため、baselineの保存・比較・`verify`には元のmanifestや素材を必要としません。

実行結果JSONの`provenance.runner_version`と`provenance.runtime_version`には、ランナーとランタイムのアセンブリの版を文字列で記録します。どちらかが欠落しているか`null`の実行結果は、読み込み時に拒否します。

## 結果と終了値

各commandは`passed`（成立）、`failed`（期待との不一致）、`runtime_unsupported`（ランタイム未対応）、`runner_error`（素材・ランナー・公開契約外例外などの異常）、`out_of_scope`（text形式の実行対象外）、`blocked`（必要な先行commandの不成立）のいずれかになります。入力単位の異常はcommand件数と分けて記録します。詳細JSONには元入力・command順序・行・期待値・実際の値・診断・原因参照を保存し、spectestのprintも対応するcommandに記録します。

| 終了値 | 意味 |
| --- | --- |
| `0` | 操作ごとの成立条件を満たした。baseline保存の成功はスイート合格を意味しない。 |
| `1` | 結果を報告できたが、その用途の条件を満たさない。 |
| `2` | 引数不正、読取・保存失敗、比較未成立・未完了などで操作を完了できない。 |

`run`は記録が完了し、failedと入力・commandのrunner_errorが0件なら終了0です。未対応と対象外、未対応を原因とするblockedだけでは終了1になりません。`compare-run`は回帰0でも現結果にfailed・runner_errorがあれば終了1です。診断不一致は例外の型や段階が合っていてもfailedとして残します。

全仕様を統合した最終確認では、同じrevisionで固定スイート全体を1回実行した結果を使います。

```powershell
& $runner verify --input artifacts/run-2.json
```

`verify`は全対象の記録・出力が完了し、入力異常がなく、out_of_scope以外の全commandがpassedの場合だけ終了0になります。複数回の部分的な成功を合算する操作はありません。

## 通常CIの検証範囲

[Unit tests](../../.github/workflows/unit-tests.yml)はReleaseビルドと、ランタイム・生成器・ランナー・性能測定ツールのTUnitテストを実行します。
通常CIでは公式スイート全体の`run`・baseline比較・`verify`を実行しないため、CIの成功は機能別の公式受入やCore 2.0全件合格を意味しません。
機能の完了確認には、上記の全体実行・比較と、対象機能に残る未対応・前提不成立の確認が必要です。
