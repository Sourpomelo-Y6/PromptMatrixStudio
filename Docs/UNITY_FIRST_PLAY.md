# Unity外部ゲームの単独交流

Unityで[データ出力](DATA_EXPORT.md)のパッケージを開き、WPFと同じ画像・日本語文章を表示できる。版1は固定反応を1回、版2・版3は[通常交流](NORMAL_PLAY.md)を最大3ターン遊べる。版3では収録素材も確認できる。

## 配置と環境

- Unityプロジェクト：リポジトリ内の `UnityGame`。
- エディター：**Unity 2021.3.45f2**。今回の端末では `C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe`。Unity Hubのインストール情報からも解決する。
- 対象：Windows x64。ビルドはDevelopmentオプション付きのDebugだけを使用する。
- シーン：`Assets/PromptMatrixGame/Scenes/SingleCell.unity`。
- 画面：Unity標準Canvas/uGUI。日本語フォントはOSのYu Gothic、Meiryo、Noto Sans CJK JPから取得する。Windows以外への移植とフォント同梱は今後の範囲。

CatCafeSimの単独版を調査し、2021.3.45f2、日本語フォントの選び方、参加者の役割を分ける構成、検証ビルドを増やさない方式を参考にした。CatCafeSim本体や既存のUnity作業プロジェクトには変更を加えていない。本ゲームは別作品としてPromptMatrixStudio内に置く。検証ごとにプロジェクトやLibraryを複製しない。

## 起動と操作

Unity Hubで `UnityGame` を追加し、2021.3.45f2で開く。`SingleCell.unity` を開いてPlayする。シーンがまだない新規作業コピーではメニュー `PromptMatrixGame > Create or update demo scene` で作成できる。

1. 制作側で従業員と客／プレイヤーを登録し、必要な画像・セリフ・描写文を採用する。通常交流には「通常交流を出力」で作った版2、または「この交流をすべて出力」「全件出力」で作った版3を使う。
2. Unity画面の上部に出力先の `manifest.json` のフルパスを貼り付け、「パッケージ読込」を押す。現時点ではパス入力方式で、ファイル選択ダイアログは付けていない。
3. 左側で従業員・客／プレイヤー・交流を選ぶ。素材が収録された従業員を初期選択する。一致する特徴名を表示する。
4. 「開始」後、素材の揃った行動を選ぶ。右側に行動・反応・採用画像・話者名・セリフ・描写文を表示する。版2では各行動ボタンに消費体力、結果側に手数と残り体力を表示し、「読み終えた」で次の手または終了画面へ進む。
5. 版1は結果表示中、版2は行動選択中に「交流を終える」を押せる。版2は体力切れまたは手数上限でも終了し、終了理由と履歴を表示する。
6. 「同じ組でもう一度」で初期状態から再開する。「参加者を選び直す」で選択へ戻り、版2は組の特徴と好みから相性を再判定する。左右のパネルはマウスホイールでスクロールできる。

### 版3の収録素材を確認する

1. 交流全セル出力または全件出力の `manifest.json` を指定して「パッケージ読込」を押す。「収録素材の確認」画面が開く。
2. 左側で従業員・交流・行動・反応を選ぶ。選択したセルの採用画像と1案目の文章が右側に表示される。
3. 右側で文章案と相手役を切り替える。相手役のセリフ、地の文、従業員のセリフ、描写文の順に表示し、空欄は飛ばす。読込後に画像が消えた場合は該当セルと理由を表示する。画像を復旧してセルを選び直すか、パッケージを再読込する。

### 版3の通常交流を始める

1. 素材確認画面の「通常交流へ」を押す。素材確認で選んだ従業員と交流が参加者選択に引き継がれる。
2. 相手と「相手役」を選んで「開始」を押す。既存のルール版1を使い、「通常」と「戸惑い」の採用素材が揃った行動から選べる。
3. 結果には相手役のセリフから描写文までを、空欄を飛ばして表示する。同じセルが出るたびに次の採用案を使う。「読み終えた」で次の手または終了へ進む。再プレイでは相手役を引き継ぎ、1案目から表示する。
4. 「参加者を選び直す」で選択に戻る。「収録素材の確認に戻る」で、元の素材選択を続けられる。1席営業は版2パッケージで開く。[版3の通常交流仕様](NORMAL_PLAY_V3.md)

## Debug実行ファイル

Unityメニューの `PromptMatrixGame > Build Windows Debug` で作成する。保存先は常に次の1組。

```text
TestResults/UnityBuild/Latest/PromptMatrixGame.exe
```

開発用ビルドの関連ファイルを含むフォルダー全体を保持する。新しいビルドは固定のPendingへ作成し、成功後にLatestへ置換する。失敗したPendingは除去し、直前の成功ビルドを保持する。実行中は再ビルドせずゲームを終了してから行う。

manifestを指定して起動することもできる。リポジトリのルートからの例：

