# 第7-D-1・7-D-2　通常交流の基準と基本行動の試算

[第7-Dの計画](STAGE_7D_RULES.md)のうち、現行判定の確認と基本効果の試算までを実施した。ゲーム本体のルール、パッケージ、営業セーブは変更していない。

反応を加える場合は[7-D-3の試算手順](STAGE_7D_REACTIONS.md)を参照。以下は基本効果のみの比較。

## 試算を動かす

PowerShell 7でリポジトリ直下から[試算スクリプト](../Tests/SimulateNormalPlayV2.ps1)を実行する。Unity、WPF、画像、LLMは不要。引数なしで下表の5手を実行する。

```powershell
pwsh -NoProfile -File Tests/SimulateNormalPlayV2.ps1
```

| 手 | 行動 | 体力 | 親密度 | 高揚度 | 負担度 |
|---:|---|---:|---:|---:|---:|
| 0 | 開始 | 8 | 0 | 0 | 0 |
| 1 | 素直に動かす | 7 | 10 | 15 | 5 |
| 2 | 相手に合わせる | 6 | 30 | 20 | 0 |
| 3 | 激しく動かす | 4 | 35 | 50 | 20 |
| 4 | 激しく動かす | 2 | 40 | 80 | 40 |
| 5 | フェイント・急にやめる | 1 | 45 | 95 | 45 |

2手目は負担度が5から0まで下がる。設定値−15に対する実際の差分は−5。第7-Dの説明例にあった好意的・熱心の加算は含めない。

### 順番や初期値を変える

```powershell
$trial = './Tests/SimulateNormalPlayV2.ps1'
& $trial -Actions 'move_directly,move_intensely,match_partner' -Stamina 5 -TurnLimit 3
& $trial -Actions 'move_intensely,match_partner' -Intimacy 20 -Excitement 85 -Burden 95
& $trial -Actions 'move_intensely' -Stamina 1
& $trial -Actions 'move_intensely' -Stamina 1 -AllowOverspend
$run = & $trial -Actions 'match_partner,feint_stop' -OutputFormat Object
$run.Turns[0].Delta
$run.Final
```

- `-Actions` は小文字の制作IDをカンマでつなぐ。空の項目や未対応IDは実行前にエラーとする。
- `-Stamina` と `-TurnLimit` は正の整数。標準は8・5手。5・3手や12・8手も指定できる。5・3手を指定しても効果は版2候補のまま。
- `-Intimacy`、`-Excitement`、`-Burden` は各0～100。行動後に範囲内へ収める。負担度100による中断は7-D-5で検討する。
- `-OutputFormat` は Table、Json、Object。後二者は初期値、各手の設定消費量・前後値・実差分、最終値、停止理由、未実行の行動列を返す。ファイルには自動保存しない。

### 試算を止める条件

| Stop | 判定 |
|---|---|
| InsufficientStamina | 指定した行動に体力が足りない。手を消費せず、当該行動以降を未実行にする。ほかの行動まで選べなくなる意味ではない |
| Stamina | 実行後の体力が0。手数上限との同時到達時はこちらを優先 |
| TurnLimit | 体力を残して手数上限に到達 |
| SequenceComplete | 体力と手数に余裕を残して入力列を消化 |

体力不足時は比較のために2方式を用意した。標準では行動を保留する。`-AllowOverspend` では現行版1と同様に残り体力1でも消費2を実行でき、体力は0で止まる。正式な版2の扱いは未決定。

## 制作素材とルールの対応

[行動定義](../PromptMatrixStudio/Models/InteractionType.cs)と[反応定義](../PromptMatrixStudio/Models/InteractionReaction.cs)では1交流につき8×6の48通りを定義できる。ここでの確認範囲は定義とリポジトリ収録の参照例。ユーザーの制作データの収録状況は調査していない。

