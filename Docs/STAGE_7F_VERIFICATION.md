# 第7-F-1～7-F-7　素材照合と共通判定の検証

[採用仕様](NORMAL_PLAY_RULES_V2.md)で第7-Dの試算器と[共通セッション](../UnityGame/Assets/PromptMatrixGame/Runtime/NormalPlaySessionV2.cs)を照合した。以下の素材方針は[第7-F計画](STAGE_7F_PLAN.md)の実装上の判断。[画面設計](STAGE_7F_DESIGN.md)に沿ってWPFと[Unityの単独交流](STAGE_7F_UNITY.md)に接続済み。

## 7-F-1　制作セルと版4

InteractionType、InteractionReaction、DataExportModel、GamePackageStorage、UnityのPackageReader、両側のNormalPlayPackageとPackageSceneTextをコード上で確認。担当者1人・交流1種あたり、全行動を有効にすると8×6＝48セル。出力対象は有効な行動のセル。担当者・交流・行動・反応のIDでシーンを特定する。制作順は normal / favorable / eager / refuse / confused / down。抽選順は confused と refuse が逆なので列番号で結合しない。

|制作行動ID|セル数|版2での用途・不足時の扱い|
|---|---:|---|
|start|6|開始用。手の抽選には使わない|
|move_directly / match_partner / move_intensely / feint_stop|24|各行動に6反応が必要。1行動以上あれば開始可能|
|capture_heart|6|通常反応と同じIDのセル。宣言または1セルでも欠けたらCのみ不可|
|open_heart|6|同じ反応IDの専用セル。未収録なら元の基本行動のセルに成立表示を追加|
|capture_and_open|6|同じ反応IDの専用セル。未収録ならCのセルに同時成立表示を追加|

拒否時は元の行動（Cを含む）の refuse を優先。特殊結果を履歴に残し、評価対象から除外する。専用行動の全収録は18セル。基本24セルだけでも開く抽選は行う。Cはダウンが抽選されない場合も6セルを要求し、基本行動と検査単位を揃える。

版4では画像と担当者台詞は同一候補。相手台詞は相手ID別、前後の描写は担当者ID・位置別。セル内で最長の候補数を周期にし、各系列はその中で個別に循環する。表示するセルを先に決め、そのセル単位で全系列を選ぶ。候補位置は実際に表示したセルの確定回数で進める。未収録の代替と、収録済み素材の破損を区別し、読込失敗時は進めない。部分収録の検証は以下を参照。

## 採用値での再試算

相性一致、初期seed 387276917、IMIMC。M連続時の減衰あり、Iの基本負担は15。数値は各手の更新後。

|手|反応|体力|親密|高揚|負担|通常抽選後seed|開く抽選値|確定seed|
|---|---|---:|---:|---:|---:|---:|---:|---:|
|I|favorable|6|15|30|10|1482717008|対象外|1482717008|
|M|favorable|5|45|35|0|3484344943|対象外|3484344943|
|I|eager|3|50|80|15|2472520962|対象外|2472520962|
|M|favorable|2|80|85|0|3161163897|97 失敗|4195751812|
|C|normal|0|80|85|0|147897619|31 成功|1362698070|

5手目で同時発動1件を記録して体力切れ。4手目の追加抽選が5手目の通常抽選位置を変える。採点は7-G。

|相性|seed|入力|期待結果|
|---|---:|---|---|
|一致|48|IMIMC|4手目37で開く。5手目はC単独、体力切れ|
|一致|1077|IMIMC|5手目C単独、親密55、体力切れ|
|不一致|1077|IMIMC|4手目終了時に高揚60。C不可、残体力2|
|不一致|387276917|IMIMC|5手目Cと拒否が重複。評価対象外、体力切れ|

## 7-F-2　Debug検証

対象リポジトリ直下で実行。素材はメモリ上の模擬候補のみ。実データ・外部LLMは使用しない。

~~~powershell
dotnet build PromptMatrixStudio/PromptMatrixStudio.csproj -c Debug --no-restore
pwsh -NoProfile -File Tests/VerifyNormalPlayRulesV2.ps1
pwsh -NoProfile -File Tests/VerifyNormalPlayRulesV2.ps1 -Target Wpf
~~~

