# 第16-I　顧客との相性の総合回帰・長期経営・耐久試験

[16-Aの計画](STAGE_16A_PLAN.md)に沿い、[16-H](STAGE_16H_UNITY.md)のコミット 283000b から形式9を検証した。営業、相性、指名、保存形式の規則は変更していない。

## 連続経営と毎朝の再開

[15-I](STAGE_15I_REGRESSION.md)と同じシード42、資金2,500円、4席、初期4人、模擬客4人、予測重視の勤務、自動接客。2日目に待合を購入し、3日目に5人目を雇用、10・15・20日目に快適設備・5席目・休憩室を導入した。接客方針は3種類を日替わりで循環し、育成は毎朝1人ずつ4方針を30日ごとにずらして指定した。各客の最優先の好みは初期担当の1人と一致し、通常の好みは全員と一致する。新人は最優先の一致がない。

[Debug C#の毎朝再開](../TestResults/16I-year-d6e4a225a50846b6861481fc74229792/result.txt)と[実Unity Debug Playerの連続経営](../TestResults/16IP-8ec2186df974/result.txt)を独立に開始。初回保存後、365日間は全操作を保存。経営ごとのGUIDは比較から除外し、同一保存の復元では直近日の来店ID、全組の30日分の記録、指名先、担当別累積完了数も確認する。

[営業記録](../TestResults/16IP-8ec2186df974/year.csv)・[育成記録](../TestResults/16IP-8ec2186df974/training.csv)・[顧客×担当の記録](../TestResults/16IP-8ec2186df974/pairs.csv)を[Python](../Tests/CompareStage16I.py)で照合。完了件数、売上、経費、資金、育成の経験値と能力を検算する。顧客別・組別の満足した日を同日1回にまとめ、常連条件の3日、直近30日の加点、最終満足日、同点順、交代に必要な4点差から指名を再構成する。

## 長期結果

[比較結果](../TestResults/16IP-8ec2186df974/comparison.txt)は全項目合格。365日で両系列とも10,661操作、世代10,662。営業365行、育成1,823行、顧客×担当7,300行が一致した。1,000日までの全4,998人日と20,000組日の検算でも差はなかった。

|日数|来店|完了|時間切れ|閉店打切り|売上（円）|残高（円）|指名あり完了|本人対応|交代|
|---:|---:|---:|---:|---:|---:|---:|---:|---:|---:|
|30|225|200|23|2|120,280|76,015|174|59|1|
|100|750|686|58|6|415,030|280,725|660|240|2|
|365|2,737|2,540|168|29|1,543,630|1,068,010|2,514|926|4|
|1,000|7,500|6,999|426|75|4,317,000|3,022,255|6,973|2,646|9|

満員退店は全期間0件。最多担当の完了割合は365日で20.08%、1,000日で20.03%（各担当1,398～1,402件）。一方、完了時の指名先は最多1,879件（26.95%）、新人394件（5.65%）。新人が初指名を獲得したのは250日目の精算時。担当件数が揃っても指名には偏りが残る。指名本人の対応は37.95%、代替は4,327件。模擬客4人の固定条件なので、より広い客層での指名分布は未確認。

育成は15能力中4項目が上限100、最低92。最初の上限到達は910日目。前段階と同様、長期の成長余地が小さい。第15-Iと比べ営業結果も変わるため、相性だけの因果効果とは解釈しない。

## 保存と復元

366～999日は操作履歴を翌朝にまとめて保存し、1,000日目は全操作を保存。全操作保存日の合計は10,692操作。1,001日目の準備状態を3回復元した。[実Playerの計測](../TestResults/16IP-8ec2186df974/timings.csv)は保存本体のバイト数と処理時間の中央値（ms）。復元は3回、進行保存は当日の自動進行各手、分析と画面再描画は7日・30日を交互に20回。画面再描画は相性分析を対象とした。

|日数|保存容量（B）|復元|進行保存|分析|再描画|
|---:|---:|---:|---:|---:|---:|
|30|136,492|58.8|17.9|1.5|10.7|
|100|463,483|176.8|23.9|2.3|11.9|
|365|1,720,037|608.8|43.1|1.5|10.5|
|1,000|4,762,501|1,674.0|97.5|2.0|10.9|

[15-Iの実測](../TestResults/15IP-37f7c7fae7c5/timings.csv)は365日で復元577.4ms・進行保存44.2ms、1,000日で1,647.4ms・101.1ms。1,000日で容量は33,047B増（約0.7%）。他の試験と並行した区間もあり、小差は性能改善や劣化の根拠にしない。全履歴の書き直しと復元時の再生が長期の負荷として残る。

## 総合回帰と修正

- [旧回帰22本](../TestResults/12I-regression-16bad768690d46b3a208c1e07fc32d52/results.txt)に合格。[旧経営36条件](../TestResults/12I-balance-317a91fc1ca343818e7b9d6f905a9109/balance.csv)は全条件が365日を完走し基準と一致。旧形式6・7・8の模擬保存計4件をコピーして復元し、世代を揃えた再保存で全バイト一致。
- [回帰結果](../TestResults/16I-suite-72848c8ee35c401faa17fac3a4e20fde/results.txt)の各行末は終了コード。13-F、14-F・G、15-D～G、16-D～Gを再実行。16-Fは2,553項目（233復元）、16-Gは216,638項目（1,069期間、指名獲得4、交代2）に合格。実Playerを4回に分けて起動し、作成・営業中・精算・翌朝を確認。[形式9](../TestResults/16FP-11759b99036e41aabc1f1c42043b000c/f16-next.txt)は計73項目、[形式8](../TestResults/15FP-7d958a6f040c4e16a69d75412875185a/f15-next.txt)は計70項目に合格。
- [16-Bの再実行](../TestResults/16B-d0624277fbac44e2bb503e1372b673d3/days.csv)は元の63,000行と、[16-Fの別条件](../TestResults/16F-year-aabfd253f96e4a398eb31c939a8fafd0/year.csv)は元の1,000行とそれぞれハッシュ一致。[16-Eの再実行](../TestResults/16E-e8f120c4dd454bb2b98ac8b52e46d178/days.csv)は[16-C](STAGE_16C_DESIGN.md)のBinary・Stable各16,425行と全列一致。新人の指名獲得はLateで9/9、Popularで6/9を維持した。
- 実Playerの初回は30日目の相性分析で、模擬顧客のIDが画面用の名簿になく例外が発生。担当名と同じく、見つからない場合にIDを表示するよう修正して初日から再実行した。[1280×720の再撮影](../TestResults/16H-029f3beee56f/index.html)は526項目合格。16-Hと比較した17枚中13枚は完全一致、4枚の差分は経営IDの表示範囲内。ほかの4解像度は今回再撮影していない。

## 再現方法

Unity 2021.3.45f2 の PromptMatrixGame.Editor.ProjectSetup.BuildDebug を実行。ビルドには既存の HeartDecoration と StorePlaque の作業中の変更も含む。PowerShell 7.4以降とPython 3を使用する。TestResults 内の模擬素材・保存標本が必要。比較の引数は該当する出力名に置き換える。実データ、実電源断、初見試遊は対象外。

~~~powershell
foreach ($stage in '16IYear','16IPlayer','12IRegression','12IBalance','13F','14F','14G','15D','15E','15F','15G','16D','16E','16F','16G','16B','16FYear','16FPlayer','15FPlayer') {
    pwsh -NoProfile -File "Tests/VerifyStage$stage.ps1"
    if ($LASTEXITCODE) { throw $stage }
}
foreach ($ref in '13IP-02eca863947f','14I-year-77fedce7eeec46648265c99750367a5e','15F-year-a553e68e2dfa4096b69f65d0393dc4ec','15IP-37f7c7fae7c5') {
    pwsh -NoProfile -File Tests/VerifyStage14D.ps1 -ReadRun $ref
    if ($LASTEXITCODE) { throw $ref }
}
pwsh -NoProfile -File Tests/VerifyStage16B.ps1 -Stage16E
python -B Tests/CompareStage16E.py 16C-752c7f0dee1149e7b986ee2faa0d95f5 16E-e8f120c4dd454bb2b98ac8b52e46d178
pwsh -NoProfile -File Tests/VerifyStage16H.ps1 -Sizes 1280x720
pwsh -NoProfile -File Tests/CompareStage12IImages.ps1 -Run 16H-029f3beee56f -Reference 16H-65924b9c0fda -Sizes 1280x720
python -B Tests/CompareStage16I.py 16I-year-d6e4a225a50846b6861481fc74229792 16IP-8ec2186df974 12I-regression-16bad768690d46b3a208c1e07fc32d52 12I-balance-317a91fc1ca343818e7b9d6f905a9109 | Tee-Object TestResults/16IP-8ec2186df974/comparison.txt
~~~
