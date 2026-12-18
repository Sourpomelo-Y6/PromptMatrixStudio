# 第7-E-7　通常交流の総合回帰検証

[第7-Eの計画](STAGE_7E_PLAN.md)に沿って、[WPFデモプレイ](DEMO_PLAY.md)と[Unity単独交流](STAGE_7E_UNITY.md)を検証した。**ルール版2の相性2条件・計16回の交流で、全74手が一致した。** ルール版1の操作と営業の回帰検証も合格。ゲーム本体の判定・表示・保存形式は変更していない。

## 遊び分け

|目的|出力と操作|
|---|---|
|版2の4行動を試す|版4の交流全セルまたは全件出力でルール版2をオンにする。WPFはデモプレイ、Unityはパッケージ読込後に「通常交流へ」。同じ従業員・相手・交流を選んで開始する。体力8、最大5手。|
|従来の交流と1席営業|ルール版2をオフにする。通常交流は体力5、最大3手。営業では客を受け付け、担当・交流を選んで配席し、終了後に店舗で精算する。|
|再プレイ|最終ページまで読み、終了理由と履歴を確認して「同じ組でもう一度」。撮影専用のseed 0と通常開始のseed 1077では同じ行動でも結果が変わる。|

パッケージの版と通常交流のルール版は別。版4で rule_version を省略または0にすればルール版1、整数2ならルール版2。版4で明示値1は無効。[受入表](STAGE_7E_PLAN.md)と[出力手順](DATA_EXPORT.md)も参照。

## WPFとUnityの直接照合

[照合スクリプト](../Tests/CompareRule2Visits.ps1)が、同じ版4の24セルに各3案を設定し、相性一致・不一致のパッケージを作成する。[固定5ケース](../Tests/NormalPlayV2Cases.json)に「MMMMM」「IMIMM」「DIMFM」を加えた。Dは素直に動かす、Mは相手に合わせる、Iは激しく動かす、Fはフェイント。

WPFのDemoPlayModelが各ケースを進め、Unity Debug Playerの[検証処理](../UnityGame/Assets/PromptMatrixGame/Runtime/GameScreen.Rule2Verification.cs)が同じ入力列をDemoSessionで再生する。WPFから渡すのは相性条件・初期seed・実行した行動列。Unityは独立に抽選し、各列の終了を検査する。両者の記録は行単位で照合する。

- 一致した項目は手数、行動、反応、抽選前後のseed、抽選値、4状態と実差分、回復制限と使用済みフラグ、終了理由、候補ID、セリフ、表示文の順序。2案目・3案目への移動も確認した。
- 反応は通常26、好意的17、熱心5、戸惑い16、拒否9、ダウン1。自動終了は手数上限8、体力切れ2、拒否3、負担上限2、ダウン1。固定シナリオの通過件数で、自然発生率を示す数値ではない。
- 手動終了と0手取消、画像の拡大、ページ送り、連続入力の抑止、履歴、再プレイは別の操作・セッション検証で確認した。直接照合の74手にこれらの操作は含めない。

### 共通判定と互換性

|検証|結果|
|---|---|
|[共通判定](../Tests/VerifyNormalPlayRulesV2.ps1)|WPF、Unity Editor、Unity Debug Playerの各DLLで相性2条件×1,024列に合格。seed 1077で試算と比較し、セッションの候補位置、確定履歴、終了後の残り入力拒否も検査。|
|境界|体力1・2、親密39・40、高揚49・50、負担19・20、39・40、69・70、99・100、戸惑い直後、連続行動、抽選区間、回復と再拒否、最終手の優先順を検査。到達しにくい状態は単体試験で注入。|
|WPF|データ出力166項目、既存デモ38項目、版1通常デモ18項目、版2デモ243項目に合格。|
|読込・素材|WPFとUnity Editorで共通12ケース。Unity EditorとPlayerで各39項目、素材確認比較各104件、版3通常交流比較各15件に合格。未対応版、不足素材、再読込を含む。|
|ルール版1|[既定シナリオ](../Tests/NormalPlayCases.json)でseed 1077、体力5、最大3手、残体力1で消費2の行動を許す従来仕様を維持。版2では同じ消費超過を拒否。|
|1席営業|[途中保存・再開](SINGLE_SEAT_IN_PROGRESS_SAVE.md)48項目に合格。結果の再開、精算待ち、精算の重複防止、取消を確認。版2では営業に入れない。|

