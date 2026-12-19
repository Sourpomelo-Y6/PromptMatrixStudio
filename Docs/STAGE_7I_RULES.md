# 第7-I-2　交流切り替えと履歴の共通ルール

[第7-Iの計画](STAGE_7I_PLAN.md)に沿い、[第7-I-1の比較素材](STAGE_7I_BASELINE.md)を使って試作した。WPFとUnityが同じ [NormalPlaySessionV3.cs](../UnityGame/Assets/PromptMatrixGame/Runtime/NormalPlaySessionV3.cs) をコンパイルする。画面からの起動、パッケージの新版指定、永続化は未接続。現在の画面は従来どおり版1・版2を使う。

## 1接客の操作

担当・客・パッケージを固定してセッションを作る。開始時に交流一覧と初期交流、相性、初期乱数、上限（比較用5手、試作10手・20手）、初期体力を渡す。素材の存在判定は副作用のない関数とし、担当の宣言済みセルだけを対象にする。読込関数には交流ID、表示行動ID、反応ID、0始まりの訪問番号が渡る。

| 段階 | 操作 | 結果 |
| --- | --- | --- |
| Ready | TryPlay | 反応と素材を決定し、成功時だけ1手追加してUnreadへ。読込失敗なら同じ乱数・候補から再試行可能 |
| Ready | TryChoose | 有効な変更先があればChoosingInteractionへ。CheckSwitchで候補ごとの不可理由を取得 |
| ChoosingInteraction | TrySwitch | 交流IDと制限を再確認。切り替えを1手追加してUnreadへ |
| Ready | TryConfirmEnd | ConfirmingEndへ。ManualFeeEstimateで見込額を確認 |
| 選択・終了確認 | TryBack | 手数・乱数・履歴を変えずReadyへ |
| Unread | TryRead | 最終ページの読了後にReadyまたはFinishedへ。終了手も読了まで料金は未確定 |
| ConfirmingEnd | TryEnd | 0手取消または手動終了を確定。Finishedでは追加操作不可 |
| 保存競合時 | RequireReload | ReloadRequiredに固定。復元時は新たなセッションを使う |

ホストは画面を作った時点のCursorをボタンに保持する。クリック時に最新のCursorを取り直すと古い操作を区別できない。Cursorは交流ID・消費手数・操作世代を持ち、同一セッションの同一時点のものだけを受け付ける。選択を戻したときも世代は進む。これは保存ファイルの世代とは別に扱う。

## 切り替えによる変化

- 最初の行動を読了し、残り2手以上で、限定回復中でも切り替え直後でもない場合に許可する。同じ交流、未知の交流、現在の体力で使える基本行動がない交流は選べない。使える行動には6反応が必要。
- Historyには行動と切り替えを時系列で格納する。各項目に変更元・変更先、前後の状態があり、切り替えのActionはnull。切り替え時は連続行動と直前反応の補正を解除し、体力・各ゲージ・乱数・限定回復使用歴・特殊発動歴を維持する。素材は読み込まない。
- 例としてA→B→Aで各交流で同じ行動・同じ反応になった場合、候補はAの1件目、Bの1件目、Aの2件目。消費5手、実行行動3回になる。
- 版2の反応・採点を共用し、終了上限と按分に使う行動数を分けた。切り替えは上限に含め、反応・特殊点・手動終了の分子から除外する。手動終了額は基本料金×実行行動数÷開始時上限、自然終了は全額、0手取消は採点なし・0円。これは7-I-2時点の試作案。[第7-I-3](STAGE_7I_BALANCE.md)で標準10手・体力17を採用し、反応点を調整、ダウン・負担上限・拒否終了も按分対象にした。

## 検証記録

WPF DebugとUnity Development Playerをビルド後、リポジトリ直下のPowerShell 7で実行する。最初のコマンドが出力するI1フォルダーのIDを使う。

~~~powershell
pwsh -NoProfile -Sta -File Tests/VerifyStage7I1.ps1
$id=Read-Host 'I1- の後の12桁'
foreach($target in 'Source','Wpf','Unity','Player'){
    pwsh -NoProfile -File Tests/VerifyStage7I2.ps1 -Id $id -Target $target
    if($LASTEXITCODE){throw $target}
    pwsh -NoProfile -File Tests/VerifyNormalPlayRulesV2.ps1 -Target $target
    if($LASTEXITCODE){throw $target}
}
~~~

- TestResults/I1-bc5c40cf855e で既存5手を再確認。実Player営業のA・Bは各96点・700円・世代12。WPFの上限終了も63点・600円を維持。
- TestResults/I2-cb8116523c25 で[共通ルール試験](../Tests/VerifyStage7I2.ps1)をソース、WPF、Unity Editor、Playerの各DLL相当で実施し、それぞれ299検査に合格。同じ検査の繰り返しを含む。A→B→A、選択の取消、残り手数、素材不足、体力不足、読込失敗、連打、限定回復、同時発動前後、手動終了、10手・20手の上限を確認した。
- 同じ4対象で既存の版1相当2,048通り、版2の6,250通りと採点・料金境界等が合格。WPFに既存のNETSDK1138警告あり。新しい切り替え機能は共通ルール単体で検証した。画面と実ファイルの保存復元は7-I-4以降で検証する。
