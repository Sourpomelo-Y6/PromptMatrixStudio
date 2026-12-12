# 通常交流の試遊用素材

「相手に合わせる」の通常と戸惑いには、既存の[制作サンプル B・C](../MossThreeReactions/README.md)を使用する。「激しく動かす」はその2枚を参照画像として、組み込みの画像生成ツールで次の2枚を別々に生成した。短髪、青緑の服、木製カウンターを引き継ぎ、背景は両方ともCに近い青灰色の壁に揃えた。元のBは背景の棚と看板が残る。

| セル | 素材 | 見分ける箇所 |
| --- | --- | --- |
| 激しく動かす・通常 | [通常の画像](move-intensely-normal.png) | 開いた手を上げて動きについていく |
| 激しく動かす・戸惑い | [戸惑いの画像](move-intensely-confused.png) | 途中で曲がった指と戸惑った表情 |

[セリフと描写文](scenes.json)も試遊用に用意した。

## 再出力と試遊

WPFをDebugでビルドしてから実行する。試遊用素材を一時的な制作データに登録し、WPFの採用・通常交流出力の処理を通す。出力先を移動して元素材から切り離したあと、WPFとUnityの各画面で検証する。結果は `TestResults/UnityVerification-*` に保存する。

```powershell
pwsh -NoProfile -Sta -File Tests/VerifyUnityGame.ps1 -PlaytestMaterials
```

Unityが既定の場所にない場合は `-UnityPath` で実行ファイルを指定する。

## 生成プロンプト

通常

> Use case illustration-story. Create a new square game illustration for the faster hand-mirroring action in this series. Use the supplied existing B and C images as identity, line art, teal shirt, wood counter, camera, and palette references. Same adult woman with short brown rounded bob, same customer foreground hand, same simple blue-gray wall as C without signs or shelves, restrained anime cel shading, torso and both active hands clearly framed. Casual cooperative hand-mirroring exercise across the cafe counter, no striking or physical contact. Exactly one woman and the near viewer's hand, anatomically plausible hands, no lettering or motion lines. Normal reaction. She keeps up with the faster pace, leans slightly forward and confidently lifts her open hand diagonally to mirror the customer's lifted palm across a clear gap. Focused steady gaze toward the partner's hand, subtle calm smile.

戸惑い

> Use case illustration-story. Create a new square game illustration for the faster hand-mirroring action in this series. Use the supplied existing B and C images as identity, line art, teal shirt, wood counter, camera, and palette references. Same adult woman with short brown rounded bob, same customer foreground hand, same simple blue-gray wall as C without signs or shelves, restrained anime cel shading, torso and both active hands clearly framed. Casual cooperative hand-mirroring exercise across the cafe counter, no striking or physical contact. Exactly one woman and the near viewer's hand, anatomically plausible hands, no lettering or motion lines. Confused reaction. The partner has sped up the gesture, her responding hand pauses at a different angle halfway through, with slightly curled fingers and her other hand braced lightly on the counter. Tilted head, raised inner brows and slightly open mouth make hesitation legible. Keep hands separate.
