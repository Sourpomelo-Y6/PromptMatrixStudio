using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public partial class InteractionTextModel
    {
        public GenerationReport NarrationBatchReport { get; } = new();
        private string narrationMode = "both";
        private string narrationStatus;
        public ICommand GenerateNarrationBatch { get; private set; }
        public string NarrationStatus
        {
            get => narrationStatus;
            private set { narrationStatus = value; OnPropertyChanged(); }
        }
        public string NarrationMode
        {
            get => narrationMode;
            set
            {
                if (value == narrationMode || value is not ("before" or "after" or "both")) return;
                narrationMode = value;
                NarrationBatchReport.Refresh();
                OnPropertyChanged();
                OnPropertyChanged(nameof(NarrationScope));
                CommandManager.InvalidateRequerySuggested();
            }
        }

        private static int Missing(NarrationSet set) =>
            set?.Drafts.Count(d => string.IsNullOrWhiteSpace(d.Text)) ?? DraftCount;

        private int MissingNarration()
        {
            if (NarrationEditors.Length == 0) return 0;
            var count = 0;
            foreach (var cell in owner.Matrix.Cells)
            {
                entries.TryGetValue(Key(Current.CharacterId, Current.InteractionId, cell.Action.Id, cell.Reaction.Id), out var row);
                if (NarrationMode != "after") count += Missing(row?.BeforeSpeech);
                if (NarrationMode != "before") count += Missing(row?.AfterSpeech);
            }
            return count;
        }

        public string NarrationScope => NarrationEditors.Length == 0 ? "" :
            $"対象 {owner.Matrix.Cells.Count} セル・残り {MissingNarration()} 案";

        private void NarrationDraftChanged(object sender, System.ComponentModel.PropertyChangedEventArgs e)
        {
            foreach (var editor in NarrationEditors) editor.RefreshCount();
            OnPropertyChanged(nameof(NarrationScope));
            CommandManager.InvalidateRequerySuggested();
        }

        public Task GenerateNarrationAsync(NarrationEditor editor) => GenerateNarration.CanExecute(editor)
            ? RunNarrationAsync(editor) : Task.CompletedTask;

        public Task GenerateNarrationBatchAsync() => GenerateNarrationBatch.CanExecute(null)
            ? RunNarrationAsync(null) : Task.CompletedTask;

        public Task RegenerateNarrationAsync(NarrationEditor editor) => !IsGenerating && NarrationEditors.Contains(editor)
            ? RunNarrationAsync(editor, replacement: editor.Snapshot()) : Task.CompletedTask;

        private async Task RunNarrationAsync(NarrationEditor editor, BatchReferencePreview[] previews = null,
            DraftReplacement replacement = null)
        {
            bool batch = editor == null;
            if (replacement != null && (IsGenerating || !NarrationEditors.Contains(editor))) return;
            void Report(string text)
            {
                if (batch) NarrationStatus = text;
                else editor.Message = text;
            }
            var model = TextModel?.Trim();
            if (string.IsNullOrWhiteSpace(model))
            {
                Report("モデル一覧からモデルを選択してください。");
                return;
            }
            Uri endpoint;
            try { endpoint = Services.LocalTextClient.ResolveEndpoint(TextServer); }
            catch (ArgumentException ex) { Report(ex.Message); return; }
            var referencePrompt = "";
            if (!batch && !DialogueReference.TryBuildNarrationPrompt(editor, out referencePrompt, out var referenceError))
            {
                Report(referenceError);
                return;
            }
            if (batch && !TrySave()) { Report("一括生成を開始できません。" + Message); return; }

            if (previews != null)
            {
                try { foreach (var preview in previews) preview.Save(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Report("参考文設定または元の候補を保存できません。" + ex.Message);
                    return;
                }
            }

            var employee = owner.SelectedCharacter;
            var interaction = owner.InteractionList.SelectedInteraction;
            var cells = batch ? owner.Matrix.Cells.ToArray() : new[] { owner.Matrix.SelectedCell };
            var targets = new List<(string label, string scene, bool before, NarrationSet set, CellText row, bool hasReference, BatchReferencePreview plan)>();
            var beforePlan = previews?.SingleOrDefault(p => p.BeforeSpeech == true);
            var afterPlan = previews?.SingleOrDefault(p => p.BeforeSpeech == false);
            foreach (var cell in cells)
            {
                void AddTarget(bool before, BatchReferencePreview plan)
                {
                    var prompt = referencePrompt;
                    if (previews != null && (plan == null || !plan.Prompts.TryGetValue((cell.Action.Id, cell.Reaction.Id), out prompt)))
                        return;
                    var row = GetOrCreateEntry(employee.Id, interaction.Id, cell);
                    var set = before ? row.BeforeSpeech : row.AfterSpeech;
                    var scene = DescribeScene(employee, interaction, cell, set.TextInstruction) + prompt;
                    targets.Add((cell.Label + (before ? " 発言前の描写" : " 発言後の描写"), scene, before,
                        set, row, prompt.Length > 0, plan));
                }
                if (batch ? NarrationMode != "after" : editor.BeforeSpeech) AddTarget(true, beforePlan);
                if (batch ? NarrationMode != "before" : !editor.BeforeSpeech) AddTarget(false, afterPlan);
            }

            bool StillSelected() => batch
                ? employee == owner.SelectedCharacter && employee.CharacterType == Character.EmployeeType
                    && interaction == owner.InteractionList.SelectedInteraction && cells.SequenceEqual(owner.Matrix.Cells)
                : NarrationEditors.Contains(editor);

            var mode = NarrationMode;
            ICommand retry = previews == null ? GenerateNarrationBatch
                : new RelayCommand(() => ReviewNarrationBatch?.Invoke(previews.Any(p => p.Replacing) ? TextBatchMode.Resume : TextBatchMode.Missing),
                    () => ReviewNarrationBatch != null && !IsGenerating && (previews.Any(p => p.Replacing) || GenerateNarrationBatch.CanExecute(null)));
            if (replacement != null)
            {
                editor.LastReplacement = replacement;
                retry = new RelayCommand(async () => await RunNarrationAsync(editor, replacement: replacement),
                    () => !IsGenerating && NarrationEditors.Contains(editor) && editor.LastReplacement == replacement
                        && replacement.Indices.Any(replacement.Pending));
            }
            using var run = batch
                ? NarrationBatchReport.Start(true, () => CanEditEmployee && owner.SelectedCharacter == employee
                    && owner.InteractionList.SelectedInteraction == interaction && NarrationMode == mode, retry,
                    retryLabel: previews == null ? null : "参考文と残りの対象を再確認")
                : editor.Report.Start(false, () => NarrationEditors.Contains(editor),
                    replacement == null ? GenerateNarration : retry, editor,
                    retryLabel: replacement == null ? null : "未反映の枠を再試行");
            using var cancellation = new CancellationTokenSource();
            generationCancellation = cancellation;
            NotifyGenerationScope();
            var added = 0;
            var error = "";
            var scope = batch ? $"{employee.Name} / {interaction.Name}　" : "";
            try
            {
                foreach (var (label, scene, before, set, row, hasReference, plan) in targets)
                {
                    string[] Existing() => set.Drafts.Select(d => d.Text).Concat(set.Adopted)
                        .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct().ToArray();
                    int attempt = 0;
                    var positions = plan?.Replacing == true ? plan.Positions(row.ActionId, row.ReactionId) : null;
                    foreach (var slot in set.Drafts)
                    {
                        cancellation.Token.ThrowIfCancellationRequested();
                        var index = Array.IndexOf(set.Drafts, slot);
                        if (replacement != null ? !replacement.Pending(index)
                            : positions == null ? !string.IsNullOrWhiteSpace(slot.Text) : !positions.Contains(index)) continue;
                        Report($"{scope}{label} 生成中（追加 {added} 案）");
                        using var record = owner.ResponseHistory.Begin(
                            model, before ? "地の文" : "描写文", employee.Name, $"{interaction.Name} / {label}", batch,
                            row.CharacterId, row.InteractionId, row.ActionId, row.ReactionId, cancellation.Token);
                        run.Track(record, ++attempt, index + 1);
                        string line;
                        try
                        {
                            var prior = !hasReference ? Existing() : Array.Empty<string>();
                            line = await textClient.GenerateNarrationAsync(endpoint, model, scene, prior,
                                before, cancellation.Token, record);
                            cancellation.Token.ThrowIfCancellationRequested();
                            if (!StillSelected())
                            {
                                record.Reject(new InvalidDataException("生成対象が変更されました。"));
                                return;
                            }
                            if (replacement != null ? !replacement.Pending(index)
                                : positions == null ? !string.IsNullOrWhiteSpace(slot.Text)
                                : !plan.Unchanged(row.ActionId, row.ReactionId, index, slot.Text))
                            {
                                record.Reject(new InvalidDataException("生成中に候補欄が入力されました。"));
                                continue;
                            }
                            if (Existing().Contains(line))
                                throw new TextGenerationException("重複", "候補または採用済みの文章と重複しました。");
                        }
                        catch (Exception ex) when (ex is JsonException or InvalidDataException or TextGenerationException)
                        {
                            record.Reject(ex, (ex as TextGenerationException)?.Category ?? "取り込み失敗");
                            if (!StillSelected()) return;
                            error = label + "：" + (ex is JsonException ? "応答のJSON形式が不正です。" : ex.Message);
                            continue;
                        }

                        var previous = slot.Text;
                        if (replacement != null) replacement.Generated[index] = line;
                        slot.Text = line;
                        if (batch)
                        {
                            try { SaveEntries(); }
                            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                            {
                                record.SaveFailed(ex);
                                slot.Text = previous;
                                Report($"{scope}保存できないため停止しました（保存済み {added} 案）。{ex.Message}");
                                return;
                            }
                            OnPropertyChanged(nameof(NarrationScope));
                        }
                        record.Added();
                        added++;
                    }
                }
            }
            catch (OperationCanceledException) when (cancellation.IsCancellationRequested) { error = "中断しました。"; }
            catch (Exception ex) when (ex is HttpRequestException or IOException or OperationCanceledException)
            {
                error = "LLMへの接続または応答に失敗しました。接続先とモデルを確認してください。";
            }
            finally
            {
                generationCancellation = null;
                NotifyGenerationScope();
                if (batch && !StillSelected()) Report($"{scope}対象が変更されたため停止しました（保存済み {added} 案）。");
            }
            if (!StillSelected()) return;
            var hint = batch ? "生成した案を保存しました。" : "候補を保存してください。";
            Report($"{scope}追加 {added} 案。" + error + (added > 0 ? hint : "")
                + (previews == null ? "" : BatchReferencePreview.HeldSummary(previews)));
        }
    }
}
