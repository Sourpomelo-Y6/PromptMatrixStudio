# 第16-F　形式9の保存・再開と旧形式互換

[16-Eの営業統合](STAGE_16E_FLOOR.md)を[Unityの通常の新規経営](../UnityGame/Assets/PromptMatrixGame/Runtime/GameScreen.Business.cs)で有効にした。新規経営は形式9。形式1～8を開いた場合は元の版と規則を維持し、自動移行しない。形式9は旧ビルドでは開けない。相性の詳細画面は16-Hで扱う。

## 保存の仕組み

- [BusinessSave](../UnityGame/Assets/PromptMatrixGame/Runtime/BusinessSave.cs)は新規作成時、育成有効かつ customerFactory 指定時に形式9を選ぶ。再開時は保存版を先に読み、形式9の場合だけ初日の CustomerDay を作る。形式8は育成と従来の相性・担当希望を維持する。
- [顧客定義](../UnityGame/Assets/PromptMatrixGame/Runtime/CustomerAffinity.cs)は規則版1、プレイ可能な未雇用候補を含む担当IDと特徴、顧客IDと好みを名簿に続けて1組記録する。特徴は重複を除いたOrdinal順、好みは重複を除いた入力順。先頭の優先特徴が変わらないようにする。再開時は素材側から正規のバイト列を作って照合し、定義の欠落・不一致は上書きせず拒否する。
- 各朝は前日までの確定伝票を順に反映し、指名、常連化日、満足日数、直近30日、担当完了数を再現する。指名交代差4を日ごとに適用し、保存済みの朝の条件・来店予定と照合する。過去の朝は記録に使う技能・常連情報を残し、集計用の顧客状態への参照を外す。
- 営業途中は当日の朝と同じ相性情報を持つ営業記録だけを接続し、勤務・育成・操作を再生する。精算後の Customers は翌朝分、Opening は翌朝準備まで当日分。確定前の保存失敗時は顧客実績を進めない。

## Debug検証

TestResults内の模擬素材、固定台詞、一時保存を使用。実データ、実電源断、初見試遊は未実施。

- [形式9の保存試験](../TestResults/16F-7fd6506f8e03498dbbd557ee6460e941/summary.txt)は2,553項目、233回復元。36日間の連続経営と再開を挟む経営で、指名・直近実績・担当別完了数・伝票・育成・収支を照合し、残高84,950円。6日目から17日目まで指名担当を休ませ、休日代替と伝票上の指名交代1件を確認。休養指定のない[初回試験](../TestResults/16F-8b810b544056434ebc6db592f14a5def/summary.txt)では交代なし。
- [顧客試験](../Tests/CustomerSaveChecks.cs)と[共通保存試験](../Tests/TrainingSaveChecks.cs)で、好みの入れ替え、未雇用者の特徴変更、定義なし、世代競合、破損・復旧用コピー、下書き・開店・精算のロック、未読・手動介入・自動復帰を確認した。
- Unity 2021.3.45f2の実Debug Playerを1280×720で各形式4回起動。形式9は[準備](../TestResults/16FP-d615e34bebae48a8a688b763a6d182a8/f16-create.txt)、[開店・5手](../TestResults/16FP-d615e34bebae48a8a688b763a6d182a8/f16-open.txt)、[再開・精算](../TestResults/16FP-d615e34bebae48a8a688b763a6d182a8/f16-close.txt)、[翌朝](../TestResults/16FP-d615e34bebae48a8a688b763a6d182a8/f16-next.txt)の計73項目、[形式8](../TestResults/15FP-a9c17e0770ae4969b2e84a6e5d4ac642/f15-next.txt)は計70項目に合格。両方とも翌朝6,380円。ビルドには既存のHeartDecorationとStorePlaqueの作業中の変更も含む。
- [旧回帰22本](../TestResults/12I-regression-3b98669c0b364b95adbbc205868a7bb0/results.txt)、[13-F](../TestResults/13F-1f04eaaa0bef4e91b73f327f41661d28/summary.txt)の2,022項目、[14-F](../TestResults/14F-604e1e2feeec4286bd7e1511303c6ff6/summary.txt)の1,346項目、[15-F](../TestResults/15F-d5c61b1edac7421782cd400895cf0ff4/summary.txt)の1,330項目、16-D・16-Eの個別試験に合格。以前の模擬保存のコピーを使い、[形式6](../TestResults/14D-1608f735b37641c68930493a24c7036b/result.txt)、[形式7](../TestResults/14D-ddb6df4c2664441aa0416cdb50ea2b7f/result.txt)、形式8の[標本1](../TestResults/14D-9d004aac1d6343da8340d0a20dd4dbed/result.txt)・[標本2](../TestResults/14D-cddb082fba094d54af6615f19f05ee35/result.txt)は同じ世代で再生成した全バイトが一致した。

## 長期保存

[Debug C#の1,000日試験](../TestResults/16F-year-5cfd8a9987c54782a7363fbc1cabd669/result.txt)は7,500来店、残高3,018,915円。計測日ごとに3回復元し、指名・担当別の30日記録・完了数と営業結果を照合した。[計測値](../TestResults/16F-year-5cfd8a9987c54782a7363fbc1cabd669/timings.csv)は中央値。進行保存は計測日の自動進行全手が対象。

|営業日|保存バイト数|復元 ms|進行保存 ms|
|---:|---:|---:|---:|
|30|136,489|19.915|17.448|
|100|462,213|30.097|18.624|
|365|1,715,028|102.113|22.470|
|1,000|4,761,130|357.004|31.405|

計測日以外は操作記録を翌朝に一括保存した。全履歴の書き直しと復元時の再生は引き続き日数に依存する。実Playerでの長期性能と365日の全操作保存・毎朝再開の比較は16-Iで扱う。

## 再現

PowerShell 7.4以降。Player試験にはUnityの ProjectSetup.BuildDebug と8-Dの模擬素材が必要。旧版照合はローカルの模擬標本を指定する。

~~~powershell
foreach ($s in '16F','16FYear','16FPlayer','15FPlayer','12IRegression','13F','14F','15F','16D','16E') {
    pwsh -NoProfile -File "Tests/VerifyStage$s.ps1"
    if ($LASTEXITCODE) { throw $s }
}
foreach ($ref in '13IP-02eca863947f','14I-year-77fedce7eeec46648265c99750367a5e','15F-year-a553e68e2dfa4096b69f65d0393dc4ec','15IP-37f7c7fae7c5') {
    pwsh -NoProfile -File Tests/VerifyStage14D.ps1 -ReadRun $ref
    if ($LASTEXITCODE) { throw $ref }
}
~~~
