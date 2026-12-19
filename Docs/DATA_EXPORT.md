# データ出力

第5-D-2段階以降、制作中は画像と従業員のセリフを別々に採用できる。版1～4の出力では対象セルごとに両方の採用が必要になる。片方だけのセルは採用済み件数に含めず、検査で不足している素材を示す。各版の描写・相手のセリフなどの条件は従来通り。

PromptMatrixStudioの「データ出力」タブでは、選択セルの部分出力（版1）、通常交流の部分出力（版2）、交流全セル出力・全件出力（版3または版4）を選べる。WPFとUnityで、版1の固定反応と版2～4の通常交流を再生できる。

## 版4の独立したセリフ・語りの出力

1. 「交流Matrix」で従業員と交流を選ぶ。各有効セルで画像1枚と従業員のセリフ1案または3案を採用する。お客・プレイヤーのセリフ、地の文、描写文は必要な分だけ各タブで採用する。候補欄だけを編集した場合は採用し直す。
2. 「データ出力」で出力先を指定し、「全セル・全件出力の形式」の「版4で出力する」をオンにする。起動時は版3。画面上部の選択セル出力（版1）と通常交流出力（版2）には影響しない。
   - ルール版2を使うときだけ「通常交流ルール版2を指定する」をオンにする。版4のチェックを外すとルール版2の指定も解除される。再度版4を選ぶときは必要に応じて指定し直す。
3. 「全有効セルを検査」または「全件の不足を検査」で必須素材と任意素材の未採用件数を確認する。相手のセリフは相手の人数×交流ごとの有効セル数で数える。語りは従業員のセルごとに前後を別々に数える。任意素材が0件でも出力できる。通常交流の開始には役割を指定した相手が必要になる。
4. 「この交流をすべて出力」は選択した従業員1人・交流1種類を `interaction-v4-日時-ID` に、「全件出力」は全従業員・全交流を `all-v4-日時-ID` に出力する。`manifest.json` と `images` をフォルダーごと移動できる。出力時に画像とデータを再検査し、一時フォルダーから読み戻してから公開する。

**ルール版2の対応範囲（第7-F）**　[WPFのデモプレイ](DEMO_PLAY.md)と[Unityの単独交流](STAGE_7F_UNITY.md)で基本4行動と特殊発動を使える。体力8・最大5手。「心をつかむ」は6反応の収録が必要。「心を開く」「同時発動」の専用行動が未収録なら元の行動の素材を表示する。1席営業にはルール版2をオフにして出力する。