## Unity Debug Playerの実画面

Unity 2021.3.45f2で撮影。下の5解像度で、それぞれ版2単独交流6枚、版1店舗15枚（43項目）、版1単独・営業交流31枚（61項目）を確認した。計260枚の寸法・色数を自動検査し、代表10枚を目視確認して掲載した。制作サンプルがない組み合わせには検証用の代替画像・文章を使用。ボタンイベントを使った検証で、物理マウスによる全座標の操作や全画像の画素一致は検査していない。

|解像度|ルール版2の確認箇所|
|---|---|
|1024×768|[戸惑いと増減、本文2ページ目](Stage7EImages/Regression/result-1024x768.png)|
|1280×720|[行動選択と消費体力](Stage7EImages/Regression/choice-1280x720.png)|
|1400×900|[履歴から3手目を表示](Stage7EImages/Regression/history-1400x900.png)|
|1600×900|[限定回復と選択制限](Stage7EImages/Regression/recovery-1600x900.png)|
|1920×1080|[5手終了と再プレイ](Stage7EImages/Regression/finished-1920x1080.png)|

### ルール版2の3手目

「激しく動かす」で戸惑いが出た。体力5→3、親密25→25、高揚35→60、負担0→25。読み終えるまで行動を選べない。

![版2の結果](Stage7EImages/Regression/result-1600x900.png)

### ルール版1の単独交流と営業

[版1の単独交流](Stage7EImages/Regression/solo-art.selection.png)では2行動と3手表示を維持。[営業中に店舗へ戻った場面](Stage7EImages/Regression/v4-art.page2-store-1.png)ではテーブルに担当・画像・進行を表示する。

![精算後の売上600円と空席](Stage7EImages/Regression/v4-counter.complete.png)

[次の来客の受付](Stage7EImages/Regression/v4-counter.next.png)でも累計売上600円、接客完了1件を維持した。

## 再現手順

リポジトリ直下からPowerShell 7で実行する。Debug限定。模擬データはTestResults内で実行ごとに作成する。実ユーザーの保存データと外部LLMを使わない。

```powershell
dotnet build PromptMatrixStudio/PromptMatrixStudio.csproj -c Debug
pwsh -NoProfile -Sta -File Tests/VerifyDataExport.ps1
pwsh -NoProfile -Sta -File Tests/VerifyDemoPlay.ps1
pwsh -NoProfile -Sta -File Tests/VerifyWpfRule2.ps1
pwsh -NoProfile -Sta -File Tests/VerifyPackageReaders.ps1
pwsh -NoProfile -Sta -File Tests/VerifyUnityGame.ps1 -UnityPath 'C:/Program Files/Unity 2021.3.45f2/Editor/Unity.exe'
foreach ($target in 'Wpf','Unity','Player') {
    pwsh -NoProfile -File Tests/VerifyNormalPlayRulesV2.ps1 -Target $target
    if ($LASTEXITCODE) { throw $target }
}
pwsh -NoProfile -Sta -File Tests/VerifyUnityRule2.ps1 -Size 1600x900 -CompareWpf
foreach ($size in '1024x768','1280x720','1400x900','1920x1080') {
    pwsh -NoProfile -Sta -File Tests/VerifyUnityRule2.ps1 -Size $size
    if ($LASTEXITCODE) { throw $size }
}
```

VerifyUnityGameの出力にある runDirectory 末尾の UnityVerification- に続く32桁を指定する。

```powershell
$runId = Read-Host 'UnityVerification の32桁のID'
pwsh -NoProfile -Sta -File Tests/VerifyServiceFloor.ps1 -RunId $runId
pwsh -NoProfile -Sta -File Tests/VerifyServiceFloor.ps1 -RunId $runId -Exchange
```

[版2の画面検証](../Tests/VerifyUnityRule2.ps1)の -CompareWpf は最新の検証処理を含むDebug Playerを使用する。出力先の routes.tsv が入力列、wpf.tsv と unity.tsv が各手の照合記録。今回のWPFビルドはエラー0件、既存の net5.0-windows に対する NETSDK1138 警告あり。

## 次段階

第7-Fでは特殊成立・追加抽選・演出の接続前に、今回の通常抽選のみの結果を比較基準として残す。特殊成立を追加した場合は乱数消費順を分けて検証する。版2の満足度、料金、1席営業、途中保存は第7-Gの範囲。
