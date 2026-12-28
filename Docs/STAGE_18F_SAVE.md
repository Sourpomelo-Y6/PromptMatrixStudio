# 第18-F　経営目標の形式11保存・再開と旧形式互換

[18-Eの営業統合](STAGE_18E_INTEGRATION.md)を確定したe6b9d33を基準に、[経営保存](../UnityGame/Assets/PromptMatrixGame/Runtime/BusinessSave.cs)、[目標の保存処理](../UnityGame/Assets/PromptMatrixGame/Runtime/GoalSave.cs)、[Unityの新規経営](../UnityGame/Assets/PromptMatrixGame/Runtime/GameScreen.Business.cs)を更新した。通常の新規経営は形式11。旧形式を開いても昇格や実績の遡及付与は行わない。形式11は旧ビルドでは開けない。

## 保存と再生

- 新規作成で集客と顧客定義を有効にしてnewGoalsを指定する。再開時は保存済みの版のみを使う。形式11は勤務、設備、接客方針、育成、相性、集客の全規則を継承する。形式1～10ではUsesGoalsはfalse、Goalsはnull。第17段階の専用検証は従来どおり形式10以下で行う。
- 形式11だけ名簿・下書き更新回数の直後に判定版1と操作数を各4バイトで置き、朝の操作を実行順に保存する。1操作は営業日4、種別1、期間1、値1、挑戦ID 8の計15バイト。開始は種類と連番、放棄は対象IDと値0、称号は期間・IDとも0で値は解除済みバッジまたは255（未設定）。列挙値の順序、判定式、条件表は版1の再生契約に含む。
- 既存スロットとミラーに一括記録し、別ファイルは作らない。朝の操作は下書き更新として世代を1進める。勤務、購入、繰延、育成、接客方針、集客の既存下書きを維持する。書き込み失敗時は追加した操作を取り除き、目標・称号・次の挑戦IDを変えない。不確定な書き込みは既存の再読込要求に従う。
- 復元時に版、件数、営業日の範囲と順序、挑戦ID、提示条件、解除済み称号を確認。営業ごとに開店前の操作を再生し、精算した日だけ18-Eの判定を一度実行する。営業途中・終了後未精算は当日分を加算せず、翌朝の下書きがある場合はその朝の操作まで再生する。
- 開始日・期間・版から期限と条件を復元する。進捗、終了履歴、自己ベスト、解除日、評判は操作と検証済みの営業記録から再構築する。精算コールバック時点の前日進捗を重ねて保存しない。再生中に通知は発行しない。再開後のLastAwardsとLastResultsは直近の精算結果であり、画面側では再開を新しい解除として扱わない。
- データ量は操作数に比例する。全履歴の再生は従来どおり必要。判定版変更時には版1を再生できるようにすること。

## 18-G以降の利用

画面・分析はBusinessSave.Goalsの読み取り専用インターフェースを使う。開始可否はCanStartGoalで確認し、準備中のみ現在のGenerationを付けてStartGoal、AbandonGoal、SaveTitleを呼ぶ。放棄では表示中の挑戦IDも渡す。通常のUnity画面に選択ボタンを追加するのは18-H。

## 検証

~~~powershell
pwsh -NoProfile -File Tests/VerifyStage18F.ps1
pwsh -NoProfile -File Tests/VerifyStage18F.ps1 -Legacy
pwsh -NoProfile -File Tests/VerifyStage12IRegression.ps1
pwsh -NoProfile -File Tests/VerifyStage14D.ps1 -ReadRun 17IP-566ecbbc7250
pwsh -NoProfile -File Tests/VerifyStage18E.ps1
~~~

PowerShell 7・Debug、TestResults内の一時保存、模擬素材・固定台詞のみ。[試験コード](../Tests/GoalSaveChecks.cs)と[形式11の結果](../TestResults/18F-9c85ef3e5bd341569ace77f28dc1caff/summary.txt)。

- 形式11の連続・途中再開と形式10の連続を各65日実行。計5,734チェック、146回復元。形式11の両経営で挑戦履歴（終了11件）、進行中の目標、自己ベスト、実績5種と解除日、称号、直近・前期集計が一致。形式10とも来店経路、売上伝票、支出、残高、顧客状態が一致した。
- 朝、営業途中、終了後未精算、精算済み、翌朝から再開。並行挑戦、同日放棄と再選択、称号変更・解除、複数の下書きとの併用、再精算を確認した。ロック競合、古い世代・別インスタンス、無効な条件やID、破損した操作記録の拒否、主ファイル破損時のミラー復旧を確認した。
- [形式1～10の互換試験](../TestResults/18F-c117ceecfbc940c1b19e0d1a050b634c/summary.txt)、[第12-Iの22項目](../TestResults/12I-regression-aff02ef7ab0142f5978eda0273ee99e2/results.txt)、[既存の模擬形式10のコピーによる再保存一致](../TestResults/14D-eb32129758bd4d13afd4e1165c3fdf98/result.txt)、[18-Eの1,000日回帰](../TestResults/18E-01c9b4f4af6e46119aef847915d2fea8/summary.txt)を確認した。
- 実データ、実電源断、Unity Player操作は未実施。形式11の365日連続・毎朝再開の照合と1,000日の保存・復元性能は18-Iで確認する。
