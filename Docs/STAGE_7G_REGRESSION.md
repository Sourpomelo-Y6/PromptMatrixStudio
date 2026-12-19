# 第7-G-7　満足度・料金・1席営業・途中保存の総合回帰検証

**5解像度すべてでWPFとUnity Debug Playerの20交流・94手と20件の採点結果が一致した。** 版1の保存形式1・2を継続利用でき、版2の形式3でも再開、取消、精算の結果が一致した。[操作方法](STAGE_7G_SCREEN.md)と[保存形式の対応表](STAGE_7G_PLAN.md)を参照。

## 画面と直接照合

|解像度|単独交流の照合|版2営業|版1店舗・交流|画像検査（Player＋WPF）|
|---|---|---:|---:|---:|
|1024×768|94手・20件一致|78項目|43＋61項目|70＋1枚|
|1280×720|94手・20件一致|78項目|43＋61項目|70＋1枚|
|1400×900|94手・20件一致|78項目|43＋61項目|70＋1枚|
|1600×900|94手・20件一致|78項目|43＋61項目|70＋1枚|
|1920×1080|94手・20件一致|78項目|43＋61項目|70＋1枚|

- [直接照合](../Tests/CompareRule2Visits.ps1)では同じ模擬パッケージの2環境で独立に再生した。全手の30列には候補ID、文章順序、追加抽選、特殊評価、体力と状態変化を含む。読了後に終了理由、8項目の内訳、補正前後の合計、基本料金と今回料金を含む16列も比較し、WPFの表示値を確認した。
- [解像度間の照合](../Tests/VerifyStage7GResults.ps1)では出力のたびに新しくなる候補IDだけを除き、残り29列と採点16列が一致した。同じ20交流を5回繰り返した結果であり、異なる100交流の統計ではない。
- Unity 2021.3.45f2のWindows x64 Development Buildで単独交流14枚、版2営業10枚、版1店舗15枚、版1交流31枚を各解像度で撮影。WPFの実タブは画面外で指定の寸法に配置した。計355枚の寸法とサンプリングした色数を検査し、各解像度の精算待ち・未読再開・WPF採点の15枚を並べて目視確認した。料金、内訳、操作ボタンに見切れは見られなかった。全画像の画素一致、物理マウスの全座標、演出の滑らかさは検査していない。
- [代表画面の比較](../TestResults/G7-31e8e4933c54/review.png)と[版2営業50枚・WPF採点5枚](../TestResults/G7-31e8e4933c54/Stage7G7-Screens.zip)はローカルの一時出力。再実行時には新しい出力先を使う。

## 保存互換性と営業

|対象|結果|
|---|---|
|[版1の固定セーブ](STAGE_7G_LEGACY_BASELINE.md)|形式1の2地点、形式2の8地点で読込前後のSHA-256と更新日時が不変。継続8区間の保存内容が基準と一致。別途、従来の営業保存48項目も合格。|
|[版2の営業](STAGE_7G_SERVICE.md)|保存なしの35項目合格。古い操作、再精算、未読結果のままの精算を防止。|
|[形式3](STAGE_7G_SAVE.md)|通常10段階と異常14件で148項目合格。別の13項目で同一世代の差し替え、パッケージ移動、画像欠落、代替表示を確認。|
|[版2の営業画面](../Tests/VerifyRule2ServiceScreen.ps1)|各解像度で4回起動。書込失敗後の再試行、競合後の再読込、最終手未読・精算待ち・取消待ちの再開を確認。世代20、使用中の席なし、96点700円・取消0円・39点80円、完了2件、累計780円。|

単独交流の同時発動は96点、別手発動は91点、つかむ単独は71点、同時発動と拒否の重複は62点。順に700・700・600・600円。WPFの料金は参考表示であり、営業台帳を更新するのはUnityのみ。

## 既存機能と修正点

