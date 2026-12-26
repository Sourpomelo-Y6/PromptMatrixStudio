# 第15-F　スタッフ育成の保存・再開と旧形式互換

[15-Eの営業処理](STAGE_15E_FLOOR.md)に形式8を追加した。Unityの通常の新規経営では形式8、初期方針はバランス。形式1～7は自動移行せず、元の形式と規則を維持する。形式8を旧ビルドでは開けない。育成方針の変更画面は15-Hで追加する。

## 記録と再開

- [BusinessSave](../UnityGame/Assets/PromptMatrixGame/Runtime/BusinessSave.cs) は新規作成時に newEquipment、newPolicies、newTraining を有効にする。読込時にはファイルの版で規則を選ぶ。候補IDは従来のプレイ可能者のID順。未雇用者も含め、得意分野と育成規則版1（初期20、残量0）を固定する。
- 準備中は TrainingOf で本人の確定状態、PlannedTraining で下書き込みの方針を取得する。SaveTraining は世代番号・担当ID・育成方針で1人ずつ保存できる。在籍者は勤務案がなくても変更できる。採用予定者は勤務案に含めてから変更し、採用を取り消すとその人の下書きを破棄する。勤務・設備・接客方針の変更は他の人の設定を保持する。
- 開店時に当日分を確定する。[営業記録](../UnityGame/Assets/PromptMatrixGame/Runtime/FloorStorage.cs)は通常の操作履歴に加えて手際の残量と追加行動数を照合する。半自動、介入中、未読、復帰後も同じ操作を再生する。
- 閉店時は能力値、残経験値、手際残量と追加行動数を収支・翌朝疲労と同じ保存に含める。再開時は初期値から計算し直して照合する。保存に失敗した精算は再試行でき、確定済みの日は二重加算しない。翌朝は前日の個人別方針を引き継ぐ。

## 検証結果

Debug限定、TestResults内の模擬素材・一時経営を使用した。

- [形式8の保存試験](../TestResults/15F-7482f671815a4741babe7661f4817e7e/summary.txt)は1,322項目、118回復元。18日間の連続経営と再開を挟む経営の最終状態が一致し、残高44,840円。途中雇用・取り消し、全設備、日替わりの個人別方針、追加行動、手動介入、世代競合、下書き・開店・精算のロック、復旧用コピーを確認。範囲外の方針、操作履歴に合わない手際残量や経験値を拒否した。
- Unity 2021.3.45f2の実Debug Playerを1280×720で各形式4回起動。形式8の[準備](../TestResults/15FP-dcc1a6945ef84216950a95756e546e14/f15-create.txt)、[開店と5手](../TestResults/15FP-dcc1a6945ef84216950a95756e546e14/f15-open.txt)、[営業再開と精算](../TestResults/15FP-dcc1a6945ef84216950a95756e546e14/f15-close.txt)、[翌朝](../TestResults/15FP-dcc1a6945ef84216950a95756e546e14/f15-next.txt)で計67項目。試験コードで指定した手際重視が再開後も維持され、経験値を確認した。[形式7](../TestResults/14FP-9881379cbbde4c0cbb1d8d95b194618b/f14-next.txt)も計63項目通過。両者とも翌朝6,380円。ビルドには作業開始前からある HeartDecoration と StorePlaque の変更も含む。
- [旧回帰22本](../TestResults/12I-regression-1bd23fc6c9be4eaf9070206bb476d946/results.txt)、[13-Fの2,022項目](../TestResults/13F-3380f2f7a9ae4311820ef7c45567db49/summary.txt)、[14-Fの1,346項目](../TestResults/14F-73dc51470d0b42249978d0c06be0b8dd/summary.txt)が通過。[形式6](../TestResults/14D-1d4bc81fadf04fdf99431d60de2f6b17/result.txt)と[形式7](../TestResults/14D-da9a3ec5aae346a488b2c96856b109d4/result.txt)の365日、[形式8](../TestResults/14D-e6739344b7554569a2863029c5dc0417/result.txt)の1,000日の保存コピーを読み込み、同じ世代で再生成した全バイトが一致した。

## 長期保存の早期計測

[Debug C#の計測記録](../TestResults/15F-year-a553e68e2dfa4096b69f65d0393dc4ec/timings.csv)。復元は各3回、進行保存は各計測日の自動進行全手。単位はミリ秒、中央値／最大値。

|営業日|保存バイト数|復元|進行保存|
|---:|---:|---:|---:|
|30|135601|18.639／28.584|17.986／29.974|
|100|458566|27.192／36.457|19.748／22.538|
|365|1700546|102.254／115.263|23.658／25.167|
|1000|4729488|274.398／277.980|33.328／37.271|

[1,000日経営](../TestResults/15F-year-a553e68e2dfa4096b69f65d0393dc4ec/result.txt)は7,500来店、残高2,826,185円。接客方針は日替わり、育成方針はバランス。計測4日間は全操作をディスク保存し、他の日は操作履歴を翌朝まとめて保存した。全履歴書き直しと復元時の再生は残る。実Playerの長期性能は別途計測が必要。365日全操作保存と毎朝再開の照合は15-Iで扱う。実電源断、実素材、実データは未検証。

## 再実行

PowerShell 7.4以降。Player試験には事前に Unity の PromptMatrixGame.Editor.ProjectSetup.BuildDebug と8-Dの模擬素材が必要。照合用のフォルダー名は対応するローカル標本に合わせる。

~~~powershell
foreach ($s in '15F','15FYear','15FPlayer','14FPlayer','14F','13F','12IRegression') {
    pwsh -NoProfile -File "Tests/VerifyStage$s.ps1"
    if ($LASTEXITCODE) { throw $s }
}
foreach ($ref in '13IP-02eca863947f','14I-year-77fedce7eeec46648265c99750367a5e','15F-year-a553e68e2dfa4096b69f65d0393dc4ec') {
    pwsh -NoProfile -File Tests/VerifyStage14D.ps1 -ReadRun $ref
    if ($LASTEXITCODE) { throw $ref }
}
~~~