```powershell
& './TestResults/UnityBuild/Latest/PromptMatrixGame.exe' --manifest 'C:/作品/cell-出力したフォルダー/manifest.json'
```

制作ツール、ComfyUI、元の生成画像フォルダーの起動・存在は不要。出力パッケージを移動した場合は移動先のmanifestを指定する。

## 読込契約と不足時の動作

[データ出力契約](DATA_EXPORT.md)の版1・版2・版3に対応する。Unityでは `JsonUtility` 用のDTOと `PackageReader` を使い、画像を `Texture2D` としてデコードする。制作側のWPFアセンブリは参照しない。

版・収録範囲・ID重複・参照・役割・日本語文章・画像パス・画像実体を検査する。絶対画像パス、親フォルダーへの遡及、画像経路のリンクは拒否する。読込失敗時は以前の参加者・結果をクリアし、ファイルと原因を画面に表示する。役割が足りない場合は開始できない。版2で必要な反応セルが未収録なら対象セルを案内し、揃った行動だけを選べる。全行動が不足する場合は開始できない。

再生時にも画像を読み直す。読込後に画像が消えたり壊れたりした場合は対象セルと原因を表示し、行動回数・体力・乱数状態を維持して再試行できる。画像を表示できてから1回を確定し、結果・終了状態で同じ行動を再適用しない。

Editor/Development版のパス検査はPromptMatrixStudioのRelease保存領域を拒否する。制作データとパッケージは読取専用として扱い、採用設定や実ユーザーデータを更新しない。1席営業では精算・取消後の状態を保存する。接客途中からの再開は後続段階で扱う。[営業セーブの手順](SINGLE_SEAT_SAVE.md)

## 再現可能な通し検証

最初にWPFのDebugビルドを用意する。UnityGameのEditorとゲームを閉じ、リポジトリのルートから実行する。

```powershell
dotnet build PromptMatrixStudio.sln -c Debug --no-restore
pwsh -NoProfile -File Tests/VerifyUnityGame.ps1
```

任意のインストール先は `-UnityPath 'C:/.../Editor/Unity.exe'` で指定できる。ソース変更のない既存Debug実行ファイルを再確認する場合のみ `-SkipBuild` を使える。Unityのライセンス接続が使える通常のユーザー環境で実行する。

1. 制作ツールから版1と版2を一時出力し、元素材から切り離して移動する。WPFのデモで再生し、版1は `wpf-oracle.json`、版2は `normal/normal-wpf-oracle.json` に比較基準を記録する。
2. Unity EditorとWindows Debug Playerの両方で同じパッケージと参加者・行動列を使う。版2は3ターン分のセルID、客ID、採用候補ID、セリフ、描写文、画像SHA-256、残り体力、手数、終了理由をWPFと比較する。
3. Debug PlayerのCanvasで開始・行動・読み進め・終了・再プレイ・参加者変更を確認する。一時画像を破損させて行動選択へ戻ることと、画像を復旧して同じ結果を取得できることも試す。
4. 版3の交流全セル出力と全件出力を移動し、素材確認と通常交流をWPF・Unity Editor・Debug Playerで比較する。通常交流では画像、話者と文章の順、採用案、反応、体力、乱数状態、終了理由を照合する。Debug Playerでは「通常交流へ」から実際のCanvasボタンを操作し、素材が消えた手の復旧も確認する。
5. カメラとCanvasをRenderTextureに描画し、版2の結果画面のPNGを作る。色の分布を確認して空の画像を検出する。

結果は `TestResults/UnityVerification-ID` の `summary.json`、各環境のJSON、`unity-player.png` とログに保存する。版2の照合記録は `unity-normal-*-report.json`、版3は素材確認が `unity-preview-*-report.json`、通常交流が `unity-normal-v3-*-report.json`。Playerは非表示起動でボタンにクリックイベントを送り、Canvasの結果を各 `ui-report.json` に保存する。

`TestResults`、UnityのLibrary/Temp/Logs/UserSettings、ビルド生成物はGit対象外。シーン・スクリプト・meta・Packages・ProjectSettingsは管理対象。

## 検証結果

Unity 2021.3.45f2で、版2の3ターンがWPF・Editor・Debug Playerで一致した。版2のWPF画面17項目とUnity Canvas 15項目、版1のEditor・Player各39項目とCanvas 6項目が成功した。最初の版1の[検証記録](Verification/UnityFirstPlay-20261211.json)も参照できる。

版3では交流全セル出力12セルと全件出力36セルを検証した。全文章案と両方の相手役を含む104通りがWPF・Editor・Debug Playerで一致し、Debug Playerの素材確認画面9項目が通った。同じ通し検証で版1・版2、精算、営業セーブの回帰検証も通った。

版3の通常交流は、交流全セル出力と全件出力を含む5ケース・15手がWPF・Editor・Debug Playerで一致した。Debug PlayerのCanvas操作19項目が通り、素材確認からの移動、相手役の固定、欠けた画像を復旧しての再試行、元の素材選択への復帰を確認した。
