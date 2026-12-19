# 第7-G-2　版2の満足度と試算照合

[採用仕様](NORMAL_PLAY_RULES_V2.md)の反応点と終了補正を[共通セッション](../UnityGame/Assets/PromptMatrixGame/Runtime/NormalPlaySessionV2.cs)に実装した。版1・料金・画面・保存処理は変更していない。

## 呼び出し条件

WPFとUnityの呼び出し側が最後まで読み終えた手数を管理し、NormalPlaySessionV2.TryScore(readTurns, out score) に渡す。履歴は未読の手も含むため、画面側で履歴件数を無条件に渡さない。結果の途中ページでは読了数を増やさない。手動終了は行動選択中に行う。

- 処理中、未終了、0手取消、読了数と確定手数の不一致では false と null を返す。完了した0点は true として区別する。
- 成功時は読み取り専用の NormalPlayScoreV2 に終了理由、基本、相性、反応合計、親密、高揚、負担、特殊、終了補正を保持する。Raw は符号込みの合計、Total は最後に一度だけ0～100に収めた値。履歴や乱数は更新しない。
- 特殊点は各手の SpecialCounts で判定する。最終手で同時発動が有効な場合のみ体力切れを−2とする。使用済みフラグや画像の代替先は採点に使わない。

## 固定例と境界

| 相性一致 IMIMC のseed | 検証結果 |
| ---: | --- |
| 387276917 | 同時発動。40＋5＋19＋8＋8＋0＋18−2＝96 |
| 601 | 同時発動に拒否が重なる。40＋5＋10＋7＋7−4＋0−3＝62 |
| 48 | 別手の発動で特殊点14、終了補正−3 |
| 1077 | つかむ単独で特殊点7 |
| 547 | 合計101を100に補正 |

相性不一致のIIII、seed 2732519868 はダウンで−12から0。全終了理由、限定回復後の再拒否、5手目の体力切れ、取消、未読、再採点も検査した。手動終了の負担29・30・33・34・50・69・70・71・80は検証専用の状態を使い、負担点と終了補正を別々に確認した。

## 試算照合と再現

[第7-F-7](STAGE_7F_BALANCE.md)の再生検査に[各交流の得点比較](../Tests/NormalPlayBalance7F.cs)を追加。第7-Dの試算器と既存CSVは変更していない。TunedLimited の7方針×相性2条件で各1万・10万交流を実行し、延べ154万交流・7,363,097手で状態、終了理由、8項目の点数、Raw、Total が一致した。各1万は各10万の先頭と重複する。第7-Dの14行と第7-Fの3つのCSVも一致。出力先は TestResults/Balance7F-56efa2760b7441608c2d5e1cc18d36f5。

WPF DebugとUnityのBuildDebugを実行後、PowerShell 7で以下を実行。共通ソースと3種類のDLLで採点検査、版1互換、特殊なし2,048通り・あり6,250通りの行動計画の検査に合格。大量試算は共通ソースで実施した。素材はメモリ上の模擬候補のみ。

~~~powershell
foreach ($target in 'Source','Wpf','Unity','Player') {
    pwsh -NoProfile -File Tests/VerifyNormalPlayRulesV2.ps1 -Target $target
    if ($LASTEXITCODE) { throw $target }
}
pwsh -NoProfile -File Tests/VerifyNormalPlayBalance7F.ps1
~~~
