# 第13-D　設備管理と日次会計

[第13-C](STAGE_13C_DESIGN.md)の採用設備を[日次台帳](../UnityGame/Assets/PromptMatrixGame/Runtime/DailyFinance.cs)に追加。勤務ありの DailyLedger を equipmentEnabled: true で生成した場合のみ新設備を購入できる。既存の生成経路は引き続き従来規則。製品画面や保存形式にはまだ接続しない。

## 見積もりから精算まで

1. Equipment は設備ごとのフラグ。複数選択はビット和で表す。DailyCosts.Rate は単品の購入費／営業日維持費を円で返す。WaitingArea 500／50、Comfort 1,800／20、FifthSeat 3,000／20、RestRoom 800／5。待合定員追加は対象外。
2. Quote(schedule, purchases) は確定前の試算。Purchased は新規分、Owned は開店後の全設備。取消は選択から外して再見積もりする。Purchase は新規分のみ、Maintenance は新規を含む全所有分。Total は基本費、設備費、在籍費、勤務給、雇用費の合計。維持費があっても待合未購入なら定員2人のまま。
3. 既存の待合と雇用の同時指定を維持し、前提を満たす新設備も同時購入可能。快適設備には前日までの待合購入、5席目には前日までの在籍5人以上が必要。開店前に選択した当日の待合や雇用は数えない。不明なフラグ、所有済みを含む購入案は全体を拒否する。
4. Open で再計算し、必要額と残高が同額なら許可。失敗時は雇用、所有、残高を変更しない。後払いは新規購入・雇用不可で、既存維持費を含めて従来の上限を判定する。成功時に当日分を固定し、閉店まで残高は据え置く。
5. Close の保存処理が成功した後に履歴と残高へ反映する。保存中の再入は拒否し、失敗後は同じ営業日で再試行できる。確定後の再呼び出しは同じ結果を返す。購入日は各 DailyResult.Day と Costs.Purchased で確認でき、過去日の所有状態は変化しない。既存の期間分析は費用総額を集計できる。

## Debug検証

プロジェクト直下で pwsh -NoProfile -File Tests/VerifyStage13D.ps1 を実行。[検証処理](../Tests/EquipmentLedgerChecks.cs)は模擬素材とメモリ上の台帳、TestResults内の実行別出力のみを使用。境界試験では雇用単価を調整し、製品の雇用費3,000円は維持した。

- [第13-D 438項目](../TestResults/13D-230efe89cfa1469fb4e0b7a69c061d8b/summary.txt)合格。所有・購入の組合せ、前提、取消、残高ちょうど・1円不足、後払い、同時雇用と複数購入、保存失敗と再試行、期間収支を確認。全設備所有時の維持費は95円／営業日。
- [旧会計71項目](../TestResults/13D-legacy-f80f90edee2847b9b663da670f62ea90/summary.txt)、[第12-E 93,027項目](../TestResults/12E-3c421452fe494dfa9322d45c8b51aeed/summary.txt)、[第12-F 1,233項目・87回復元](../TestResults/12F-08ffa0260e4243f6914edb0266461555/summary.txt)、[第12-G 190,165項目](../TestResults/12G-e9f54802a35347c3b7524084f9b881c5/summary.txt)合格。

第13-Eで5席目、混雑日編成、待機猶予、休養回復を営業へ反映する。第13-Fで新設備の保存・復元、第13-HでUnity画面を接続する。今回の模擬保存失敗は台帳の再試行を確認したもので、実電源断や新形式のディスク復元は未検証。
