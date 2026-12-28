# 第18-G　経営目標の経営分析

[18-Fの形式11保存](STAGE_18F_SAVE.md)を確定したd2dcf2eを基準に、[BusinessAnalysis](../UnityGame/Assets/PromptMatrixGame/Runtime/BusinessAnalysis.cs)に[経営目標の分析](../UnityGame/Assets/PromptMatrixGame/Runtime/GoalAnalysis.cs)を追加した。形式1～10のGoalsはnull。保存形式と営業規則は変更していない。画面は18-Hで接続する。

## 期間と分母

- Current.GoalsとPrevious.Goalsは直近7日・30日とその前期。前期は14日・60日が揃ってから生成する。終了した日が期間に入る挑戦を新しい順に1件ずつ数える。進行中は含めない。朝の放棄はその日の精算後から集計する。解除実績は初回解除日で集計する。
- Total、Short、Medium、ByKindは全体、短期、中期、9種類別の件数。達成率SuccessRateは達成件数を達成と未達の合計で割った0～1の値。放棄・件数不足は別掲する。対象0件はnull。GoalSuccessRateChangeは両期に率がある場合だけ差を返す。画面で差をポイント表示するときは100倍する。
- 日型で絞り込んでも、挑戦の成否・達成率・店舗評判の根拠は全営業日とする。通常の収支等は従来どおり選択した日型で絞る。画面では目標欄に「全営業日」と明記する。
- Goals.Lifetimeは分析作成時の精算日までの履歴と実績。Goals.Recordsは達成した挑戦を判定版・種類・期間・最大席数別に集計し、自己ベストと達成回数を返す。同値では初回を維持する。進行中の挑戦は別途BusinessSave.Goals.Activeから取得する。

## 店舗評判と未達の見方

Goals.Currentは直近最大30日、Goals.Previousは60日以上でその前の30日。7日分析でもこの期間は変えない。Scoresの4軸と前期差、Basisの集計値、平均待ち、最多指名、本人未対応数、新規客数、退店・キャンセル、必要件数までの不足を確認できる。各軸の前期差はどちらかが未集計ならnull。初回精算前は日数0で全軸未集計。

Reviewsの各行には以下を持たせた。

- Attemptは目標ID、期間、開始日、終了日、判定結果と根拠。Requirementは[判定と共通の条件](../UnityGame/Assets/PromptMatrixGame/Runtime/BusinessGoals.cs)から目標値、実績値、差を取得する。完了率・常連率・本人対応率は百分率で、差はポイント数。満足度は点、純利益は円。各判定は表示丸め前の整数で行う。件数不足時はMissingSamplesを使いShortfallはnull。放棄には達成条件との差を付けない。
- Operationsは挑戦の開始日から実際に精算した日数分のPeriodSummary。直近7日に終了した30日目標でも対象30日をすべて参照する。早期達成後の日や朝の放棄当日を含めず、精算ゼロ日の放棄ではnull。満席・時間切れ・閉店退店、広告費・参加費、人件費、設備費、方針別勤務人数、育成、顧客、集客の各内訳を参照できる。観測した内訳から施策の因果効果は断定しない。

分析作成時に精算日、終了履歴の末尾、解除日、評判を固定する。期間集計・全履歴・自己ベスト・各挑戦の営業内訳は初回参照時に計算し、後日の精算を混ぜない。

## 検証

~~~powershell
pwsh -NoProfile -File Tests/VerifyStage18G.ps1
pwsh -NoProfile -File Tests/VerifyStage17G.ps1 -Regression
pwsh -NoProfile -File Tests/VerifyStage18D.ps1
pwsh -NoProfile -File Tests/VerifyStage18E.ps1
~~~

[分析試験](../Tests/GoalAnalysisChecks.cs)はPowerShell 7・Debug、TestResults内の一時保存、模擬素材、固定台詞のみを使用した。

- [65営業日、3,656チェック](../TestResults/18G-6c01c35406b54a0da15aa2964dd6b113/summary.txt)に合格。形式11で達成6、未達5、放棄2。初日、14・60日の前期境界、日型、未精算・放棄、期間をまたぐ目標、自己ベスト、履歴固定、再開後の伝票内訳、形式10の非表示用nullを確認。通常日は既存の試験用一括精算、10日目は通常の開店・進行・精算を使用。件数不足と端数は別の合成データで確認。
- [集客](../TestResults/17G-22de91e9e103444084400eef0ea1d2c7/summary.txt)、[接客方針・育成・設備](../TestResults/17G-22de91e9e103444084400eef0ea1d2c7/regression.txt)、[判定境界と再集計](../TestResults/18D-0d8a57e7face45b9ad57754283f0e73b/summary.txt)、[営業統合の1,000日比較](../TestResults/18E-ddc4702650b34efa8f7125e386692c8c/summary.txt)も合格。
- Unity画面の操作と撮影は18-H、長期の保存再開と分析負荷の確認は18-Iで行う。
