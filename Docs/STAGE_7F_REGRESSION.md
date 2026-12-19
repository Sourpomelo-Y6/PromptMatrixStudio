# 第7-F-8　特殊発動の総合回帰検証

対象は第7-F-7完了時点の master（0fe3797）。[第7-F計画](STAGE_7F_PLAN.md)の最終確認として、WPFとUnityで同じ入力を再生した。**5解像度すべてで20交流・94手が一致**。既存の素材確認、版1通常交流、1席営業、途中保存・再開にも合格した。

## 遊び方と検証範囲

|目的|設定と動作|
|---|---|
|特殊発動のある単独交流|[版4で出力](DATA_EXPORT.md)し「通常交流ルール版2を指定する」をオン。[WPF](DEMO_PLAY.md)または[Unity](STAGE_7F_UNITY.md)で同じ担当者・相手・交流を選ぶ。体力8、最大5手。|
|従来のパッケージ|版4でルール指定を省略または0にすればルール版1。版4の明示値1は無効。版1パッケージの固定反応、版2・3の既存動作も維持。|
|1席営業|版2パッケージまたはルール版1の版4で利用。ルール版2では営業に入れない。満足度の本番採点、料金、版2ルールの営業・途中保存は第7-G。|

## 版2の直接照合

[比較処理](../Tests/CompareRule2Visits.ps1)は、WPFで実行した相性条件・初期seed・行動列を [Debug Player](../UnityGame/Assets/PromptMatrixGame/Runtime/GameScreen.Rule2Verification.cs) に渡す。反応は各環境で独立に抽選する。各解像度の同一パッケージ内で、候補IDを含む30列のTSVを行単位で比較した。解像度ごとにパッケージを作り直すため、生成時に割り当てるIDは異なる。

- [第7-Eの16交流](STAGE_7E_VERIFICATION.md)は基本4行動×6反応の24セルを使用。相性2条件で固定5例と MMMMM、IMIMM、DIMFM。追加抽選を有効にして74手を再生した。第7-Eの固定値は通常抽選直後のseedと比較し、追加抽選後は別の期待値で検査する。
- 48セルの相性一致・IMIMCを4交流20手追加。I＝激しく動かす、M＝相手に合わせる、C＝心をつかむ。表示素材は[制作サンプル](STAGE_7F_UNITY.md)と模擬文章。
- 比較対象は手数、行動、通常反応、抽選前・通常抽選後・確定時のseed、両抽選値、4状態と増減、限定回復、終了理由、候補ID、台詞、本文順序、特殊結果、評価対象、表示セル、候補位置、特殊使用済み状態。ページ送り・拡大・履歴・再プレイは別のボタン試験で検査した。

|追加した初期seed|観測結果|
|---:|---|
|387276917|4手目97で失敗。5手目31で同時成立。通常反応は通常、専用セルを表示。|
|48|4手目37で開く。5手目はC単独。負担度は4手目に15から0へ。|
|1077|5手目はC単独。親密度55で開く抽選なし。|
|601|4手目93で失敗。5手目39で同時成立するが拒否と重複。Cの拒否セルを表示し、履歴に評価対象外と記録。|

各94手の内訳は通常27、好意的29、熱心10、戸惑い17、拒否10、ダウン1。追加抽選13回。C単独2件、開く単独4件、同時2件で、8件中7件が評価対象。自動終了は手数上限8、体力切れ6、拒否3、負担上限2、ダウン1。これらは同じシナリオを繰り返した検証件数で、発生率の比較は[第7-F-7の大量試算](STAGE_7F_BALANCE.md)を参照。

## 既存機能と境界値

|検証|結果|
|---|---|
|WPF Debug|出力166項目、既存デモ38項目、ルール版1通常デモ18項目、版2デモ400項目に合格。ビルドはエラー0件、net5.0-windowsの既存警告NETSDK1138あり。|
|共通ルール|WPF・Unity Editor・Playerの各DLLで従来2,048列と特殊あり6,250列に合格。Cの高揚79/80・負担40/41・体力1/2、開くの親密64/65・負担30/31・抽選49/50、終了競合、限定回復、取消、再試行を確認。|
|読込と候補|WPF・Unity Editor共通12ケース。全収録・Cのみ・開くのみ・基本のみの14交流68手を別途照合。専用素材の未収録と破損を区別。独立文章80プレビュー・3手も確認。|
|Unity Editor・Player|固定反応は各39項目、素材確認は各104件、版3通常交流は各15件、従来の版2パッケージは各3手。Canvasは固定反応7、通常16、素材確認9、版3通常19、営業15項目に合格。|
|[1席営業と途中保存](SINGLE_SEAT_IN_PROGRESS_SAVE.md)|48項目に合格。精算済みIDの再送、書込失敗後の再試行、再起動後の売上、取消、移動後の読込、破損データ、結果表示・読了・精算待ちからの再開を検査。|
|大量試算の再実行|第7-Dの14条件と第7-Fの保存済み3表を再照合。照合分込みで7,363,097手。|

