# 第16-E　顧客との相性と営業・勤務・育成・配席の統合

[16-Cの設計](STAGE_16C_DESIGN.md)と[16-Dの計算](STAGE_16D_AFFINITY.md)をメモリ上の継続経営に接続した。現時点のUnity新規経営は形式8のまま。形式9の保存と再開は16-Fで扱う。

## 開店から精算まで

1. [CustomerDay](../UnityGame/Assets/PromptMatrixGame/Runtime/CustomerAffinity.cs)に雇用候補全員の特徴IDと顧客別の好みIDを渡す。検証済みのパッケージを前提に全組の相性を初日に固定する。先頭の好みを優先し、Details で一致内訳を取得できる。DailyLedger の trainingEnabled を true、customers に初日の状態を指定する。未指定なら従来動作。
2. OpeningConditions.Progress.Next(book.History, book.Customers) の戻り値を来店計画、勤務案、営業の SetOpening に共用する。これにより常連重視の勤務案にも当日の指名が反映される。SetSchedule の後に book.Open を呼ぶ。朝の取り違え、未登録の組み合わせは開店前に拒否する。
3. [自動配席](../UnityGame/Assets/PromptMatrixGame/Runtime/AutomaticFloor.cs)は勤務・空き・交流の開始条件を満たす候補から、指名、星、得意、前日までの累積完了数が少ない順、ID順で選ぶ。推薦理由に FewerCompletions を追加。本人が対応できないときは既存の代替理由を維持する。手動選択時は実担当で判定する。
4. [交流](../UnityGame/Assets/PromptMatrixGame/Runtime/NormalPlaySessionV3.cs)の開始時に星1以上を反応の一致条件にして、相性素点を0/3/5/8に置換する。作業用コピーと手動終了の見積もりにも反映する。料金表、疲労補正後の接客力、手際、体力、育成方針、接客3方針の自動行動は維持する。
5. [精算](../UnityGame/Assets/PromptMatrixGame/Runtime/DailyFinance.cs)で確定伝票から翌朝候補を作り、保存処理が成功した後に履歴・育成と一緒に公開する。失敗時は当日状態のまま再試行できる。再度のCloseで二重計上しない。

## Debug検証

[個別テスト](../Tests/CustomerFloorChecks.cs)で指名優先、常連重視の勤務、同時指名、接客中・休日の代替、手動変更と介入、料金見積もり、取消、担当分散、育成方針、精算失敗と再試行、旧保存への接続拒否を確認した。[結果](../TestResults/16E-91826e551d5f4e6cbddd4a573659f2db/summary.txt)

[比較実験](../Tests/AffinityTrials.cs)は16-Cと同じ5条件・3方針・3シードで365日ずつ。模擬素材と固定台詞を使用。来店順と時刻は現行方式で固定し、長期不在は検証用の勤務候補除外で再現。新方式は製品の配席・採点・朝の指名を使用し、実績から別計算した指名と勤務案の希望人数、完了客の相性点も検査した。

|方式|営業日|完了|16-Cとの日別全列比較|
|---|---:|---:|---|
|現行 Binary|16,425|112,260|一致|
|統合 Stable|16,425|112,231|一致|

[統合結果](../TestResults/16E-03331205fd514271aed2cb3749d76d69/days.csv)と[比較元](../TestResults/16C-752c7f0dee1149e7b986ee2faa0d95f5/days.csv)の対応する32,850行が一致。試験コード変更後に16-Bの63,000行と16-Cの65,700行も再実行し、それぞれ元のCSVとハッシュ一致。16-D境界値、15-Eの44項目、15-Fの1,330項目（118回復元）も合格した。

~~~powershell
pwsh -NoProfile -File Tests/VerifyStage16E.ps1
pwsh -NoProfile -File Tests/VerifyStage16B.ps1 -Stage16C
pwsh -NoProfile -File Tests/VerifyStage16B.ps1 -Stage16E
python -B Tests/CompareStage16E.py 16C-752c7f0dee1149e7b986ee2faa0d95f5 16E-03331205fd514271aed2cb3749d76d69
~~~

再実行時は最後の2引数を今回生成した16Cと16Eのフォルダー名に替える。各実行は別のpwshプロセスを使う。

## 16-Fへの引き継ぎ

旧ジャーナルは相性を復元できないため、相性有効時のAttachは拒否する。形式9では特徴・好みの順序を固定し、朝の指名を確定日順に復元してから勤務・営業を再現する。営業途中の再開、旧形式全体の回帰、来店履歴が次の来店に与える影響、実Unity Debug Playerの画面確認は今回の検証範囲外。
