# 第17-D　集客計算と来店計画

[17-Cの設計](STAGE_17C_DESIGN.md)を確定した87893f8を基準に、[CampaignPlan.cs](../UnityGame/Assets/PromptMatrixGame/Runtime/CampaignPlan.cs)を追加した。既存の自然来店・営業・保存処理には変更なし。

## 17-Eから使う手順

1. 自然来店のArrivalPlanと同じ朝のOpeningConditions、全営業履歴、名簿、経営シード、席数と自然予報の自動編成をCampaignMorning.FromHistoryに渡す。履歴は退店も含め、全員が訪問済みになれば走査を終える。常連はRegularSinceで判定する。手動編成前に朝の条件を固定し、同じ朝は使い回す。
2. Calendarで季節・予告・開催を確認し、Previewで広告、参加、チラシ分散を試す。無施策はNone、不参加、分散なし。Arrivalsには時刻・客・指名先・自然／広告／イベントの区別がある。自然傾向はNatural.Kind、編成提案にはStaffingKindを使う。広告とイベントは別々の固定整数乱数列を使い、第17-C実験用のSystem.Randomと抽選列そのものは異なる。
3. Issueで対象枯渇、期間外、満枠を識別する。満枠時に広告分は表示用に残るが、参加を解除して再選択するまで確定不可。部分削減はTrimmedで示し、1件以上なら参加費300円。春秋に対象がいなければEventFallbackで一般への切替を示す。
4. 最終の勤務・設備等の見積額と残高をCheckに渡し、結果がNoneの場合のみ採用する。無施策の通常資金判定は既存台帳に委ねる。ここでは引き落としを行わない。台帳、勤務提案、予報表示、配席との接続は17-E、保存は17-F以降。

## Debug検証

~~~powershell
pwsh -NoProfile -File Tests/VerifyStage17D.ps1
pwsh -NoProfile -File Tests/VerifyStage16D.ps1
~~~

[集客試験](../Tests/CampaignChecks.cs)の[結果](../TestResults/17D-b3ac2eef804b4311a4b2a8d367c933d1/summary.txt)と[相性回帰](../TestResults/16D-7ad42602924443dd9bc57ef6784d12a7/summary.txt)は合格。

- 365日分の季節・予告・開催、対象不在、未訪問枯渇、指名なし常連、分散の同点と追加後の再判定、模擬営業で未完了3件の翌朝の訪問判定を確認。
- 自然5傾向×四季の開催日×128シード×広告なしを含む5択で12,800条件。自然客・時刻・指名の維持、再選択、広告とイベントの独立性、残高1,499円と1,500円、編成用10件境界を確認。満枠915件、部分削減3,950件、最大15件、3種同時刻871件。
- 初回試走で近接シードの最初の抽選が偏ったため初期値の混合を追加。120日それぞれで連番256シードのチラシと大規模広告を検査し、全日で全枠数が出現し偏りの検査を通過した。厳密な統計的保証ではない。
- 実Unity Player、実データ、集客を含む保存再開は今回の試験対象外。
