# 第7-C-7　単独交流と1席営業の操作・総合検証

2026-12-18、ゲーム本体 `052efda` を Windows x64、Unity 2021.3.45f2 の Debug / Development Player で検証した。以下の画像はテスト用の版4パッケージで撮影した実画面。[設計時の完成イメージ](STAGE_7C_EXCHANGE.md)と区別して掲載する。

## 同じ組で2つのモードを試す

[起動方法](UNITY_FIRST_PLAY.md)に従い、版4の `manifest.json` を「パッケージ読込」で開き、「通常交流へ」を押す。下記の撮影例では佐藤、花音、「手の動きをまねる」を使う。

| 操作 | 単独交流 | 1席営業 |
|---|---|---|
| 開始 | 参加者を選んで「開始」 | 「1席営業へ」→「次の客を迎える」→担当・相性と交流を確認→「配席して開始」 |
| 途中で戻る | 「参加者を選び直す」で現在の交流を破棄 | 「店内へ戻る」で接客を保持。01番席から復帰 |
| 終了 | 「同じ組でもう一度」で体力・手数・文章案と履歴をリセット | 「精算へ進む」から店内で「精算する」。0手終了は取消確認 |
| 保存 | 営業セーブを使用しない | 版4は配席後の確定操作ごと、版2は精算・取消確定時に保存 |

### 行動を選ぶ

![単独交流の1手目を読み終えた状態](Stage7CImages/Unity/solo-art.selection.png)

体力5から「相手に合わせる」で4に減り、手数は1/3。右のカードで次の消費量を確認する。[カーソルを重ねた状態](Stage7CImages/Unity/v4-art.hover2.png)では体力は減らない。ゲージは残り4～5が緑、2～3が橙、1が赤、0が空。通常交流は体力切れか3手で終了し、行動選択中は手動終了もできる。

### 結果を読む

![営業で2手目に激しく動かすを選んだ結果](Stage7CImages/Unity/v4-art.result.png)

「激しく動かす」で体力4→2、手数1→2。右欄に確定した反応と変化を表示する。結果を読み終えるまで次の行動は選べない。

- [相手のセリフと発言前の描写](Stage7CImages/Unity/solo-art.page1.png)から本文または「次へ」を押すと、[担当のセリフと発言後の描写](Stage7CImages/Unity/solo-art.page2.png)へ進む。空欄は飛ばす。長文は本文をスクロールする。
- 画像または「＋ 拡大」で[拡大表示](Stage7CImages/Unity/solo-art.zoom.png)。再クリックかEscで元のページへ戻る。
- 右下の「交流履歴」で今回の交流の各手を確認する。「この場面を見る」で当時の画像と採用された文章を表示する。「交流に戻る」またはEscで閉じる。精算済みの来客は対象外。

![1024×768で2手目を振り返る](Stage7CImages/Unity/solo-art.history.png)

### 読了と終了

単独交流は最終ページで「読み終えた」を押す。[終了後の再プレイ画面](Stage7CImages/Unity/solo-art.finished.png)からも履歴を開ける。版1は固定反応を1手だけ表示し、「交流を終える」で終了する。版3の通常交流は単独専用。版4のプレイヤーは営業の来客にならない。

営業は[未読のまま店内へ戻る](Stage7CImages/Unity/v4-art.page2-store-1.png)と、01番席に最新画像と残り体力・手数が出る。同じ起動中は表示ページを維持する。版4で再起動した場合は同じパッケージを開いて「1席営業へ」を選び、未読結果の先頭ページから確認する。[保存と復元の仕様](SINGLE_SEAT_IN_PROGRESS_SAVE.md)

[最終手の読了](Stage7CImages/Unity/v4-art.page2-3.png)で精算待ちになる。売上は「精算する」で確定する。別の店舗検証では「相手に合わせる」を3回選択し、[精算待ちの600円](Stage7CImages/Unity/v4-counter.pending.png)が一度だけ加算され、[次の客の案内](Stage7CImages/Unity/v4-counter.next.png)に進んだ。

## 検証結果

| 対象 | 成功した確認 |
|---|---|
| 版1 | Editor・Player各39項目、Canvas 7項目。固定反応、履歴、再プレイ |
| 版2 | WPF 18項目、Editor・Player各3手、通常交流Canvas 16項目、営業Canvas 15項目 |
| 版3 | 素材確認はEditor・Player各104比較とCanvas 9項目。通常交流は各15比較とCanvas 19項目 |
| 版4 | EditorでWPFの出力と素材80件・通常交流3手を照合。EditorとPlayerの成功マーカーを確認。相手役、文章順、再開後の同じセルの別案を確認 |
| 営業保存 | 48項目。途中再開、未読結果、書込失敗からの再試行、破損や不一致の扱い |
| 店舗 | 43項目 × 5解像度。受付、配席、店内往復、精算再開、二重計上防止、取消と次客 |
| 個別交流 | 単独7項目、営業54項目を各5解像度。拡大、ページ送り、履歴、終了、再プレイを含む |

1600×900、1024×768、1400×900、1280×720、1920×1080で各46枚、合計230枚のPNGの寸法と色数を検査した。代表画面を目視確認し、12枚を掲載した。操作検証はUnityのボタンイベントを使用。全座標での物理マウス操作や任意の長さの文章・人物名の表示は保証しない。

## 再現手順

リポジトリ直下で PowerShell 7 を使用する。Unity Editorと既存のPlayerを閉じ、最初のコマンドの出力にある `runDirectory` の末尾から32桁のIDを取る。

```powershell
pwsh -NoProfile -File Tests/VerifyUnityGame.ps1 -UnityPath 'C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe' -PlaytestMaterials
$id = Read-Host 'UnityVerification- に続く32桁のID'
pwsh -NoProfile -File Tests/VerifyServiceFloor.ps1 -RunId $id
pwsh -NoProfile -File Tests/VerifyServiceFloor.ps1 -RunId $id -Exchange
```

[通し検証](../Tests/VerifyUnityGame.ps1)が作った同一のDebugビルドを使う。[店舗検証](../Tests/VerifyServiceFloor.ps1)は呼び出しごとに別の `TestResults/Floor-*` を作り、`summary.json` と解像度別のPNG・判定結果・ログを出力する。通常実行では店舗15枚、`-Exchange` では単独8枚と営業23枚を各解像度で撮影する。後者の `demo/manifest.json` は手動確認にも使える。素材と文章を調整するのは検証用の複製だけで、実データや外部LLMは使用しない。