WPFとUnityの「収録素材の確認」とルール版1の単独通常交流は版4にも対応。相手の人物を選ぶと登録済みの役割が適用される。相手のセリフ、発言前の描写、従業員のセリフ、発言後の描写の順に表示し、未収録の項目は見出しごと省く。各セルの表示成功回数に応じて、1案は固定、3案は順に循環する。[Unityでの操作手順](UNITY_FIRST_PLAY.md#版4の収録素材と単独通常交流)

### manifest.json の版4契約

`schema_version` は4、`default_language` は `ja`。収録範囲は版3と同じ `interaction` または `all`。人物・交流・行動・反応はIDで照合する。無効な行動、未採用の文章、参考文設定、生成履歴、旧形式の任意文章は収録しない。

| 項目 | 収録内容 |
|---|---|
| `rule_version` | 既定は省略。省略・整数0はルール版1。明示指定した整数2は[ルール版2](NORMAL_PLAY_RULES_V2.md)。版4では明示値1、未知の版、文字列、小数、null、重複指定を拒否する。 |
| `characters` | 従業員は `character_type=employee`。相手は `character_type=customer_or_player` と `partner_role=customer` または `player`。役割未設定の旧人物は除外し、収録対象の採用文がその人物を参照していれば出力を止める。 |
| `scenes` | 従業員の `character_id`、`interaction_type_id`、`action_id`、`reaction_id` ごとに1行。`variants` は1案または3案で、各案は `id`、同一の相対画像パス `image`、`dialogue.ja` を持つ。画像はセルごとに1ファイル。 |
| `partner_dialogues` | 相手の `character_id` と交流・行動・反応の4つのIDごとに1行。従業員を替えても共有する。 |
| `narrations` | 従業員セルの4つのIDと `position` ごとに1行。`before` が発言直前の地の文、`after` が発言直後の描写文。 |

後者2一覧は必須の配列。採用がなければ空配列にし、未採用の行は作らない。各行の `lines` は採用順に `{"ja":"本文"}` を1件または3件持つ。案数は各素材で独立する。未登録の人物、役割不一致、範囲外のセル、重複キー、空欄や同一本文の重複を拒否する。検証は `Tests/VerifyIndependentExport.ps1` で行う。

## 版1の選択セル出力

1. キャラクター一覧と交流一覧で対象を選び、交流Matrixでセルを選択する。
2. 生成画像一覧で画像と文章を採用する。出力は採用時に保存した文章を使う。「従業員のセリフ」で後から変更した発言を出力するには、画像と再採用する。描写文だけを補う場合は「データ出力」の「旧版の描写文を編集」で再採用する。版1は先頭案、版2・3は収録する全案の描写文が必要。
3. データ出力タブで採用画像と文章を確認し、出力先フォルダーを入力するか「参照…」で選択する。
4. 「不足を検査・画像を再読込」で検査し、「選択セルを出力」を押す。出力時も再検査するため、検査後に画像が消えていた場合は出力しない。
5. 指定先の新しい `cell-yyyyMMdd-HHmmss-ID` フォルダーに `manifest.json` と `images/image.png` が作成される。画面下に完成したフォルダーのパスを表示する。このフォルダー全体を移動・配布する。

出力ごとに新規フォルダーを作り、以前の出力は上書きしない。一時フォルダーに書き込んでパッケージ単独での読込検査を行い、成功後に完成フォルダー名へ変更する。失敗時は今回の一時フォルダーだけを削除し、既存の出力を保持する。制作データへの変更やComfyUIへの送信は行わない。

## 版1のJSON契約

版1は**既定言語ja・部分出力1セル・採用1組**を扱う。セルの識別に、従業員・交流・行動・反応の4つのIDを使う。

| 項目 | 内容 |
|---|---|
| `schema_version` / `default_language` | 必須。現在は `1` / `ja`。 |
| `scope.mode` / `scope.cells` | `partial` と収録する1セルの4つのID。未収録セルには素材があると見なさない。 |
| `features` | 登録済みの全特徴の `feature_id`, `name`。画像用プロンプトは収録しない。 |
| `characters` | 登録済みの全キャラクターの `character_id`, `name`, `character_type`, `feature_ids`, `preferred_feature_ids`。2つの役割の参加者選択に使える定義を渡す。 |
| `interaction_types` | 選択した交流の `interaction_type_id`, `name`, 有効な `actions` と全 `reactions`。各行動・反応は `id`, `name`。 |
| `scenes` | 収録セルの `character_id`, `interaction_type_id`, `action_id`, `reaction_id` と `variants`。 |
| `variants` | 採用1組。`id` は採用した候補ID、`image` は `images/image.png`、`dialogue.ja` と `narration.ja` は採用時の日本語文章。 |

キャラクターの種類は `employee` または `customer_or_player`。素材検索は従業員等の制作対象キャラクターのIDと交流・行動・反応IDを使う。参加者の定義を含むことと、そのキャラクターの全素材を収録することは別であり、収録素材は常に `scope.cells` に限られる。作品ID・ゲームの反応判定・終了条件・成長などのルールは未収録で、このパッケージだけで通常プレイを開始する段階ではない。

manifestはUTF-8。画像パスはmanifestがあるフォルダーを基準とする相対パス。採用画像をPNGとしてコピーするため、制作フォルダーや生成先の絶対パスに依存しない。生成プロンプト・ワークフロー・seed・サーバーURL・非採用候補・未採用の文章パターンは収録しない。

## 検査と読込

選択と保存対象の4つのID、採用候補の完了状態と所属セル、採用画像の存在・デコード、採用文章の不足を検査する。登録済みのキャラクター・特徴・交流・行動・反応のID重複、未登録特徴への参照、不正なキャラクター種類も検査する。問題は対象のキャラクター名・交流名・セル名とともに画面に表示する。

`GamePackageStorage.Load(パッケージフォルダー)` は制作データを参照せずmanifestと画像を検査する共通読込処理。版・言語・収録範囲・ID参照・文章・相対画像パス・画像実体を確認する。絶対パス、親への遡及、パッケージ内の画像経路にあるリンクは受け付けない。読込結果の `Scenes` から4つのIDで検索し、同じ `Variants` 要素の画像と文章を表示する。

Debugビルド後、WindowsのPowerShell 7で最小の読込確認ができる。DLL参照の基準はリポジトリのルート。

```powershell
Add-Type -AssemblyName PresentationFramework
Add-Type -Path ./PromptMatrixStudio/bin/Debug/net5.0-windows/PromptMatrixStudio.dll
$folder = 'C:/作品/cell-出力したフォルダー'
$package = [PromptMatrixStudio.Services.GamePackageStorage]::Load($folder)
$scene = $package.Scenes[0] # 収録された4つのIDのセル
$variant = $scene.Variants[0]
$variant.Dialogue['ja']
$variant.Narration['ja']
$image = [PromptMatrixStudio.Services.GamePackageStorage]::ResolveImage($folder, $variant.Image)
[PromptMatrixStudio.Services.GamePackageStorage]::ReadImage($image)
```

Unityでも同じmanifestと相対パス契約に従う。[Unityの最小プレイ](UNITY_FIRST_PLAY.md)を参照。

## 再現可能な検証

```powershell
dotnet build PromptMatrixStudio.sln -c Debug --no-restore
pwsh -NoProfile -Sta -File Tests/VerifyDataExport.ps1
```

検証は `TestResults/Export-ID` の一時データで行い、実ユーザーの制作データを変更しない。採用した候補だけの収録、編集前の採用文章、役割・特徴・好み、再読込、出力先を移動した後の画像と日本語文、各種不足と不正参照、再出力時の既存データ保持、出力失敗時の一時フォルダー除去を確認する。ライト・ダークの画面もオフスクリーンで描画する。結果JSONと画面PNGは同じ検証フォルダーへ保存され、Git管理対象外。フォルダー選択ダイアログの手動操作とUnityでの読込は、この自動検証には含まない。

## 版2の複数セル出力と読込

1. 従業員と交流を選び、データ出力タブの「通常交流の複数セル出力（版2）」で出力する行動を選ぶ。
2. 「対象セルと不足を確認」で、各行動の「通常」「戸惑い」の出力可否を確認する。未採用・画像欠落・文章不足はセルごとに表示する。交流側で選んだ行動を有効にする必要がある。
3. 出力先を指定し、「通常交流を出力」を押す。選んだ行動が1つなら2セル、両方なら4セルを出力する。採用時の文章と候補IDを保持し、画像はセルごとに別のPNGとして同梱する。
4. 完了後に表示される `normal-play-日時-ID` フォルダー全体を移動・配布する。必要な素材が不足していれば公開前に中止し、以前の出力はそのまま使える。


版2は部分収録のまま、同じ従業員・交流の1〜4セルを扱う。トップレベルに `schema_version: 2` と `rule_version: 1` を指定する。既定言語は `ja`。参加者の定義には客や素材未収録の従業員も含められる。各セルは採用画像1枚と、従業員のセリフ・描写文を1案または3案持つ。3案を使う場合は「生成画像一覧」で「選択画像と文章3案を採用」を押してから、版2で出力する。通常交流中に同じ行動・反応が出るたびに、同じ画像で次の文章案を表示する。

ルール版1が指定する行動は `match_partner` と `move_intensely`、反応は `normal` と `confused`。基本重み、補正、消費量、終了条件、乱数の計算はルール版に紐づけ、manifestでの上書き項目は設けない。[通常交流の判定表](NORMAL_PLAY.md) に各値を記載している。

`scope.cells` と `scenes` にそれぞれ従業員・交流・行動・反応の4つのIDを記載する。配列順は自由で、4つのIDの組は各配列内で一意とし、両方の集合を一致させる。各IDは登録済みの定義を参照する。画像はパッケージ内の相対パスから読み、ディレクトリの逸脱とリンクを拒否する。必要なセルが収録範囲と素材一覧の両方にない場合は部分収録として読める。将来の通常デモでは、不足セルを必要とする行動を無効にする。

次は2セルだけ収録する最小例。実ファイルでは指定した2つのPNGを同梱する。

```json
{
  "schema_version": 2,
  "rule_version": 1,
  "default_language": "ja",
  "features": [],
  "characters": [
    {"character_id":"staff","name":"お茶係","character_type":"employee","feature_ids":[],"preferred_feature_ids":[]},
    {"character_id":"guest","name":"お客","character_type":"customer_or_player","feature_ids":[],"preferred_feature_ids":[]}
  ],
  "interaction_types": [{
    "interaction_type_id":"tea","name":"お茶を注ぐ",
    "actions":[{"id":"match_partner","name":"相手に合わせる"}],
    "reactions":[{"id":"normal","name":"通常"},{"id":"confused","name":"戸惑い"}]
  }],
  "scope": {"mode":"partial","cells":[
    {"character_id":"staff","interaction_type_id":"tea","action_id":"match_partner","reaction_id":"normal"},
    {"character_id":"staff","interaction_type_id":"tea","action_id":"match_partner","reaction_id":"confused"}
  ]},
  "scenes": [
    {"character_id":"staff","interaction_type_id":"tea","action_id":"match_partner","reaction_id":"normal",
     "variants":[{"id":"candidate-a","image":"images/normal.png","dialogue":{"ja":"どうぞ。"},"narration":{"ja":"お茶を注いだ。"}}]},
    {"character_id":"staff","interaction_type_id":"tea","action_id":"match_partner","reaction_id":"confused",
     "variants":[{"id":"candidate-b","image":"images/confused.png","dialogue":{"ja":"このくらいですか？"},"narration":{"ja":"注ぎ口を止めた。"}}]}
  ]
}
```

版2はWPFのデータ出力タブから作成でき、WPFとUnityの読込処理で扱う。固定反応デモには版1を使用する。次のコマンドはWPFのDebugビルドを使い、Unity Editorと同じ一時パッケージを検証する。`-UnityPath` でUnity 2021.3.45f2の場所を指定できる。WPFが採用・出力した4セルを元素材のフォルダーから切り離して移動し、両環境で読み直す。4セルと順序変更の照合では候補ID、日本語のセリフ・描写文、画像のSHA-256を比較する。版1、部分収録、重複、収録宣言との不一致、未定義の行動、未対応の版、パスの逸脱も試す。

```powershell
pwsh -NoProfile -Sta -File Tests/VerifyPackageReaders.ps1
```

## 版3の交流全セル出力

1. 従業員と交流を選び、「データ出力」タブで出力先を指定する。
2. 「全有効セルを検査」で対象数と不足を確認する。「この交流をすべて出力」を押したときも再検査する。
3. 全セルが揃うと、`interaction-yyyyMMdd-HHmmss-ID` フォルダーに `manifest.json` と各セルのPNGが作成される。出力先で一時パッケージを読み戻し、検査に通った場合に完成フォルダー名へ変更する。

| 項目 | 版3の契約 |
|---|---|
| `schema_version` / `default_language` | `3` / `ja`。 |
| `scope.mode` / `scope.cells` | `interaction`。従業員1人・交流1種類の、有効な行動と登録された反応の全組み合わせを記載する。`scenes` と4つのIDの集合が一致し、重複がないこと。 |
| `features` / `characters` / `interaction_types` | 版1・版2と同じ定義。`interaction_types` は選択した交流1種類で、`actions` は有効な行動のみ、`reactions` は定義済みの6種類すべて。 |
| `variants` | 採用順に1案または3案。先頭の `id` は採用画像の候補ID、残りは採用文章案のID。同じセルの全案が同じPNGを参照する。 |
| `dialogue.ja` / `narration.ja` | 各案で従業員のセリフと描写文が必須。 |
| `customer_dialogue.ja` / `player_dialogue.ja` / `pre_dialogue_narration.ja` | 各案で任意。空欄は項目ごと省略する。客役とプレイヤー役のセリフを別々に保存する。再生側は相手役に応じたセリフ、地の文、従業員のセリフ、描写文の順に、収録された項目を表示する。 |
| `rule_version` | 現在の版3出力では省略する。通常交流への接続は[版3通常交流の共通仕様](NORMAL_PLAY_V3.md)を参照。 |

版3は制作ツールが公開前に読み戻して検証する。WPFでは「収録素材の確認」と「デモプレイ」の両方で開ける。自動検証では、版3を元素材のない場所に移動して収録セルと画像・文章を読み戻し、不足や範囲の不一致で公開が止まることを確認する。

## 版3の全件出力

1. データ出力タブで出力先を指定し、「全件の不足を検査」を押す。対象は、登録済みのすべての従業員と交流の組み合わせ。各交流の有効な行動と6種類の反応を検査する。
2. 不足一覧には従業員・交流・行動・反応・理由が表示される。「セルを開く」で該当セルを交流Matrixに表示できる。
3. 「全件出力」で再検査する。不足がある場合は出力を中止する。全セルが揃えば、パッケージを一時フォルダーに書き出して読み戻し、検査に通ったものを `all-yyyyMMdd-HHmmss-ID` として確定する。

`scope.mode` は `all`。`interaction_types` には全交流の定義を記載する。各交流の `actions` は有効な行動のみ、`reactions` は定義済みの6種類すべて。`characters` の `employee` と全交流の有効セルの組み合わせが、`scope.cells` と `scenes` の両方に一意に存在することを検査する。客・プレイヤーは参加者の定義として収録する。画像、文章、ルール版の扱いは交流全セル出力と同じ。

## WPFで版3の収録素材を確認する

1. 「収録素材の確認」タブで、交流全セル出力または全件出力の `manifest.json` を開く。出力フォルダーを移動した場合は移動先のファイルを選ぶ。
2. 従業員・交流・行動・反応を選ぶ。従業員の選択肢には素材が収録された人が表示される。選択したセルの画像と、採用順の1案目を表示する。
3. 「文章案」と「相手役」を切り替える。客またはプレイヤーのセリフ、地の文、従業員のセリフ、描写文の順に表示し、空欄は飛ばす。同じセルの文章案は採用画像を共有する。

読込後に画像が見つからなくなった場合は、該当セルと理由を表示する。画像を復旧してから再読込できる。版1・版2は「デモプレイ」タブで開く。Unityでも同じ版3パッケージの収録素材を確認し、通常交流へ進める。[Unityでの操作手順](UNITY_FIRST_PLAY.md#版3の通常交流を始める)
