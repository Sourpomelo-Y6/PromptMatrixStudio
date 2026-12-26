# 第15-I　スタッフ育成の総合回帰・長期耐久試験

[15-Aの計画](STAGE_15A_PLAN.md)に沿い、[15-H](STAGE_15H_UNITY.md)のコミット 9c81511 を基準に形式8を検証した。今回の変更は検証処理、比較スクリプトと記録のみ。育成・営業規則、保存形式は変更していない。

## 連続経営と毎朝の再開

シード42、資金2,500円、4席、初期4人、模擬客4人、予測重視、自動接客。2日目に待合、3日目に5人目、10・15・20日目に快適設備・5席目・休憩室を導入した。接客方針は標準、回転率重視、単価重視を日替わりで循環。毎朝、在籍者から順番に1人を選択し、30日ごとにずらした4方針のうち名簿順に対応する育成方針を勤務案と一緒に指定した。他の担当は前日の方針を維持した。

[実Debug Playerの連続経営](../TestResults/15IP-37f7c7fae7c5/year.csv)と[Debug C#の毎朝再開](../TestResults/15I-year-6c4db6e19d794901bd228ec8c868bcd7/year.csv)は初回保存の後、365日とも全操作をディスク保存。各10,639操作、世代10,640となった。営業結果、勤務、設備、疲労、方針、行動集計、翌朝の予定を含む365行と、[個人別記録](../TestResults/15IP-37f7c7fae7c5/training.csv)の1,823行が[毎朝再開側](../TestResults/15I-year-6c4db6e19d794901bd228ec8c868bcd7/training.csv)と一致した。経営ごとのGUIDは系列間の比較から除き、同じ保存の復元時には直近日の来店IDも確認した。

|営業日数|来店|完了|時間切れ|満員|閉店打切り|売上（円）|残高（円）|
|---:|---:|---:|---:|---:|---:|---:|---:|
|30|225|202|21|0|2|114,530|70,365|
|100|750|688|53|0|9|397,160|262,825|
|365|2,737|2,531|171|0|35|1,471,380|995,730|
|1,000|7,500|6,995|427|0|78|4,124,530|2,829,625|

実Playerは366～999日の操作履歴を翌朝にまとめて保存し、1,000日目は再び全操作を保存した。[結果](../TestResults/15IP-37f7c7fae7c5/result.txt)の diskOperations は全操作保存日の合計10,671。1,001日目の準備状態を3回復元した。[比較処理](../Tests/CompareStage15I.py)で全日分の来店内訳・投資時期・維持費・人件費を含む収支と残高を照合した。

## 成長の偏りと上限

全4,998人日について、勤務・担当件数・完了数から日上限20の経験値を算出し、配分、得意補正と累積必要量の等差数列から能力と残経験値を再計算して一致した。手際の累積値は全日0～799。表は接客力／手際／体力の順。

|担当|勤務日数|365日目|1,000日目|最初の上限到達|
|---|---:|---|---|---|
|staff|774|67／61／61|100／94／94|892日目・接客力|
|staff2|775|61／67／61|95／100／93|903日目・手際|
|staff3|776|61／61／66|93／94／100|912日目・体力|
|staff4|781|62／62／62|95／95／96|なし|
|staff5|782|65／60／60|100／91／91|972日目・接客力|

365日目は上限到達なし。1,000日目は15項目中4項目が100で、全能力が100の担当はいなかった。ただし最低値も91となり、長期には個人差が縮まる。今回の勤務条件と方針の循環に限った結果で、常に一つの能力に集中する経営や後半での採用は別途評価が必要。

## 実Playerの性能

[計測結果](../TestResults/15IP-37f7c7fae7c5/timings.csv)。1280×720、単位はミリ秒、中央値／最大値。復元は各3回、進行保存は当日の自動行動を含む全手。分析と育成タブ構築は7日・30日を交互に20回。復元用の個体には切り替えず連続経営を維持した。他試験との並行実行を含む。

|日数|保存バイト数|復元|進行保存|分析|育成タブ構築|
|---:|---:|---:|---:|---:|---:|
|30|135,658|56.2／66.7|19.9／21.1|0.9／16.0|9.5／63.3|
|100|459,875|197.4／199.4|29.7／31.2|1.8／4.2|13.1／15.8|
|365|1,700,587|577.4／584.1|44.2／49.1|1.1／3.5|9.9／13.5|
|1,000|4,729,454|1,647.4／1,657.1|101.1／104.4|1.2／4.5|10.1／13.5|

365日後の目安（復元1秒、進行保存50ms）を最大値でも満たした。1,000日では両方超過した。全履歴書き直しと復元時再生は残っている。今後は保存時に変更分だけを書き、確定済みの途中時点から再生できる方式を互換性・障害復旧と併せて検討する。

## その他の回帰

- [旧回帰22本](../TestResults/12I-regression-4b59576599d74c40a950e341f48d866d/results.txt)が通過。[旧36系列](../TestResults/12I-balance-7eb90309afb04971afd7980b1b925d21/balance.csv)、設備144系列52,560日、接客方針49,275日分が基準と一致。
- 育成基礎157,174項目。営業統合44項目と[15-Eの再試験](../TestResults/15E-e4f39a0b1e7e43dbabce1d3a83fa00ec/summary.txt)で15-Cの90系列について日別・個人別CSV一致。[保存・精算再試行](../TestResults/15F-1ba65a9219df49d391466996e3c04502/summary.txt)1,330項目、118回復元。[育成分析](../TestResults/15G-96f3525988c34efe8d8448624a765a3a/summary.txt)142,164項目。13-F、14-F、14-Gも通過。
- 形式6・7の365日標本と形式8の15-Fおよび[今回の1,000日標本](../TestResults/14D-3652a283753f4ef69fe084c9e57b88a3/result.txt)をコピーし、同じ世代で再生成した全バイトが元と一致。[形式8](../TestResults/15FP-6ddbe0f28fa147e89945f7ae2e4988d7/f15-next.txt)と[形式7](../TestResults/14FP-4e482d2a40a74ab78f226cb65b0d8d38/f14-next.txt)を各4回起動して翌朝まで確認。
- [画面回帰](../TestResults/15H-c69c30d2cf1f/index.html)は5解像度で2,140項目。[15-Hとの画像比較](../TestResults/15H-c69c30d2cf1f/comparison.csv)は75枚中40枚が完全一致、35枚の差は経営IDの表示範囲内。
- DebugとTestResults内の模擬データに限定。ビルドには既存のHeartDecorationとStorePlaqueの変更を含む。長期試験では営業処理を直接実行し、ボタン操作は別の14日試験で確認した。実電源断、実素材・実データ、初見試遊、1,000日すべての全操作ディスク保存は未実施。

## 再実行

Unity 2021.3.45f2 の PromptMatrixGame.Editor.ProjectSetup.BuildDebug でビルドする。PowerShell 7.4以降とPython 3を使用し、リポジトリ直下で実行する。比較用には各スクリプトが指定するTestResultsの模擬標本が必要。出力名は今回の例なので、比較時は新しい試験の出力名に置き換える。

~~~powershell
foreach ($stage in '15IYear','15IPlayer','12IRegression','12IBalance','13F','14F','14G','15D','15F','15G','15H','15FPlayer','14FPlayer') {
    pwsh -NoProfile -File "Tests/VerifyStage$stage.ps1"
    if ($LASTEXITCODE) { throw $stage }
}
pwsh -NoProfile -File Tests/VerifyStage15E.ps1 -Year -Reference 15C-fe171ea5eaaf44b0b4c45b6ea39fed47
pwsh -NoProfile -File Tests/VerifyStage14E.ps1 -Year
python -B Tests/CompareStage14E.py 14E-1e9dc09d9c624f84a79715fbff770cd9 14C-037f2d1e0a1142a087db860f264aefc2
pwsh -NoProfile -File Tests/VerifyStage13E.ps1 -Year
python -B Tests/CompareStage13E.py 13E-cacca948e12a46238c0ec57074f82927 13C-9dd5e42dc0a04b15bda809c9cefc3846 13C-9530337aaec148e4aabc9899f290d171 13C-2d908e98489c459fa9cdd31db89c5264
foreach ($ref in '13IP-02eca863947f','14I-year-77fedce7eeec46648265c99750367a5e','15F-year-a553e68e2dfa4096b69f65d0393dc4ec','15IP-37f7c7fae7c5') {
    pwsh -NoProfile -File Tests/VerifyStage14D.ps1 -ReadRun $ref
    if ($LASTEXITCODE) { throw $ref }
}
pwsh -NoProfile -File Tests/CompareStage12IImages.ps1 -Run 15H-c69c30d2cf1f -Reference 15H-ce05aa4d86ce
python -B Tests/CompareStage15I.py 15I-year-6c4db6e19d794901bd228ec8c868bcd7 15IP-37f7c7fae7c5 12I-regression-4b59576599d74c40a950e341f48d866d 12I-balance-7eb90309afb04971afd7980b1b925d21
~~~
