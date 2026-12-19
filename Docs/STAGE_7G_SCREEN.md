# 第7-G-6　満足度・料金表示とUnityの1席営業

[版2の共通採点](STAGE_7G_SCORE.md)、[料金](STAGE_7G_FEES.md)、[形式3の途中保存](STAGE_7G_SAVE.md)を画面に接続した。

## 操作方法

- WPFのデモプレイでは行動選択中に手動終了時の参考料金と手数割合を確認できる。終了後は満足度、参考料金、基本・相性・反応・親密・高揚・負担・特殊・終了の内訳を表示する。単独交流のため売上には計上しない。
- Unityでルール版2の版4パッケージを読み込み、収録素材の確認から「通常交流へ」を選ぶ。「開始」は単独交流、「1席営業へ」は新規営業または同じmanifestの営業再開。単独交流でも終了後に満足度と参考料金が表示される。
- 営業では来客を迎えて好み・担当・交流を確認し、配席する。手動終了前はボタンに見込額が表示される。0手は取消。「店内へ戻る」では席の体力・手数・未読を確認でき、01番席から接客に戻れる。
- 結果は最終ページを読了してから次の手または精算に進む。アプリを終了しても同じパッケージで「1席営業へ」を選ぶと保存地点が開く。未読結果は最初のページから再表示する。精算待ちでは内訳・基本料金の扱い・今回料金・確定前後の売上を示す。
- 書込失敗は未確定のまま再試行できる。別の営業セッションが先に更新した場合は「保存済みの営業を読み直す」で保存済みの状態に戻る。

## 検証記録

|対象|確認結果|TestResults内の出力|
|---|---|---|
|WPF Debug|404項目合格。96点・700円、手動終了80円、取消0円を確認|WpfRule2-9d86a92d6cc24c72a70b144947e198cd|
|Unity Debug Player 1600×900|78項目、10枚|G6-390903a54a79|
|Unity Debug Player 1024×768|78項目、10枚|G6-b42ed6e243a0|
|版2単独交流 1600×900|WPFとPlayerで20交流・94手一致、14枚|UnityRule2-62e9e7a4b1c54394a45ebba926c10202|
|版1固定セーブ|読込10地点・継続8区間一致|G1-66fa5b3ef04b|

各解像度で4回に分けてPlayerを起動し、実際のCanvasのボタンを操作した。最初に書込失敗と競合を発生させ、先に保存された手を再読込。最終手の未読、精算待ち、取消待ちで順に再起動した。精算の書込失敗後も売上0円を維持し、再試行で700円を一度だけ計上。続いて取消0円と手動終了39点・80円を確定し、明細3件、完了2件、売上780円を確認した。

スクリーンショットは模擬パッケージを使ったDebug PlayerのカメラとCanvasからPNGに出力した。01 配席、02 保存失敗、03 行動選択、04 未読の店内、05 再開、06 精算待ち、07 精算完了、08 取消、09 手動終了、10 単独交流。以下はローカルの一時出力で、リポジトリには収録しない。

- [20枚のZIP](../TestResults/G6-390903a54a79/Stage7G6-DebugPlayer.zip)
- [再開した同時発動](../TestResults/G6-390903a54a79/05-resumed.png)・[精算待ち](../TestResults/G6-390903a54a79/06-checkout.png)・[手動終了](../TestResults/G6-b42ed6e243a0/09-manual.png)
- [WPFの参考料金](../TestResults/WpfRule2-9d86a92d6cc24c72a70b144947e198cd/score-fee.png)

## 再現手順

WPF DebugとUnityのBuildDebug後にPowerShell 7で実行する。RunIdは VerifyUnityRule2.ps1 の出力先 UnityRule2-* の末尾を使用する。

~~~powershell
pwsh -NoProfile -Sta -File Tests/VerifyWpfRule2.ps1 -Capture
pwsh -NoProfile -Sta -File Tests/VerifyUnityRule2.ps1 -Size 1600x900 -CompareWpf
$id = '4367ed1cc0af4b13bb4b5ef4dc268973'
foreach ($size in '1600x900','1024x768') {
    ./Tests/VerifyRule2ServiceScreen.ps1 -RunId $id -Size $size
}
./Tests/VerifyLegacyServiceBaseline.ps1 -BaselineId 442a1430750d
~~~
