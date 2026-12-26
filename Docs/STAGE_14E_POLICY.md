# 第14-E　営業中の接客方針

[第14-Cの設計](STAGE_14C_DESIGN.md)に従い、営業単位で3種類の方針を指定できるようにした。今回は営業ロジックと日次精算まで。形式1～6の経営は引き続き標準で動作する。新方針の保存・再開は第14-F、分析画面の集計は第14-G、Unityでの選択は第14-Hで扱う。

## 適用範囲

[ManualFloor](../UnityGame/Assets/PromptMatrixGame/Runtime/ManualFloor.cs)の生成時、または[ArrivalPlan.Open](../UnityGame/Assets/PromptMatrixGame/Runtime/ArrivalPlan.cs)でServicePolicyを渡す。未指定はStandard、不正値は拒否。来店予定を反映するWithPlanでも引き継ぐ。営業中は変更できない。日次精算でDailyResult.Policyに当日の確定値を記録する。勤務方針や人件費、顧客の採点と料金の規則には変更を加えない。

| 方針 | 値 | 自動行動 |
|---|---|---|
| 標準 | Standard（0） | 通常Direct。困惑・拒否後の交流切替と回復時のMatch優先を維持 |
| 回転率重視 | Turnover（1） | 待機客が残り、回復限定でなくIntenseが実行できる席でのみIntenseを優先。ほかはMatch優先 |
| 単価重視 | UnitPrice（2） | Match優先 |

[自動接客](../UnityGame/Assets/PromptMatrixGame/Runtime/AutomaticFloor.cs)は自動配席後、新規到着前の待ち列を使う。半自動では手動配席後に残った待機客を数える。新2案は交流を自動で切り替えない。優先行動が使えない場合は既存の順にDirect、Match、Intense、Feint、Captureを確認する。全候補が使えなければその手を確定せず、エラーを表示できる状態で停止する。

手動席と介入中の席では予約内容を維持する。同じフロアの他の自動席は方針に従う。介入解除やモード変更後も方針は同じ。従来の操作記録は方針を保持しないため、非標準のフロアは記録の読込前にAttachを拒否する。第14-Fでは方針を再現できる新形式だけに接続を許可する。

## 検証

- [個別試験](../TestResults/14E-01b1cc9ddb5c471ab6d94a67c1c80935/summary.txt)は369チェック。待機0→1→0、配席で待ち列が空になる場合、連続進行、手動・半自動・自動、複数席の一部介入、困惑、回復限定、素材不足・再試行、旧記録への接続拒否を確認した。
- [製品ロジックの日別記録](../TestResults/14E-01b1cc9ddb5c471ab6d94a67c1c80935/days.csv)を[第14-Cの実験結果](../TestResults/14C-037f2d1e0a1142a087db860f264aefc2/days.csv)と照合した。シード1・42・99、標準素材・交流Aのみ・Matchのみ、2人・4人・増員と全設備の27条件。3方針の連続経営81系列と、標準の朝から新2案を試す54系列で各365日。計49,275行で完了、待機結果、手数、採点値、常連来店、売上、費用など全列一致。個別の乱数列や全客の行動履歴の比較は含まない。各精算で方針の一致も検証した。
- [第13-E](../TestResults/13E-32f8a4cac4904a8eab4f584437ff5abc/summary.txt)は879項目、[第13-F](../TestResults/13F-356dea477fe14943a71229883cfcda15/summary.txt)は153回の復元を含む2,022項目に合格した。
- [Unity Debug Player・形式6](../TestResults/13IP-02eca863947f/result.txt)は365日で2,737来店、残高865,050円。[日別CSV](../TestResults/13IP-02eca863947f/year.csv)は[第14-D](../TestResults/13IP-b2be52ebdeaa/year.csv)とバイト一致。既存のHeartDecorationとStorePlaqueの変更もビルドに含む。新2案はDebug C#の模擬営業で検証した。画面変更なし。

## 再実行

リポジトリ直下でPowerShell 7とPython 3を使用。比較には第14-Cのローカル記録が必要。出力名を再実行時のものに置き換える。実Player試験の前にUnity 2021.3.45f2で PromptMatrixGame.Editor.ProjectSetup.BuildDebug を実行する。

~~~powershell
pwsh -NoProfile -File Tests/VerifyStage14E.ps1 -Year
python Tests/CompareStage14E.py 14E-01b1cc9ddb5c471ab6d94a67c1c80935 14C-037f2d1e0a1142a087db860f264aefc2
pwsh -NoProfile -File Tests/VerifyStage13E.ps1
pwsh -NoProfile -File Tests/VerifyStage13F.ps1
pwsh -NoProfile -File Tests/VerifyStage13IPlayer.ps1
Get-FileHash TestResults/13IP-02eca863947f/year.csv,TestResults/13IP-b2be52ebdeaa/year.csv
~~~
