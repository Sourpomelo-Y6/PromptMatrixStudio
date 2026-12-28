# 第19-D　制作側の個性設定と素材連携

[第19-C](STAGE_19C_DESIGN.md)の 177fcf3 を基準に、WPFでの設定からUnityの素材読込までを実装した。版5を開いても接客判定はこの段階では従来通り。能力の発動と反応補正は19-E、営業保存形式12は19-Fで扱う。

## 設定と出力

1. 「キャラクター一覧」で従業員を選び、「特徴」の下の「個性」で性格を選択する。性格だけを変えても反応傾向や固有能力は変わらない。「おすすめを適用」で2項目をまとめて変更し、その後で個別に変更できる。
2. 「個性を保存値に戻す」で直近の保存値に戻る。「保存」は既存のキャラクター一覧全体を保存する。旧設定は標準・標準・なし。顧客やプレイヤーへの役割変更中は設定を隠し、生成・出力から除く。
3. 「性格の補足」は従業員のセリフと描写を生成する際に性格名とともに渡す。採用済み素材は書き換えない。補足の入力欄そのものは素材に収録しない。生成した文章は採用前に確認する。
4. 「データ出力」で独立文章、通常交流ルール版3、「個性を含めて版5で出力」を順に選び、交流全セルまたは全件を検査して出力する。個性が設定された状態で版1～4を出力する場合は、個性を省く確認欄を明示的に選択する。未設定なら従来通り出力できる。

版5は版4の独立文章・切替素材に加え、manifest.json の直下に personality_version 1、各従業員に personality_id・reaction_style_id・skill_id を収録する。rule_version は3。WPFとUnityは同じID検証を使用する。IDや役割が不正な場合はキャラクターIDと理由を示す。

## Debug検証

- WPF Debugビルド成功。対象フレームワーク net5.0-windows のサポート終了警告 NETSDK1138 あり。
- [制作側試験](../Tests/VerifyStage19D.ps1)で既存64件を含む88件に合格。WPFコントロールの選択、おすすめ、顧客での非表示、復元・再読込、旧形式の明示確認、模擬36セルの版5出力、補足の除外、プレビュー・デモを検査。出力先の personality.png は1400×950のWPFコントロール描画。
- [既存の素材試験](../Tests/VerifyDataExport.ps1)166件に合格。[文章生成試験](../Tests/VerifyEmployeeDialogue.ps1)でループバックの模擬LLMに性格名と補足を含むリクエストを送信し、従業員・相手・描写の回帰を確認。
- [検証用Player](../Tests/VerifyStage19DPlayer.ps1)はTestResults内の隔離プロジェクトにUnityランタイムを収録。Unity 2021.3.45f2 Windows Development Playerで版4・5の画像読込、デモ読込、ルール版3の初手を確認。未知能力、欠落性格、顧客への能力付与、未対応の個性版、誤ったルール版、未知の傾向、版4への個性混入の7例をWPF・Unityとも拒否した。実データ、実LLM、Unityの画面操作と撮影は対象外。個性表示の実機操作と撮影は19-Hで行う。

各スクリプトは新しいPowerShell 7プロセスで実行する。最後の引数には制作側試験で表示された一時ディレクトリの末尾名を指定する。

~~~powershell
dotnet build PromptMatrixStudio/PromptMatrixStudio.csproj -c Debug --no-restore
pwsh -NoProfile -File Tests/VerifyDataExport.ps1
pwsh -NoProfile -File Tests/VerifyEmployeeDialogue.ps1
pwsh -NoProfile -File Tests/VerifyStage19D.ps1
pwsh -NoProfile -File Tests/VerifyStage19DPlayer.ps1 -Fixture I43-7a8389a1e242
~~~
