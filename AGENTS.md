# Codexの作業ルール

- ゲーム開発の計画・進捗確認・引き継ぎでは、[第1～30段階の全体計画図](Docs/GAME_ROADMAP.md)と該当段階の最新の計画・検証記録を参照する。

- アプリのビルド、起動、動作確認はDebug構成だけを使用する。Release版は起動しない。
- 実データを確認する場合は `%LOCALAPPDATA%\PromptMatrixStudio\Debug` のみを対象にする。
- `%LOCALAPPDATA%\PromptMatrixStudio\Release` はユーザー用データ。中身の列挙、読み取り、検索、編集、削除、コピーを行わない。親フォルダー全体の再帰検索で巻き込まない。
- DebugとReleaseの間でデータを自動移行・コピーしない。
- 自動検証には一時フォルダーのテストデータを使い、ユーザーの保存データを変更しない。
- 新しいデータファイルも `StudioStorage.DataDirectory` を基準とし、読み書き前のパスは `StudioStorage.ResolveDataFile` で検証する。
