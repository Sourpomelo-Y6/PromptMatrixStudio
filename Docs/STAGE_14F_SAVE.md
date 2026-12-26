# 第14-F　接客方針の保存・再開と旧形式互換

[第14-E](STAGE_14E_POLICY.md)の3方針を形式7に保存する。Unityで通常の新規経営を作ると形式7・標準で始まる。形式1～6の保存を開いても形式7へ移行せず、従来どおり標準で営業する。形式7の保存は形式6までの旧ビルドでは開けない。方針選択画面は第14-Hで追加する。

## 保存契約

- [BusinessSave](../UnityGame/Assets/PromptMatrixGame/Runtime/BusinessSave.cs)のUsesPoliciesは形式7のみ。勤務・設備は形式6と同じ仕組みを使う。Policyは準備中の選択、営業中と精算後は当日の確定値を表す。
- 準備中はSavePolicyで勤務表を作る前にも選択可能。既存の勤務・購入案、後払い設定、来店予定を維持する。SaveDraftのpolicy引数で同時保存でき、省略すると現在の選択を維持する。準備中の保存回数に方針だけの更新も含める。保存が成功してからメモリ上の選択と世代を更新する。
- 開店時にフロアの方針を固定する。営業中・精算後の変更は拒否する。再開時は各営業日の方針を読み、勤務と設備を復元してから操作を再生する。旧フロア単独の保存には新方針を接続できない。
- 確定済みの履歴を再出力するときは各DailyResult.Policyを使う。翌朝は前日の方針を初期値として引き継ぐ。第14-Gでは過去の各日の集計にDailyResult.Policyを使い、現在の選択で過去の結果を分類し直さない。

| 形式7の追加位置 | 内容 |
|---|---|
| 準備中の来店予定の直後、勤務案の席数の直前 | 準備中の選択を1バイト。勤務案がなくても記録する |
| 各営業日の設備購入マスクの直後、実効席数の直前 | 当日の確定値を1バイト。営業途中も含む |

0は標準、1は回転率重視、2は単価重視。範囲外は読込・書込とも拒否する。既存の世代確認、SHA-256、復旧用コピー、再生後の照合を維持する。

## 検証結果

Debug、TestResults内の一時データと模擬素材のみ使用した。

- [形式7の保存試験](../TestResults/14F-0ab781fd5f5e45afbede97bff042266d/summary.txt)は1,346チェック、117回の復元。3方針を日替わりにした12日間で連続経営と再開を繰り返す経営の記録が一致し、どちらも残高28,440円。雇用、全設備購入、5席、勤務と疲労、翌朝の方針、半自動での手動介入・未読・自動復帰も確認した。
- 同試験で、世代の競合、選択保存と精算時のロック、精算再試行、方針値の範囲外、保存済みの行動と矛盾する方針への書換え、復旧用コピーを確認した。形式5・6では方針の変更を拒否し、勤務案の再開後も元の形式で開店した。
- Unity 2021.3.45f2の実Debug Playerを1280×720で4回起動。新規作成時に標準を確認し、試験コードから回転率重視を指定した。[準備中の保存](../TestResults/14FP-173daafa61024fdfab0b4062bd2600f2/f14-create.txt)、[勤務案の再開と営業5手](../TestResults/14FP-173daafa61024fdfab0b4062bd2600f2/f14-open.txt)、[営業再開と精算](../TestResults/14FP-173daafa61024fdfab0b4062bd2600f2/f14-close.txt)、[精算後の再開と翌朝](../TestResults/14FP-173daafa61024fdfab0b4062bd2600f2/f14-next.txt)で計60チェック。翌朝も回転率重視、残高6,380円。実Playerビルドには既存のHeartDecorationとStorePlaqueの変更も含む。
- [旧回帰22本](../TestResults/12I-regression-a64c4685309a4c53812d74f8b13982e7/results.txt)、[第13-Fの2,022項目・153回の復元](../TestResults/13F-0137c95d13264061b58c0f7677d8944a/summary.txt)、[第14-Eの369項目](../TestResults/14E-b7207e472f2a4de69aa9ad46eb5aa86c/summary.txt)に合格。[第14-Eの形式6・365日保存](../TestResults/14D-7498ad5961f3496dbf6cea328b16a11e/result.txt)はコピーを読み込み、同じ世代で再生成した全バイトが一致した。
- 形式7の365日連続・毎朝再開比較と実Playerでの全操作保存耐久は第14-Iで扱う。今回のロック試験に実電源断は含まない。

## 再実行

PowerShell 7.4以降でリポジトリ直下から実行。実Player試験の前にUnityの PromptMatrixGame.Editor.ProjectSetup.BuildDebug を実行する。旧回帰と旧保存照合には各スクリプト指定のローカル標本、実Playerには第8-Dの模擬素材が必要。

~~~powershell
pwsh -NoProfile -File Tests/VerifyStage14F.ps1
pwsh -NoProfile -File Tests/VerifyStage14FPlayer.ps1
pwsh -NoProfile -File Tests/VerifyStage14E.ps1
pwsh -NoProfile -File Tests/VerifyStage14D.ps1 -ReadRun 13IP-02eca863947f
pwsh -NoProfile -File Tests/VerifyStage13F.ps1
pwsh -NoProfile -File Tests/VerifyStage12IRegression.ps1
~~~