共通ソースとWPF Debug DLLで合格。各対象でseed 1077、相性2条件、従来の4行動×5手の2,048列と特殊あり5行動×5手の6,250列を照合。実行不能時の理由・状態維持、候補、通常・追加抽選、終了理由を確認。版1の固定例、閾値、拒否競合、限定回復、手動終了、取消、二重入力、C素材不足、同時発動時の読込失敗と再試行も確認した。

共通判定は既定で特殊あり。既存のWPF・Unityのパッケージ経由では画面連携まで enableSpecials を false にして[第7-E](STAGE_7E_VERIFICATION.md)の乱数列を維持する。Unity Playerと実画面は今回未検証。

## 7-F-3　版4の出力と候補選択

既存の版4の形式を維持し、ルール版2の出力検査に特殊3種の出力可能セル数を追加。行動単位で未収録にできる。宣言済み行動に欠けたセルがある場合は従来どおりパッケージの読込を拒否する。

両側の NormalPlayPackage.StartV2 は既定で特殊あり。共通セッションが通常反応を確定した後に表示する素材を選ぶ。履歴の ActionId は入力行動、SpecialId は成立結果、AssetActionId は表示したセルの行動ID、AssetVisit はそのセルの確定済み表示回数（初回0）。Asset には候補ID・画像パス・担当者のセリフ・相手のセリフ・発言前後の描写を保持する。拒否の優先表示には SpecialCounts を使用する。

### 両側で照合したケース

[制作・WPF側](../Tests/VerifySpecialExport.ps1)で実際の版4出力を一時フォルダーへ移動し、[Unity Editor側](../UnityGame/Assets/PromptMatrixGame/Runtime/Verification.PackagePreview.cs)で同じパッケージを読み込んだ。相性は読込後にメモリ上で一致に設定した。14交流68手で素材セル、候補位置、候補ID、画像ファイル名、各文章、特殊結果、確定seedが一致した。

|構成|セル数|交流数|確定手数|
|---|---:|---:|---:|
|全8行動|48|5|25|
|基本＋C|30|5|25|
|基本＋開く|30|2|9|
|基本のみ|24|2|9|

- seed 0、MMMMM。3～5手目はすべて好意的。4手目を専用セルで表示すると5手目のMは2案目。代替表示なら3案目。相手台詞・前描写は1案、担当者台詞・後描写は3案で確認。
- seed 48、IMIMC。4手目の開くを専用またはMで表示。C未収録時は5手目を拒否して状態を維持。
- Cありでは IMIMC をさらに3条件で確認。1077はC単独、387276917は同時成立、601は同時成立と拒否が重なるためCの拒否素材。全収録の387276917では専用画像の破損で確定せず、復旧後に同じ候補で成功。

### 再検証

~~~powershell
dotnet build PromptMatrixStudio/PromptMatrixStudio.csproj -c Debug --no-restore
pwsh -NoProfile -STA -File Tests/VerifyPackageReaders.ps1
pwsh -NoProfile -STA -File Tests/VerifyWpfRule2.ps1
pwsh -NoProfile -File Tests/VerifyNormalPlayRulesV2.ps1 -Target Wpf
pwsh -NoProfile -File Tests/VerifyNormalPlayRulesV2.ps1 -Target Unity
~~~

今回は VerifyPackageReaders の一時データ生成（-FixtureOnly）と同スクリプトの Unity Editor バッチ検証を分けて実行。Unityログで PROMPT_MATRIX_HEART_ASSETS_OK: 68 を確認。既存の読込12ケース、独立文章80プレビュー・3手、WPF画面243項目、WPF・Unity両DLLでの各2,048列＋6,250列も合格。

## 7-F-5　WPFデモプレイ

[操作方法](DEMO_PLAY.md)・[実ボタン試験](../Tests/VerifyWpfRule2.ps1)。版4・ルール版2のデモプレイで特殊を有効化。基本4行動とCは別に表示する。選択中は金色のC、同時発動を狙えるときはピンクの枠を追加。結果中は元の反応と確定差分を表示し、読了後に終了理由を出す。演出はWPFの図形・文字と短いフェードで表現した。