| 制作ID | 表示名 | 版1の通常交流 | 7-D-2の効果（体力、親密度、高揚度、負担度） |
|---|---|---|---|
| `start` | 行動開始（切り替え） | 対象外 | 開始表示候補 |
| `move_directly` | 素直に動かす | 対象外 | −1、+10、+15、+5 |
| `match_partner` | 相手に合わせる | 消費1、通常60・戸惑い40 | −1、+20、+5、−15 |
| `move_intensely` | 激しく動かす | 消費2、通常40・戸惑い60 | −2、+5、+30、+20 |
| `feint_stop` | フェイント・急にやめる | 対象外 | −1、+5、+15、+5 |
| `capture_heart` | 心をつかむ | 対象外 | 特殊操作候補 |
| `open_heart` | 心を開く | 対象外 | 特殊反応候補 |
| `capture_and_open` | 同時発動 | 対象外 | 特殊結果候補 |

現行の[共通判定](../UnityGame/Assets/PromptMatrixGame/Runtime/NormalPlaySession.cs)は、宣言済みで通常（`normal`）と戸惑い（`confused`）の両セルが揃う行動を使う。好意的（`favorable`）、熱心（`eager`）、拒否（`refuse`）、ダウン（`down`）は現行の通常抽選に入らない。例えば[制作サンプルA](MaterialComparison/MossThreeReactions/A.png)は拒否の素材だが、版1では抽選されない。

| 現行の4セル | 通常 | 戸惑い | 文章の確認元 |
|---|---|---|---|
| 相手に合わせる | [B](MaterialComparison/MossThreeReactions/B.png) | [C](MaterialComparison/MossThreeReactions/C.png) | [manifest.json](MaterialComparison/MossThreeReactions/manifest.json) |
| 激しく動かす | [通常画像](MaterialComparison/NormalPlay/move-intensely-normal.png) | [戸惑い画像](MaterialComparison/NormalPlay/move-intensely-confused.png) | [scenes.json](MaterialComparison/NormalPlay/scenes.json) |

## 検証と結果

```powershell
pwsh -NoProfile -File Tests/VerifyNormalPlaySimulation.ps1
```

[検証スクリプト](../Tests/VerifyNormalPlaySimulation.ps1)は制作ID、参照画像の存在・非空、台詞と描写を確認する。版1は共通C#ソースをDebug設定でメモリに読み込み、模擬素材で[期待値](../Tests/NormalPlayCases.json)と照合する。画像の復号や画面描画は対象外。

初期seed 1077で5事例・12手の通常重み、抽選値、反応、体力、乱数状態、終了理由が一致した。抽選境界7件も成功。表の「合」は相手に合わせる、「激」は激しく動かす。

| 事例 | 相性 | 初期体力 | 行動 | 反応 | 残体力・終了 |
|---|---|---:|---|---|---|
| turn-limit | 不一致 | 5 | 合合合 | 戸惑い、戸惑い、通常 | 2・手数上限 |
| affinity-manual | 一致 | 5 | 合 | 通常 | 4・手動 |
| simultaneous | 不一致 | 5 | 激激合 | 戸惑い、戸惑い、通常 | 0・体力切れと手数上限が同時 |
| stamina-only | 不一致 | 4 | 激激 | 戸惑い、戸惑い | 0・体力切れ |
| overspend | 不一致 | 5 | 激激激 | 戸惑い、戸惑い、戸惑い | 0・最終手の消費設定2に対し残り1 |

版2候補は標準設定で4行動×5手の全入力列（4の5乗）を検査した。全1,024通りで各手の前後値・実差分・消費設定・停止理由・未実行数が期待値に一致した。

| 停止理由 | 入力列数 |
|---|---:|
| 手数上限 | 918 |
| 体力切れ | 94 |
| 体力不足で保留 | 12 |

早期終了後の未実行部分だけが違う入力列も別々に数えた。実際のプレイヤーの選択確率や反応抽選の発生率には換算しない。別途、上下限、消費超過許可、3手・8手、JSON出力、未対応IDも検証した。

**次の判断事項。** 基本効果だけではフェイントの親密度が「素直に動かす」より5低く、ほかの変化は同じ。7-D-3では直前の行動や反応に応じてフェイントを選ぶ利点が生じるかを検討する。特殊成立は7-D-4、負担による中断と満足度は7-D-5以降に扱う。