## 5解像度の実画面

Unity 2021.3.45f2 の Windows x64 Development Build を使用。各解像度で版2単独交流14枚、版1店舗15枚（43項目）、版1単独・営業交流31枚（61項目）を撮影し、合計300枚の寸法と色数を検査した。ボタンイベントを使っており、物理マウスの全座標や演出の滑らかさは評価していない。

|寸法|照合|第7-F-6の代表画像との比較|
|---|---|---|
|1024×768|94手一致|[拒否優先](Stage7FImages/Unity/refuse.png)|
|1280×720|94手一致|[選択可能](Stage7FImages/Unity/choice.png)|
|1400×900|94手一致|[開いた後のC](Stage7FImages/Unity/separate.png)|
|1600×900|94手一致|[つかむ](Stage7FImages/Unity/capture.png)・[開く](Stage7FImages/Unity/open.png)・[同時](Stage7FImages/Unity/together.png)・[履歴](Stage7FImages/Unity/history.png)|
|1920×1080|94手一致|[拡大](Stage7FImages/Unity/zoom.png)|

上記8枚のうち拡大以外は再撮影したPNGのSHA-256が一致。拡大は両画像を32ビットARGBで読み、2,073,600画素中20画素に最大1階調の差を確認した。完全一致とは扱わず、同寸法・拡大から復帰後のページと状態の維持を合格条件とした。既存の掲載画像は保持した。低解像度の拒否画面と版1精算完了画面は今回の画像も目視確認した。

5回分の unity.tsv から、出力ごとに採番される候補IDだけを除いて比較したところ、残り29列も全94手で一致した。各回のWPF対Unityの比較では候補IDも除外していない。

## 再現手順

対象リポジトリ直下でPowerShell 7を使用。Debug限定。模擬候補・テストパッケージ・営業保存・ログ・撮影画像はメモリまたは TestResults 内の実行別ディレクトリを使う。ユーザーの保存データと外部LLMは不要。実行前に同じUnityプロジェクトをEditorで開いていないことを確認する。以下の例は依存関係が復元済みの場合。

~~~powershell
$ErrorActionPreference = 'Stop'
$unity = 'C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe'
function Invoke-RegressionCheck([string]$scriptName, [string[]]$options = @()) {
    pwsh -NoProfile -STA -File "Tests/$scriptName.ps1" @options
    if ($LASTEXITCODE) { throw $scriptName }
}
dotnet build PromptMatrixStudio/PromptMatrixStudio.csproj -c Debug --no-restore
if ($LASTEXITCODE) { throw 'WPF build' }
foreach ($name in 'VerifyDataExport','VerifyDemoPlay','VerifyWpfRule2','VerifyNormalPlayBalance7F') {
    Invoke-RegressionCheck $name
}
Invoke-RegressionCheck VerifyUnityGame @('-UnityPath',$unity)
$runId = Read-Host '直前のrunDirectoryにあるUnityVerification-の後の32桁'
Invoke-RegressionCheck VerifyPackageReaders @('-UnityPath',$unity)
foreach ($target in 'Wpf','Unity','Player') {
    Invoke-RegressionCheck VerifyNormalPlayRulesV2 @('-Target',$target)
}
Invoke-RegressionCheck VerifyServiceFloor @('-RunId',$runId)
Invoke-RegressionCheck VerifyServiceFloor @('-RunId',$runId,'-Exchange')
foreach ($size in '1600x900','1024x768','1280x720','1400x900','1920x1080') {
    Invoke-RegressionCheck VerifyUnityRule2 @('-Size',$size,'-CompareWpf')
}
~~~

検証結果は UnityVerification-* のレポート、Floor-* の summary.json、UnityRule2-* の routes.tsv・wpf.tsv・unity.tsv・player.log とPNGで確認できる。版1の既存保存を版2に移す処理は追加していない。第7-Gでは拒否時の特殊無効と同時発動の減点軽減を区別し、版1と版2の保存識別・再開・二重精算防止を検証する。
