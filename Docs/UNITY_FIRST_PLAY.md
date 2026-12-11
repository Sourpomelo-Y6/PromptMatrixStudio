# Unity外部ゲーム：1セルの読込・単独交流

2026-12-11実装。制作側の[データ出力](DATA_EXPORT.md)で作った1セル部分パッケージをUnity単独で読み、[WPFデモ](DEMO_PLAY.md)と同じ画像・日本語文章を再生する最小構成。

## 配置と環境

- Unityプロジェクト：リポジトリ内の `UnityGame`。
- エディター：**Unity 2021.3.45f2**。今回の端末では `C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe`。Unity Hubのインストール情報からも解決する。
- 対象：Windows x64。ビルドはDevelopmentオプション付きのDebugだけを使用する。
- シーン：`Assets/PromptMatrixGame/Scenes/SingleCell.unity`。
- 画面：Unity標準Canvas/uGUI。日本語フォントはOSのYu Gothic、Meiryo、Noto Sans CJK JPから取得する。Windows以外への移植とフォント同梱は今後の範囲。

CatCafeSimの単独版を調査し、2021.3.45f2、日本語フォントの選び方、参加者の役割を分ける構成、検証ビルドを増やさない方式を参考にした。CatCafeSim本体や既存のUnity作業プロジェクトには変更を加えていない。本ゲームは別作品としてPromptMatrixStudio内に置く。検証ごとにプロジェクトやLibraryを複製しない。

## 起動と操作

Unity Hubで `UnityGame` を追加し、2021.3.45f2で開く。`SingleCell.unity` を開いてPlayする。シーンがまだない新規作業コピーではメニュー `PromptMatrixGame > Create or update demo scene` で作成できる。

1. 制作側で従業員と客／プレイヤーを登録し、従業員の1セルに画像・セリフ・描写文を採用して出力する。
2. Unity画面の上部に出力先の `manifest.json` のフルパスを貼り付け、「パッケージ読込」を押す。現時点ではパス入力方式で、ファイル選択ダイアログは付けていない。
3. 左側で従業員・客／プレイヤー・交流を選ぶ。素材が収録された従業員を初期選択する。一致する特徴名を表示する。
4. 「開始」後、収録済みの行動を選ぶ。右側に固定反応、採用画像、話者名、セリフ、描写文を表示する。
5. 「交流を終える」で1回の交流を終了。「同じ組でもう一度」で結果と回数をリセットして再開。「参加者を選び直す」で選択へ戻る。左右のパネルはマウスホイールでスクロールできる。

固定反応・1回終了の検証用であることを画面上に明記する。客の好みと従業員の特徴の一致は確認表示のみで、まだ反応判定に使わない。素材検索は従業員・交流・行動・反応の4つのIDを使い、客を変えても同じ従業員セルを参照する。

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

[現行の版1契約](DATA_EXPORT.md)の、日本語・部分出力1セル・採用1組に対応する。Unityでは `JsonUtility` 用のDTOと `PackageReader` を使い、画像を `Texture2D` としてデコードする。制作側のWPFアセンブリは参照しない。

版・収録範囲・ID重複・参照・役割・日本語文章・画像パス・画像実体を検査する。絶対画像パス、親フォルダーへの遡及、画像経路のリンクは拒否する。読込失敗時は以前の参加者・結果をクリアし、ファイルと原因を画面に表示する。役割が足りない場合や選択した従業員のセルが未収録の場合は理由を示して開始しない。

再生時にも画像を読み直す。読込後に画像が消えたり壊れたりした場合は対象セルと原因を表示し、行動回数を進めず再試行できる。画像を表示できてから1回を確定し、結果・終了状態で同じ行動を再適用しない。

Editor/Development版のパス検査はPromptMatrixStudioのRelease保存領域を拒否する。制作データとパッケージは読取専用として扱い、採用設定や実ユーザーデータを更新しない。プレイ状態は起動中のみで、セーブは未実装。

## 再現可能な通し検証

最初にWPFのDebugビルドを用意する。UnityGameのEditorとゲームを閉じ、リポジトリのルートから実行する。

```powershell
dotnet build PromptMatrixStudio.sln -c Debug --no-restore
pwsh -NoProfile -File Tests/VerifyUnityGame.ps1
```

任意のインストール先は `-UnityPath 'C:/.../Editor/Unity.exe'` で指定できる。ソース変更のない既存Debug実行ファイルを再確認する場合のみ `-SkipBuild` を使える。Unityのライセンス接続が使える通常のユーザー環境で実行する。

1. `PrepareUnityFixture.ps1` が一時データでWPFデモ検証を実行し、制作側で採用・出力したパッケージを移動する。元の候補フォルダーも別名にして、元パスに依存しないことを確認する。
2. 移動後のパッケージをWPFデモで再生して、4つのセルID・客ID・候補ID・セリフ・描写文・出力画像のSHA-256を比較基準 `wpf-oracle.json` に記録する。
3. Unity EditorとWindows Debug実行ファイルの両方で同じパッケージを読み、一致と不足時の動作を検証する。不正なmanifestや画像消失の試験は専用コピーで行い、入力パッケージを変更しない。
4. Canvas上の開始・行動・終了・再プレイ・参加者変更ボタンのイベントを実行し、状態遷移を確認する。実際のカメラとCanvasをRenderTextureに描画してPNGを作成し、黒い画面を誤って合格にしないように色の分布も確認する。

結果は `TestResults/UnityVerification-ID` の `summary.json`、`unity-editor-report.json`、`unity-player-report.json`、`unity-ui-report.json`、`unity-player.png` と各ログへ出力する。ネイティブウィンドウを非表示にして実行し、手動のマウス・キーボード操作は自動検証に含まない。IMGUIは非表示起動時に描画されなかったため、Canvas UIと同じカメラのオフスクリーン描画を使用する。

`TestResults`、UnityのLibrary/Temp/Logs/UserSettings、ビルド生成物はGit対象外。シーン・スクリプト・meta・Packages・ProjectSettingsは管理対象。

## 次の範囲

制作→採用→出力→WPFデモ→Unityで、同じ1セルを受け渡す最小経路が揃った。通常の反応判定・複数ターン・終了条件は、デモとUnityで共通に使えるルールとして次に具体化する。営業・成長・プレイセーブ・全件出力・複数候補の巡回は未実装。

## 今回の検証結果

Unity Editor 39項目、Windows Debug実行ファイル39項目、Canvasボタン6項目、WPFデモ38項目が成功した。4つのセルID、客ID、採用候補、文章、画像ハッシュの一致と、実画面の日本語・縦横比を確認した。[検証記録](Verification/UnityFirstPlay-20261211.json)を参照。

検証開始時に本リポジトリのUnityビルドとLibraryは存在せず、終了時はLatestの1組約84.8 MiB、共通Library約19.4 MiBを保持する。実行記録とテスト素材以外にビルドの複製は残していない。
