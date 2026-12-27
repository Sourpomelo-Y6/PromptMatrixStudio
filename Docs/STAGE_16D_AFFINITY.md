# 第16-D　好み・相性・指名計算の基礎実装

[16-Cの設計](STAGE_16C_DESIGN.md)に沿って[CustomerAffinity.cs](../UnityGame/Assets/PromptMatrixGame/Runtime/CustomerAffinity.cs)を追加。単独の計算処理まで。現行の営業、単発交流、形式1～8の保存処理に変更はない。

## 16-Eからの利用方法

- パッケージの参照検証後、顧客別に CustomerPreferences を生成する。Features は入力順に重複排除した読み取り専用リスト。Priority は先頭、空なら null。Evaluate に担当の特徴IDを渡すと PriorityMatch、OrdinaryMatches、Stars、Matches、Points を返す。通常一致のみなら最大2星。反応判定には Matches、素点には既存の相性点を置き換えて Points を使う。追加加点はしない。
- CustomerMorning の初期値は1日目の朝。Preferred と Completed はそれぞれ当日の指名と前日までの担当別完了数。Record は客と担当の累積満足日数、最終日、直近30日数、指名評価を返す。未達成は0。RegularSince は3日目の達成日で、翌朝から参照できる。
- 朝の状態に Next(DailyResult) で当日分を渡し、返された翌朝状態は精算成功時に採用する。完了のみを対象とし、最終満足度70以上を客別・組別に同日1回数える。元の状態は変化しない。営業日不一致は拒否。再開時は初日から順に確定日を反映する。途中の日を飛ばさない。
- 客と担当の組ごとに30ビットの満足日記録を保持。最下位が前日。毎朝、来店なしでも期限切れを反映する。評価は累積上限10＋直近日数×2。最終満足日降順、IDのOrdinal昇順で同点を解決し、現指名があれば差4以上で交代する。保持する朝の状態量は日数に依存しない。

## Debug検証

[境界値テスト](../Tests/CustomerAffinityChecks.cs)は空・重複・大小文字・順位・通常3件・星と点数・69/70・同日再訪・別担当・常連化・同点・差3/4・累積と30日上限・期限切れだけでの交代・再試行を確認。[結果](../TestResults/16D-3132c627738b41a7b8afbf00aa380b48/summary.txt)

[比較実験](../Tests/AffinityTrials.cs)では従来の全履歴によるStable計算で営業し、別に確定伝票から新しい朝状態を算出。5条件×9系列×365朝の16,425回、指名と常連化日、全20組の累積・最終日・直近・評価と担当完了数を照合した。全4方式を含む[日別CSV](../TestResults/16C-cdb10a83ce7e48dca57a901382f34254/days.csv)は[16-Cの65,700行](../TestResults/16C-752c7f0dee1149e7b986ee2faa0d95f5/days.csv)とハッシュ一致。新規計算を使った配席・採点の検証は16-E、保存再開は16-F以降。

~~~powershell
pwsh -NoProfile -File Tests/VerifyStage16D.ps1
pwsh -NoProfile -File Tests/VerifyStage16B.ps1 -Stage16C
~~~
