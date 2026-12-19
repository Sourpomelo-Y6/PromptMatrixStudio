# 第7-I-1　比較用データと5手の基準

[第7-Iの計画](STAGE_7I_PLAN.md)の最初の工程。対象は c8bf738 の既存ルール版2。交流を開始前に選び分けた結果を固定する。途中切り替えは第7-I-2以降で扱う。

## 再現方法

WPF DebugとUnity Development Player（TestResults/UnityBuild/Latest）を用意し、リポジトリ直下で実行する。

~~~powershell
pwsh -NoProfile -Sta -File Tests/VerifyStage7I1.ps1
~~~

[検証スクリプト](../Tests/VerifyStage7I1.ps1)は毎回 TestResults/I1-<実行ID> に版4・ルール版2・収録範囲 all の模擬パッケージを作る。第7-Hの素材、ユーザー保存、外部LLMは使わない。画像は Docs/MaterialComparison の既存サンプルを交流別に割り当てた試験用代替素材。文章は交流・行動・反応・候補番号を判別するための固定文字列で、作品の品質評価には使わない。

| ID | 交流 | 宣言する行動 | セル数 |
| --- | --- | --- | ---: |
| A | 手の動きをまねる | 開始、基本4種、特殊3種 | 48 |
| B | リズムを合わせる | 開始、基本4種、特殊3種 | 48 |
| C | ゆっくり動かす | 開始、素直に動かす、相手に合わせる | 18 |
| D | 開始素材のみ | 開始のみ。通常交流を開始できない | 6 |

全120セル、各6反応の組ごとに従業員の候補3件、相手ごとの台詞と事前描写を収録する。担当は花音（お茶好き）、佐藤はお茶好きで一致、田中は音楽好きで不一致。Dは有効なパッケージ内で基本行動がない例。宣言した行動の反応を欠落させるとパッケージ全体が読込エラーになる。

A/package/manifest.json を今後の比較元にする。WPFでは同一パッケージ内で交流と客を選ぶ。Unityの既存 g6-h2-A は先頭の交流で単独と営業を始めるので、B/package では交流の並びだけを変える。保存の照合には各manifest固有のハッシュを使う。

## 固定入力と結果

[5手の期待値](../Tests/Stage7IFiveTurns.csv)は第7-Hの固定課題 H1-7364d3d059f6 の先頭明細を基準に、行動、反応、表示素材の行動、訪問番号、反応抽選、追加抽選、確定乱数、4状態値、終了理由を固定した。実行結果から期待値を作り直さない。追加抽選なしは保存の -1 とWPFの null を同値とする。

| 手 | 佐藤・初期乱数387276917 | 反応 | 体力 | 親密度 | 高揚度 | 負担度 |
| ---: | --- | --- | ---: | ---: | ---: | ---: |
| 1 | 激しく動かす | 好意的 | 6 | 15 | 30 | 10 |
| 2 | 相手に合わせる | 好意的 | 5 | 45 | 35 | 0 |
| 3 | 激しく動かす | 熱心 | 3 | 50 | 80 | 15 |
| 4 | 相手に合わせる | 好意的 | 2 | 80 | 85 | 0 |
| 5 | 心をつかむ | 通常・同時発動 | 0 | 80 | 85 | 0 |

- A・Bとも2手目の訪問番号0、4手目は1。最終手は capture_heart を入力し、capture_and_open の素材を表示する。体力切れで96点・700円。Unity営業は保存形式3、世代12、空席、明細1件。WPFは表示画像の画素、台詞、候補IDを、Unityは保存明細の候補IDを照合する。
- 体力を残す経路もWPFで確認する。田中・初期乱数1077で「合わせる→合わせる→フェイント→激しく→合わせる」。[既存のMMFIM](../Tests/NormalPlayV2Cases.json)と反応抽選直後の乱数・状態値を比較する。5手目は反応抽選直後722572356、版4の追加抽選後3893007059。残り体力2で手数上限、63点・600円。
- 実行結果は TestResults/I1-2e4e65eb3129。WPFの4交流×2客の選択条件、両環境のA・B固定5手、WPFの上限終了が合格。results.csv に各manifestのハッシュと精算結果、A・B各フォルダーに wpf.csv、h2-A.json、営業保存、実Player画像、直下の turn-limit.txt に上限終了結果を記録した。

## 現行仕様と次工程で分離する箇所

| 対象 | 現在の前提 |
| --- | --- |
| WPF出力・読込 | DataExportModel.cs と GamePackageStorage.cs は単一交流と全交流を区別する。Unityの PackageReader.cs では複数交流は all のみ。担当×各交流の宣言行動×6反応をすべて必要とする。start は素材IDであり、途中変更コマンドではない。 |
| 開始と選択 | WPFの NormalPlayPackage.cs、Unityの DemoSession.cs は開始時の交流IDで素材を絞る。SingleSeatServiceV2.Seat で担当と交流を確定。進行中の交流変更はない。 |
| 共通判定 | NormalPlaySessionV2.cs の DefaultStamina=8、TurnLimit=5。自動終了はダウン、負担100、回復不可の拒否、体力0、手数上限の順。版1の上限は3手。 |
| 素材と履歴 | 1手につき行動と反応が1組。AssetVisit は履歴中の表示行動IDと反応IDの一致件数。現状は交流IDを比較しないため、複数交流化では別交流の同じセルを数えない。切り替えに架空の反応を作らない。 |
| 採点・料金 | NormalPlayScoreV2 は最終手かどうかで体力切れの補正を変える。手動終了だけ基本料金×手数÷5。0手取消は採点外。見込額・確定額・読了件数の検査も対象。 |
| WPF・Unity表示 | DemoPlayModel.Rule2.cs の開始説明、手数表示と按分、GameScreen.cs の最大5手、GameScreen.Rule2.cs の終了確認と見込額、GameScreen.Exchange.cs と GameScreen.ServiceVisit.cs の手数表示に固定値または版2定数がある。 |
| 保存・再生 | ServiceSaveStoreV2.cs の形式3は接客単位の interaction_id が1つ。履歴は最大5手。配席、行動確定、読了、終了と精算の保存世代を照合する。変更後のルールで旧履歴を再評価しない。 |
| 回帰 | NormalPlayV2Cases.json、CompareRule2Visits.ps1、GameScreen.Rule2Verification.cs、GameScreen.Rule2SaveVerification.cs と第7-Hの期待値を維持する。新しい上限・切り替え履歴の検査は別に追加する。 |
