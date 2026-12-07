# SceneMatrixStudio 参考Web・検証記録

確認日：2026年12月5日。元の会話で挙がった6候補について、公開リポジトリを開き、プロジェクト説明またはREADMEの記載を確認した。表の「確認した内容」は文書上の機能である。

| 候補 | 公開資料で確認した内容 | SceneMatrixStudio向けに未確認の点 | 出典 |
|---|---|---|---|
| VNCCS | キャラクター画像から衣装・ポーズ差分を作るComfyUIワークフロー。 | LoRAなしで対象キャラの顔と衣装を48セルにわたり保てるか。 | [公開リポジトリ](https://github.com/AHEKOT/ComfyUI_VNCCS) |
| Asset Studio | ローカルComfyUIのフロントエンド。プロンプト管理、一括生成、レビュー、キャラクター別LoRA学習。 | 画像とセリフを組にした採用・再出力。 | [公開リポジトリ](https://github.com/kiritype/asset-studio) |
| TaleWeaver | ローカルLLMで物語を生成し、ComfyUIで立ち絵・表情・参照画像を扱う。 | 事前に指定した48セルの一括出力、配布時の利用条件。 | [公開リポジトリ](https://github.com/TaleWeaverAdmin/TaleWeaver) |
| ComfyUI-ZFRNodes | 複数参照の一括入力、フレームJSONによる連続画像生成。Story DirectorはLLMに渡す指示を組み立てる。 | 外見用と姿勢用の参照を分けた場合の制御精度。 | [公開リポジトリ](https://github.com/zfrsgtcu/ComfyUI-ZFRNodes) |
| StoryEngine（storyteller） | OllamaとComfyUIで物語とキャラクター画像を生成。READMEは両モデルのVRAM入れ替えを説明する。 | 想定機での切替時間と連続生成の安定性。 | [公開リポジトリ](https://github.com/David-aka-Magic/storyteller) |
| lora_dataset_pipeline | PythonスクリプトとComfyUIワークフローでキャラクターLoRA用データセットを作成・検証する。 | 生成画像をゲーム素材として直接採用できる品質と、セリフの対応付け。 | [公開リポジトリ](https://github.com/pakfur/lora_dataset_pipeline) |

## 基盤の資料

- 画像生成ワークフローの実行基盤。採用するモデル、カスタムノード、API用ワークフローは段階2で組み合わせを固定する。[ComfyUI](https://github.com/Comfy-Org/ComfyUI)
- ローカルLLMの応答にJSON Schemaを指定できる。セリフ・描写文・画像指示を受け取る実装の候補。[Ollama Structured Outputs](https://docs.ollama.com/capabilities/structured-outputs)
- 画像をプロンプトとして使う方式。基準画像から外見を保つ手法の比較候補。[IP-Adapter](https://github.com/tencent-ailab/IP-Adapter)

## 検証の境界と次の比較

6候補ともインストール・実行は未検証。行動8種×反応6種の網羅管理から、この仕様のゲーム用JSON出力までを単体で満たすかは未確認。コード、モデル、LoRA、生成素材の商用利用・再配布条件も個別には検証していない。

## 素材制作の3セル比較

初回の実制作ではMOSSと画像対応のllama-serverで3セルを生成した。反応名を伏せた表示と、各セルの画像キャプション・日本語文・実行条件を収録している。[3枚を比較する](MaterialComparison/MossThreeReactions/compare.html)・[実測と目視評価](MaterialComparison/MossThreeReactions/README.md)

画像モデルとローカルLLMの選定では、ローカルリポジトリ `C:\Users\hi-wa\source\codex_repos\PromptBatchStudio` の実装と検証記録を参照する。以下は次回の比較計画。SceneMatrixStudioで実測済みのOllama＋ComfyUIの条件は[操作手順と実機記録](README.md)にある。

| 参照対象 | PromptBatchStudio内の資料 | 今回参照する点 |
|---|---|---|
| MOSS（第一候補） | `Workflows/moss-api.json`、`Docs/Ref/moss-Prompt.md` | 既定の画像生成ワークフローと、場面の指示から英語の画像キャプションを作るテンプレート。 |
| WAI Illustrious v14（別条件の比較候補） | `Workflows/illustrious-api.json`、`Docs/illustrious-generation.md` | 同梱のtxt2img設定は1024×1024、27 steps、CFG 7。基準画像を使う比較では、画像をどの工程に渡したかも記録する。 |
| ローカルLLM・参照画像 | `Docs/moss-caption-generation.md`、`Docs/reference-images.md` | llama.cppのllama-serverからモデルIDを取得し、場面の指示や参照画像を渡してキャプションを生成する手順。 |

1. 1人の基準画像・衣装・口調と行動「相手に合わせる」を固定する。まずMOSSで「通常」「戸惑い」「拒否」の反応指示だけを変え、同じseedと生成条件で3セルを作る。各セルの画像キャプション、日本語のセリフ、描写文は同じ場面指示から作る。
2. 実行時のLLMモデルID、画像モデル、ワークフローのファイル名と版、基準画像とその入力先、seed、解像度、steps、CFGを記録する。セルごとに反応指示・生成キャプション・画像・文章を対応付け、生成時間とピークVRAMも残す。
3. まず反応名を隠して3枚を並べ、同じ顔・衣装を保てたか、表情・視線・手の動きから反応を読み分けられるかを確認する。次にセリフと描写文を添え、絵の仕草と食い違う箇所を記録する。修正は対象の1セルで試し、元の候補と比較する。