|相性一致 IMIMC のseed|確認した結果|一時画像名|
|---|---|---|
|387276917|4手目の抽選失敗、C選択可能、専用画像破損後の再試行、同時発動|heart-choice.png、heart-387276917-C.png|
|48|4手目で開く。負担度15→0。5手目はC単独|heart-48-M.png、heart-48-C.png|
|1077|開く未発動のままC単独|heart-1077-C.png|
|601|同時成立＋拒否。演出なし、履歴で評価対象外|heart-601-C.png|

~~~powershell
dotnet build PromptMatrixStudio/PromptMatrixStudio.csproj -c Debug --no-restore
pwsh -NoProfile -STA -File Tests/VerifyWpfRule2.ps1 -Capture
pwsh -NoProfile -File Tests/VerifyNormalPlayRulesV2.ps1 -Target Wpf
pwsh -NoProfile -STA -File Tests/VerifyPackageReaders.ps1 -FixtureOnly
~~~

- WPF 400項目合格。実際のタブを画面外に配置してボタンを操作。画像付き履歴、拡大、ページ送り、連続入力の防止、再プレイを確認。従来の固定例は通常抽選直後のseedで照合し、MMFIM最終手は追加抽選90、確定seed 3893007059も検査。
- TestResults内の一時パッケージに同じ制作サンプル画像と模擬文章を設定。1024×768で拒否、1280×720で選択・同時、1400×900で別々の成立、1600×900でC単独、1920×1080で履歴を描画した。各サイズで異なる場面を確認したもので、全組み合わせの検証ではない。
- WPF Debug DLLの従来2,048列と特殊あり6,250列、版1の通常交流・素材失敗時の復旧、従来タブ18項目、独立文章出力が合格。ビルド時に既存のNETSDK1138警告あり。
- 第7-F-5時点ではUnity画面の特殊を無効にしていた。第7-F-6で追加抽選後の乱数列を再照合した。

## 7-F-6　Unity Debug Player

[実画面と操作手順](STAGE_7F_UNITY.md)。Unity 2021.3.45f2 の ProjectSetup.BuildDebug で作成した Development Build（Windows 64bit）を使用。既存のWPF Debug DLLと、同じ一時パッケージを読み込むPlayerで比較した。

- 1024×768、1280×720、1400×900、1600×900、1920×1080でそれぞれ20交流94手が一致。各解像度で同じ入力を使用。従来の16交流74手に、相性一致の IMIMC 4交流20手を追加した。行動、通常反応、通常抽選の値と直後のseed、追加抽選値、最終seed、特殊結果、評価対象、使用済み状態、各数値と差分、限定回復、終了理由、表示セルと候補位置、候補ID、文章を照合した。
- Playerのボタンで二重入力、素材不足、限定回復、ページ送り、拡大、履歴、拒否優先、読了後の終了、再プレイを検査。各14枚、計70枚のPNGで寸法と空画像でないことを検査。代表8枚を生成イメージとは別の Stage7FImages/Unity に原寸保存。検証はボタンをプログラムから操作しており、実時間のアニメーションの滑らかさは測定していない。
- PlayerのDLLで版1互換性、境界値、失敗時の再試行、従来2,048列と特殊あり6,250列が合格。営業保存を含む[第7-F-8の総合回帰](STAGE_7F_REGRESSION.md)も完了した。

### 再現手順

プロジェクト直下でWPFのDebugビルドとUnityのDebug Player作成後、以下を実行する。画像と比較用のTSVは実行ごとの TestResults/UnityRule2-* に出力される。

~~~powershell
pwsh -NoProfile -File Tests/VerifyNormalPlayRulesV2.ps1 -Target Player
foreach ($size in '1024x768','1280x720','1400x900','1600x900','1920x1080') {
    pwsh -NoProfile -STA -File Tests/VerifyUnityRule2.ps1 -CompareWpf -Size $size
}
~~~

## 7-F-7　大量試算

[7方針・相性2条件の結果と再現手順](STAGE_7F_BALANCE.md)。各1万交流で第7-Dの限定回復案と全14条件が一致。各10万交流で相性一致の特殊狙いは同時成立4.794%、拒否を除くと4.786%。現行値の変更なし。
