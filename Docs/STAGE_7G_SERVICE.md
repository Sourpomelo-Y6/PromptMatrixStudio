# 第7-G-4　版2の1席営業

[段階別計画](STAGE_7G_PLAN.md)に沿って、Unityの[SingleSeatServiceV2](../UnityGame/Assets/PromptMatrixGame/Runtime/SingleSeatServiceV2.cs)に1席分の状態と確定明細を実装した。この段階ではメモリ内だけで動作する。版1の営業・保存経路は維持し、版2の通常画面は単独交流のままとする。後続の[7-G-5](STAGE_7G_SAVE.md)で形式3への保存を追加した。[7-G-6](STAGE_7G_SCREEN.md)で営業画面に接続した。

## 操作と確定地点

|操作|遷移|守る条件|
|---|---|---|
|受付|Waiting または Complete → Seating|版4・ルール版2の通常交流が対象。既存の Guests 順で客だけを提示し、末尾で先頭に戻す。受付時に次客位置を進める|
|見送り|Seating → Waiting|明細・売上なし。次回は次の客を提示する|
|配席|Seating → Serving|受付中の客に従業員と交流を指定する。開始成功時だけ接客IDを発行し席を占有する|
|行動|Playing → Result|既存の版2セッションが行動、抽選、素材読込を担当。失敗時は同じ入力を再試行できる|
|読了|Result → Playing または Finished|最終手も未読の間はServing。表示側から最終ページの読了を受けて初めて終了を精算待ちに反映する|
|手動終了|Playing → Finished|0手は取消待ち、1手以上は[按分料金](STAGE_7G_FEES.md)で精算待ち|
|精算・取消の確定|Checkout → Complete|現在の接客IDを照合し、明細を1件追加して席と画像を解放する。取消は完了件数に含めない|

営業と単独交流は別の DemoSession を使う。営業操作は表示時の Revision を渡し、遷移が成功するたびに更新する。同じ行動を選べる次の手や次の客でも古い入力を拒否する。Revision はメモリ上の操作識別用で、保存世代とは別に扱う。

精算待ちでは参加者・交流のIDと名前、相性、手数、終了理由、採点内訳と料金を固定する。確定まで席は使用中で、売上・完了件数は変えない。確定済みIDの再送は以前の明細を返す。未知のIDは受け付けない。累計は確定済みの明細から求める。

## Debug Playerでの検証

[検証スクリプト](../Tests/VerifyRule2Service.ps1)がTestResults内の模擬素材 hearts-full を複製し、プレイヤー役を先頭に並べる。画面ボタンを経由せず営業処理を直接呼ぶ。実際の画像読込を使い、失敗試験は複製先の画像フォルダーだけを一時的に退避する。

- 版2は TestResults/G4-186b38f307ed/report.json で35項目に合格。最初の客を見送り、次客の0手取消を確定。先頭に戻って相性一致、seed 387276917 の IMIMC で5手すべての未読・読了を確認した。画像欠落後に同じ初期乱数から再試行し、同時発動96点で700円。次客は1手の手動終了で80円。確定明細3件、完了2件、売上780円。
- 配席失敗、同じ操作の再送、古い接客ID、未知のID、未読中の手動終了と精算を確認した。別の営業で相性不一致、seed 1950 の DMMMI を実行し、初回拒否後の行動制限と再拒否時の満額精算を確認した。
- 版1は同じDebug Playerで TestResults/G1-560d10d5040e に再検証結果を出力。保存形式1・2の読込10地点でハッシュと更新日時が不変、継続8区間で保存内容が基準と一致した。

## 再現手順

UnityのBuildDebug後、リポジトリ直下でPowerShell 7を使う。RunIdは第7-Fの VerifyUnityRule2.ps1 が生成した UnityRule2-* の末尾。BaselineIdは[版1の固定基準](STAGE_7G_LEGACY_BASELINE.md)を使用する。

~~~powershell
pwsh -NoProfile -File Tests/VerifyRule2Service.ps1 -RunId 4367ed1cc0af4b13bb4b5ef4dc268973
pwsh -NoProfile -File Tests/VerifyLegacyServiceBaseline.ps1 -BaselineId 442a1430750d
~~~
