# 第14-D　長期保存の性能と互換性

[第14-A](STAGE_14A_PLAN.md)の暫定目標は365日後に復元1秒、進行保存50ms以内。[第13-I](STAGE_13I_REGRESSION.md)と同じ形式6、シード42、予測重視、自動接客で測定した。**実Debug Playerの中央値は復元538.670ms、進行保存45.704ms。進行保存の最大値50.010msは目標をわずかに超えた。**

## Unity Debug Player

Unity 2021.3.45f2、Windows、1280×720。単位はms、中央値／最大値。復元は各3回、進行保存は当日の自動進行全手（行動決定を含む）。他の試験と並行せず測定した。第13-Iは以前の記録で負荷条件も異なるため、変更の効果の切り分けには下の同一環境のDebug C#比較を使う。

| 実行 | 保存バイト数 | 復元 | 進行保存 |
|---|---:|---:|---:|
| 第13-I 再測定・365日 | 1,591,088 | 2,185.6／2,304.4 | 136.2／175.1 |
| 第14-D・30日 | 126,685 | 55.547／62.627 | 19.192／20.985 |
| 第14-D・100日 | 431,248 | 147.777／152.547 | 24.698／28.301 |
| 第14-D・365日 | 1,591,088 | 538.670／540.144 | 45.704／50.010 |

[実Player測定](../TestResults/13IP-b2be52ebdeaa/timings.csv)・[日別記録](../TestResults/13IP-b2be52ebdeaa/year.csv)。365日で2,737来店、残高865,050円。段階的に変更した時点での進行保存中央値は[集計・直列化などの改善後](../TestResults/13IP-61b1231e382e/timings.csv)106.567ms、[Windows標準のSHA-256に切替後](../TestResults/13IP-615aa71d196d/timings.csv)49.267ms。最後に書き込み照合用のバッファを再利用した。

## 処理別の調査

PowerShell 7のDebug C#で[変更前 8e8b4da](../TestResults/14D-f3d9e06644ce405cb48bc0f548db233c/parts.csv)と[変更後](../TestResults/14D-8c4a73ac56ca44088c5bb8183747938c/parts.csv)を別プロセスで順番に実行。計測を挿入するのはTestResults内のソースコピーのみ。Windows版Unity固有のSHA-256呼び出しはこの比較に含まない。各列は個別の中央値であり、合計が総時間と一致するとは限らない。

| 日数・版 | 復元全体 | 読込 | 朝の状態と予定 | 営業再生 | 進行保存全体 | 直列化 | ファイル更新 |
|---|---:|---:|---:|---:|---:|---:|---:|
| 365・前 | 403.601 | 6.112 | 295.851 | 85.296 | 33.425 | 2.949 | 30.152 |
| 365・後 | 113.853 | 2.810 | 3.679 | 94.757 | 24.159 | 0.167 | 23.851 |
| 1,000・前 | 2,452.558 | 17.158 | 2,203.878 | 206.623 | 68.296 | 7.315 | 59.340 |
| 1,000・後 | 236.584 | 5.047 | 9.395 | 194.572 | 32.149 | 0.627 | 31.353 |

- 復元中、毎朝それまでの全接客を再集計していた。確定日を順に1回ずつ集計し、技能は満足した接客の回数、常連は満足した日数で数える。同日複数回の扱い、担当選択の日数・直近日・IDの優先順位を維持した。日ごとの開店状態は独立して保持する。
- 確定済みの日のバイナリをメモリに保持し、新しく確定した分だけ追加する。保存に失敗しても未精算分は再利用しない。復元後の初回保存では履歴を再構築するため、定常時より遅くなる可能性がある。履歴サイズに応じた追加メモリが必要になる。
- ファイルの読込・連結・照合で配列の複製を削減した。Windows版Unityでは64KiB以上のSHA-256にOSのBCryptHashを使い、利用不可の場合は従来のSHA256.Createに戻す。ハッシュ形式、世代記録、排他制御、一時ファイルの全バイト照合、ディスクへのフラッシュ、本体と復旧用コピーの更新順序を維持した。
- 書き込みは引き続きファイル全体、復元は初日から全操作を再生して照合する。新規形式、差分ファイル、スナップショットの追加は見送った。ファイル上限は32MiBのまま。1,000日後のファイルは4,382,093バイト。

## 互換性と範囲

[旧版](../TestResults/14D-f3d9e06644ce405cb48bc0f548db233c/year.csv)と[新版](../TestResults/14D-8c4a73ac56ca44088c5bb8183747938c/year.csv)の1,000行が一致し、最初の365行は実Playerとも一致。1,000日で7,500来店、残高2,437,715円、1,001日目の予定を確認した。

- [旧→新](../TestResults/14D-141ad941f5834cdd832ea1aa74525e83/result.txt)・[新→旧](../TestResults/14D-5d3c30c339fb42f7863588280da75196/result.txt)の1,000日保存、[第13-I Player→新](../TestResults/14D-6be45282f2db431ca46098ff774f94fa/result.txt)・[第14-D Player→旧](../TestResults/14D-ac8d24e9bc604307883f9b4a27065aeb/result.txt)の365日保存を再読込した。テスト用コピーで同一世代の準備画面を再生成し、SHA-256を含め元ファイルと全バイト一致した。
- [第8～12段階の旧回帰](../TestResults/12I-regression-0c9debdc3ca54a9db75752a754b7e18a/results.txt)は最終版で22本すべて合格。
- [第13-F](../TestResults/13F-aa86000a21e14074a1616daaefcaba0e/summary.txt)の2,022項目、153回の復元を確認。
- 実Playerは30・100・365日目、Debug C#はさらに1,000日目の全操作をディスク保存した。その他の日は操作記録を翌朝まとめて保存。実Playerで365日間の全操作を保存する試験は第14-Iに残す。実電源断、実素材、実データは未検証。実Playerビルドには既存のHeartDecorationとStorePlaqueの変更も含む。

## 再現手順

リポジトリ直下でPowerShell 7.4以降、Python 3を使用。Unityの PromptMatrixGame.Editor.ProjectSetup.BuildDebug でビルドする。各実行の終了を待ち、以下の出力名は再実行時の名前に置き換える。旧版ソースにはローカルの8e8b4daが必要。

~~~powershell
pwsh -NoProfile -File Tests/VerifyStage14D.ps1 -Baseline
pwsh -NoProfile -File Tests/VerifyStage14D.ps1
pwsh -NoProfile -File Tests/VerifyStage13IPlayer.ps1
python Tests/CompareStage14D.py 14D-f3d9e06644ce405cb48bc0f548db233c 14D-8c4a73ac56ca44088c5bb8183747938c 13IP-b2be52ebdeaa
pwsh -NoProfile -File Tests/VerifyStage14D.ps1 -ReadRun 14D-f3d9e06644ce405cb48bc0f548db233c
pwsh -NoProfile -File Tests/VerifyStage14D.ps1 -Baseline -ReadRun 14D-8c4a73ac56ca44088c5bb8183747938c
pwsh -NoProfile -File Tests/VerifyStage14D.ps1 -Baseline -ReadRun 13IP-b2be52ebdeaa
pwsh -NoProfile -File Tests/VerifyStage13F.ps1
pwsh -NoProfile -File Tests/VerifyStage12IRegression.ps1
~~~
