# 第12-C　勤務と休養の基礎

[第12-B](STAGE_12B_DESIGN.md)の朝の条件と翌朝の計算を[WorkSchedule.cs](../UnityGame/Assets/PromptMatrixGame/Runtime/WorkSchedule.cs)に追加した。既存規則の営業にはまだ適用しない。

- EmployeeShift は担当1人の勤務と朝の疲労を固定する。StatusAt は新規配席時刻で判定し、時計8で前半から後半へ切り替え、20以降は閉店。接客中の担当を外す処理はない。AdjustSatisfaction には0～100の確定素点を渡す。例として疲労60なら72が69になる。
- NextFatigue には完了件数と前半担当の延長ステップ数を渡す。取消は完了に含めず、実際の延長は含める。疲労60の前半勤務で完了0、延長2なら翌朝61。計算を繰り返しても朝の状態は変わらない。
- WorkSchedule は担当ID別の勤務表を複製し、空の名簿・ID重複・勤務可能者がいる全員休日を拒否する。全員100のときだけ RequiresRecovery が成立し、RecoverWithoutOpening で全員50の朝を返す。同じ営業日の勤務表を組み直す。営業時計、予定、乱数、会計への依存はない。休業履歴の永続化は12-Fで扱う。

## 検証

リポジトリ直下で pwsh -NoProfile -File Tests/VerifyStage12C.ps1 を実行。Debug定義で現行の来店・配席・精算と同時にコンパイルした。

- [勤務試験](../Tests/WorkScheduleChecks.cs)は[55,138項目通過](../TestResults/12C-8de0c4541f584dcf9c70629ecad961ec/summary.txt)。疲労0～100、時計0～21、素点0～100、完了0～10件、前半延長0～12、異常入力と上限処理を確認。1人と2人で各担当が毎日終日3件を完了する固定負荷では、各365営業日に回復120回。最初の6日で100に達し、その後は50から3日で100に戻る。これは休業復帰の反復試験で、来店シミュレーションによる休業頻度の予測ではない。
- [既存来店の回帰](../TestResults/12C-8de0c4541f584dcf9c70629ecad961ec/arrivals.txt)は49,761項目通過。180営業日・1,350来店。勤務を適用した配席、延長の実測、希望代替は12-D、費用は12-E、実Player画面は12-Hで確認する。
