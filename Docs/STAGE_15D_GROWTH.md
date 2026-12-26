# 第15-D　スタッフ育成の基礎実装

[15-Cの設計](STAGE_15C_DESIGN.md)に沿って[StaffGrowth.cs](../UnityGame/Assets/PromptMatrixGame/Runtime/StaffGrowth.cs)を追加した。既存の営業・会計や保存形式は変更していない。

## 第15-Eからの呼び出し方

- Candidates は未雇用者も含む初回名簿を受け、担当IDごとに固定した得意分野と初期能力を返す。未指定は名簿上の位置で4種を循環。表示順を変えるときは同じ辞書を参照する。途中採用も初回精算日は任意の正の営業日でよい。
- 朝に WithPolicy で個人の方針を選び、開店時の状態を営業中は固定する。各操作は元の状態を変更しない。初期能力20、最大100。Points と Remaining は経験値の1万分の1単位。上限到達時は両方0。
- 手際は通常自動処理の後に次の行動が可能な場合だけ AccumulateSpeed を呼ぶ。追加処理でもう一度呼ばない。成功した場合だけ返り値を採用する。手動・介入中の除外、時計や行動の巻き戻しは営業側で扱う。
- 閉店時は成長前の能力で疲労補正済み満足度に AdjustSatisfaction、通常計算後の翌朝疲労に AdjustFatigue を適用する。Settle には営業日、勤務区分、担当来店数、完了数を渡す。休日は両件数0。全員休養は同じ朝に戻るため Settle を呼ばない。
- 精算が成功してから全員分の返り値を採用する。同日再適用は最初の結果を維持し、過去日は拒否する。日付と実績の整合、複数人と会計の同時確定は15-E、保存・再開は15-Fで扱う。

## Debug検証

リポジトリ直下で以下を実行した。

~~~powershell
pwsh -NoProfile -File Tests/VerifyStage15D.ps1
pwsh -NoProfile -File Tests/VerifyStage12C.ps1
~~~

- [育成試験](../Tests/StaffGrowthChecks.cs)は既存の営業・会計・保存ロジックと同時にコンパイルし、[157,174項目通過](../TestResults/15D-79074a6ebc3c44bd91022e898b5c74fd/summary.txt)。4得意分野×4育成方針で各1,000日の模擬勤務を入力。累積必要量の等差数列と照合し、端数、複数昇級、日上限、能力上限、休日、途中採用、同日再試行、手際残量の持ち越し、疲労軽減、異常入力を確認した。
- 既存の[来店49,761項目](../TestResults/12C-f8dff566e2f34c968190170497e6bfeb/arrivals.txt)と[勤務55,138項目](../TestResults/12C-f8dff566e2f34c968190170497e6bfeb/summary.txt)も通過した。

1,000日は育成計算の単体試験。営業を伴う長期経営、実Player、画面、保存再開は未検証。
