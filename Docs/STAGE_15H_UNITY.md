# 第15-H　スタッフ育成のUnity画面

[第15-Aの基本計画](STAGE_15A_PLAN.md)に沿い、[形式8の保存・再開](STAGE_15F_SAVE.md)と[育成分析](STAGE_15G_ANALYSIS.md)をUnity画面に接続した。育成計算、給与、営業規則、保存形式は変更していない。

## 操作

1. 初期メンバーのカードで得意分野と初期能力を確認する。開店準備の勤務表には得意分野、接客力・手際・体力の順に「接・手・体」、疲労、勤務、手当を表示する。名前を押すと本人の詳細が開く。
2. 「育成・人員管理・雇用」からも詳細を開ける。緑のゲージは能力値、黄色は次の上昇までの進み具合。必要な残経験値は小数第2位まで切り上げて表示する。得意補正、経験値配分、直近7日の勤務・完了・獲得経験値も確認できる。「勤務履歴を見る」で従来の勤務実績へ切り替える。
3. 開店前に個人ごとにバランス・接客重視・手際重視・体力重視を選ぶ。選択時は勤務・設備の下書きと育成方針を同じ保存操作で確定する。開店してからの変更は翌朝までできない。
4. 「雇用候補へ」で能力、得意分野、雇用費を確認する。「雇用して再編成」で予約すると本人の育成方針を指定できる。予約と取消も勤務案に保存し、雇用は開店時に確定する。取り消した候補の育成方針は破棄する。
5. 閉店収支の「能力アップ」または「育成結果を見る」で当日の全員の結果を確認する。上昇点数が多い順に並べ、上昇者の行を黄色で強調する。獲得EXPは得意補正前の値。能力は翌朝から適用される。
6. 「育成分析へ」または期間分析の「育成」で、担当別・方針別と能力上昇・疲労休養を切り替える。7日と30日、営業日の型、当期と前期を選べる。前期が足りない場合は選択不可。形式1～7では育成操作と育成タブを表示しない。

## 開発用の確認手順

Unity 2021.3.45f2 で PromptMatrixGame.Editor.ProjectSetup.BuildDebug を実行し、リポジトリ直下から PowerShell 7 で以下を実行する。8-Dの模擬素材を TestResults 内で複製し、1人目と5人目は同じ仮画像を使用する。ビルドには作業開始前からの HeartDecoration と StorePlaque の変更も含む。

~~~powershell
pwsh -NoProfile -File Tests/VerifyStage15H.ps1
pwsh -NoProfile -File Tests/VerifyStage14H.ps1 -Sizes 1280x720
pwsh -NoProfile -File Tests/VerifyStage15F.ps1
pwsh -NoProfile -File Tests/VerifyStage15G.ps1
pwsh -NoProfile -File Tests/VerifyStage14F.ps1
~~~

[画面実装](../UnityGame/Assets/PromptMatrixGame/Runtime/GameScreen.Training.cs)・[操作試験](../UnityGame/Assets/PromptMatrixGame/Runtime/GameScreen.MultiVerification.cs)・[撮影スクリプト](../Tests/VerifyStage15H.ps1)

## 検証記録

- [形式8の保存試験](../TestResults/15F-7b66f9ad7dbc4323b12fbe01711f513d/summary.txt)は1,330項目、118回復元。勤務案と育成方針の同時保存をロックで失敗させ、どちらも反映されないことを確認した。勤務案にいない候補への設定も拒否した。
- [育成分析](../TestResults/15G-03f069dc46ac4eb9922000bbd4d719a5/summary.txt)は142,164項目、1,008期間。[旧保存](../TestResults/14F-d487c84207a748f4a6dc45cc9112581b/summary.txt)は1,346項目、117回復元。
- [形式7の実画面](../TestResults/14H-63ba3c7153fb/index.html)は1280×720で602項目。勤務表の育成ボタンと育成分析タブがないことを確認した。[14-Hの基準画像との比較](../TestResults/14H-63ba3c7153fb/comparison.csv)では18枚中11枚が完全一致。残り7枚の差は経営IDの表示範囲内だった。
- [形式8の実画面75枚](../TestResults/15H-ce05aa4d86ce/index.html) ／ [画像と一覧のZIP](../TestResults/15H-ce05aa4d86ce/Stage15H.zip)。1024×768、1280×720、1400×900、1600×900、1920×1080で各15画面。各解像度で初期選択・育成方針の指定後に再起動し、3日目に5人目を雇用、14日間営業し、15日目の育成状態と勤務履歴を確認した。各77＋351、計2,140項目。撮影時のボタン位置、PNG寸法、当期と前期の経験値合計、前期不足時の操作制限を検査した。30日表示の画像は14日分の記録で通常日に絞った例。全画像の文字の視認性を自動判定したものではない。実素材、実データ、初見試遊は未検証。