- WPF Debugの出力166項目、従来デモ38項目、通常デモ18項目、版2デモ409項目に合格。ビルド時に既存のNETSDK1138警告あり（net5.0-windows）。
- Unity EditorとPlayerは各39項目、素材プレビュー各104比較、版3通常交流各15比較に合格。WPFとUnity Editorの共通読込12ケースにも合格。
- WPF・Editor・Playerの各DLLで特殊なし2,048通りと特殊あり6,250通り、採点・料金境界を確認。第7-Fの延べ154万交流と第7-Gの料金26条件・260万交流を再実行し、保存済みの集計に一致した。
- 初回は第7-F時点のルール版2テストが営業ボタンの非表示を求めて停止した。第7-G-6の仕様に合わせ、有効な「1席営業へ」が1つだけ存在することを検査するよう修正。版1専用の保存経路に入らない検査は維持した。営業画面テストに追加した保存結果の検査でもmanifestハッシュの取得漏れを修正し、5解像度で再実行した。第7-G-7でゲーム本体のルール・料金・保存形式は変更していない。

## 再現手順

対象リポジトリ直下のPowerShell 7で実行する。Unity Editorを閉じ、依存関係は復元済みとする。検証用の模擬データはメモリとTestResultsだけに置く。旧版基準は第7-G-1で作ったものを維持する。

~~~powershell
$ErrorActionPreference='Stop'
$unity='C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe'
function Invoke-RegressionCheck([string]$name,[string[]]$options=@()) {
    pwsh -NoProfile -Sta -File "Tests/$name.ps1" @options
    if ($LASTEXITCODE) { throw $name }
}
dotnet build PromptMatrixStudio/PromptMatrixStudio.csproj -c Debug --no-restore
if ($LASTEXITCODE) { throw 'WPF' }
foreach ($name in 'VerifyDataExport','VerifyDemoPlay','VerifyNormalPlayBalance7F','VerifyNormalPlayFees7G') {
    Invoke-RegressionCheck $name
}
Invoke-RegressionCheck VerifyWpfRule2 @('-Capture')
Invoke-RegressionCheck VerifyUnityGame @('-UnityPath',$unity)
$run=Read-Host 'UnityVerification- の後の32桁'
Invoke-RegressionCheck VerifyPackageReaders @('-UnityPath',$unity)
foreach ($target in 'Wpf','Unity','Player') {
    Invoke-RegressionCheck VerifyNormalPlayRulesV2 @('-Target',$target)
}
Invoke-RegressionCheck VerifyLegacyServiceBaseline @('-BaselineId','442a1430750d')
Invoke-RegressionCheck VerifyServiceFloor @('-RunId',$run)
Invoke-RegressionCheck VerifyServiceFloor @('-RunId',$run,'-Exchange')
$fixture=$null
foreach ($size in '1024x768','1280x720','1400x900','1600x900','1920x1080') {
    Invoke-RegressionCheck VerifyUnityRule2 @('-Size',$size,'-CompareWpf')
    if (!$fixture) { $fixture=Read-Host 'UnityRule2- の後の32桁（営業用に固定）' }
    Invoke-RegressionCheck VerifyRule2ServiceScreen @('-RunId',$fixture,'-Size',$size)
}
Invoke-RegressionCheck VerifyRule2Service @('-RunId',$fixture)
Invoke-RegressionCheck VerifyRule2ServiceSave @('-RunId',$fixture)
Invoke-RegressionCheck VerifyRule2ServiceSave @('-RunId',$fixture,'-FallbackOnly')
~~~

今回の営業用素材は UnityRule2-4367ed1cc0af4b13bb4b5ef4dc268973。再集計時は下記の実行IDを使用する。再撮影時は上の解像度順に新しいIDへ置き換える。

~~~powershell
$visits='e79bd47b34284be8bcbee53b6e2ff83b','6a17c6f4be6545daa433f875341d9d90','4c1d61b91b0a48e6aa299ed461eb8809','d68de199818743e69d788ae9bca43312','40a3c8a05f36487092b07ae412afaa6a'
$desks='e5035a4e9514','b8f3cdf7851d','20e51f95d07c','3978c0bd9332','a28d69e5d6d5'
$wf='b6b8126b41444313b3d2ffddd3927d6e'
$floor='2dae4cb82bb6'
$exchange='a3b33a37e8db'
./Tests/VerifyStage7GResults.ps1 -VisitIds $visits -ServiceIds $desks -WpfId $wf -FloorId $floor -ExchangeId $exchange
~~~
