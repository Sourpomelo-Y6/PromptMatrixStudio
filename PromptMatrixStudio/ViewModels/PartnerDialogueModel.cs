using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public partial class PartnerDialogueModel : ObservableObject
    {
        private readonly MainWindowModel owner;
        private readonly string path;
        private readonly Dictionary<(string, string, string, string), PartnerDialogue> entries = new();
        private readonly bool loadFailed;
        private Character selectedPartner;
        private string message;

        public ObservableCollection<Character> Partners { get; } = new();
        public Character SelectedPartner
        {
            get => selectedPartner;
            set
            {
                if (selectedPartner == value || (value != null && !Partners.Contains(value))) return;
                selectedPartner = value;
                OnPropertyChanged();
                SelectCell();
            }
        }
        public PartnerDialogue Current { get; private set; }
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public ICommand AdoptOne { get; }
        public ICommand AdoptThree { get; }
        public ICommand ClearAdoption { get; }
        public ICommand Save { get; }
        public ICommand Generate { get; }
        public ICommand RegenerateCell { get; }
        public ICommand UndoCellRegeneration { get; }
        private Replacement lastReplacement;

        private sealed class Replacement
        {
            public PartnerDialogue Row { get; }
            public string[] Original { get; }
            public string[] Generated { get; }

            public Replacement(PartnerDialogue row)
            {
                Row = row;
                Original = row.Drafts.Select(d => d.Text).ToArray();
                Generated = new string[Original.Length];
            }

            public bool Pending(int i) => Generated[i] == null && Row.Drafts[i].Text == Original[i];
            public bool CanRestore(int i) => Generated[i] != null && Row.Drafts[i].Text == Generated[i];
            public IEnumerable<int> Indices => Enumerable.Range(0, Original.Length);
        }

        public Task RegenerateCellAsync() => generation == null && Current != null
            ? RunGenerationAsync(false, replacement: new Replacement(Current)) : Task.CompletedTask;

        private void UndoReplacement()
        {
            if (!UndoCellRegeneration.CanExecute(null)) return;
            var restore = lastReplacement;
            lastReplacement = null;
            var indices = restore.Indices.Where(restore.CanRestore).ToArray();
            foreach (var index in indices) restore.Row.Drafts[index].Text = restore.Original[index];
            Message = $"再生成前の本文を{indices.Length}案戻しました。変更済みの枠は保持しました。保存してください。";
        }
        private readonly LocalTextClient client = new();
        public ICommand GenerateBatch { get; }
        public ICommand StopGeneration { get; }
        private CancellationTokenSource generation;
        public string BatchScope => Current == null ? "" :
            $"{SelectedPartner.Name} / {owner.InteractionList.SelectedInteraction.Name}　対象 {owner.Matrix.Cells.Count} セル・残り {MissingCount()} 案";

        private int MissingCount() => owner.Matrix.Cells.Sum(MissingForCell);

        private int MissingForCell(MatrixCell cell) =>
            entries.TryGetValue((Current.PartnerId, Current.InteractionId, cell.Action.Id, cell.Reaction.Id), out var row)
                ? row.Drafts.Count(d => string.IsNullOrWhiteSpace(d.Text)) : 3;

        public PartnerDialogueModel(MainWindowModel owner, string path)
        {
            this.owner = owner;
            foreach (var slot in References)
                slot.PropertyChanged += (_, _) => OnPropertyChanged(nameof(ReferenceSummary));
            this.path = StudioStorage.ResolveDataFile(path);
            try
            {
                if (File.Exists(this.path))
                {
                    var loaded = JsonSerializer.Deserialize<PartnerDialogue[]>(File.ReadAllText(this.path))
                        ?? throw new InvalidDataException("相手のセリフデータが空です。");
                    foreach (var row in loaded)
                    {
                        if (row == null || string.IsNullOrWhiteSpace(row.PartnerId) || string.IsNullOrWhiteSpace(row.InteractionId)
                            || !InteractionAction.Ids.Contains(row.ActionId) || !InteractionReaction.Ids.Contains(row.ReactionId)
                            || !row.IsValid()
                            || !entries.TryAdd((row.PartnerId, row.InteractionId, row.ActionId, row.ReactionId), row))
                            throw new InvalidDataException("人物・場面の重複または候補・採用内容の不正があります。");
                        row.ImportLegacyPatterns();
                    }
                }
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or JsonException or InvalidDataException)
            {
                loadFailed = true;
                Message = "相手のセリフを読み込めません。上書きを防ぐため保存を停止しました。" + ex.Message;
            }

            CopyLegacyLine = new RelayCommand<LegacyPartnerLine>(CopyLine, line => generation == null && Current != null && line != null);
            RegenerateCell = new RelayCommand(async () => await RegenerateCellAsync(), () => generation == null && Current != null);
            UndoCellRegeneration = new RelayCommand(UndoReplacement, () => generation == null && lastReplacement != null
                && lastReplacement.Row == Current && lastReplacement.Indices.Any(lastReplacement.CanRestore));
            Generate = new RelayCommand(async () => await GenerateAsync(),
                () => generation == null && Current?.Drafts.Any(d => string.IsNullOrWhiteSpace(d.Text)) == true);
            GenerateBatch = new RelayCommand(async () => await GenerateBatchAsync(),
                () => generation == null && Current != null && MissingCount() > 0);
            StopGeneration = new RelayCommand(() => generation?.Cancel(), () => generation?.IsCancellationRequested == false);
            AdoptOne = new RelayCommand<DialoguePattern>(d => Adopt(new[] { d.Text.Trim() }),
                d => d != null && Current?.Drafts.Contains(d) == true && !string.IsNullOrWhiteSpace(d.Text));
            AdoptThree = new RelayCommand(() =>
            {
                var lines = Current.Drafts.Select(d => d.Text?.Trim()).ToArray();
                if (lines.Any(string.IsNullOrWhiteSpace) || lines.Distinct().Count() != 3)
                    Message = "3案まとめて採用するには、異なるセリフを3つ入力してください。";
                else Adopt(lines);
            }, () => Current != null);
            ClearAdoption = new RelayCommand(() => Adopt(Array.Empty<string>()), () => Current?.Adopted.Length > 0);
            Save = new RelayCommand(() => TrySave(), () => !loadFailed && entries.Count > 0);

            owner.Matrix.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(MatrixModel.SelectedCell)) SelectCell();
            };
            owner.Characters.CollectionChanged += (_, e) =>
            {
                if (e.OldItems != null)
                    foreach (Character c in e.OldItems) c.PropertyChanged -= RoleChanged;
                if (e.NewItems != null)
                    foreach (Character c in e.NewItems) c.PropertyChanged += RoleChanged;
                RefreshPartners();
            };
            foreach (var c in owner.Characters) c.PropertyChanged += RoleChanged;
            RefreshPartners();
        }

        private void RoleChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(Character.StudioRole)) RefreshPartners();
        }

        private void RefreshPartners()
        {
            OnPropertyChanged(nameof(SourceEmployees));
            if (SourceEmployee == null || !SourceEmployees.Contains(SourceEmployee))
                SourceEmployee = SourceEmployees.FirstOrDefault();
            var eligible = owner.Characters.Where(c => c.PartnerRole != null).ToArray();
            foreach (var c in Partners.Except(eligible).ToArray()) Partners.Remove(c);
            foreach (var c in eligible.Except(Partners).ToArray()) Partners.Add(c);
            if (SelectedPartner == null || !Partners.Contains(SelectedPartner)) SelectedPartner = Partners.FirstOrDefault();
            SelectCell();
        }

        internal PartnerDialogue FindReferenceSource(string partnerId, string interactionId, MatrixCell cell) =>
            !loadFailed && entries.TryGetValue((partnerId, interactionId, cell.Action.Id, cell.Reaction.Id), out var row)
                ? row : null;

        internal string[] FindAdoptedLines(string partnerId, string interactionId, MatrixCell cell) =>
            !loadFailed && entries.TryGetValue((partnerId, interactionId, cell.Action.Id, cell.Reaction.Id), out var row)
                ? row.Adopted : Array.Empty<string>();

        private PartnerDialogue GetEntry(string partnerId, string interactionId, MatrixCell cell)
        {
            var key = (partnerId, interactionId, cell.Action.Id, cell.Reaction.Id);
            if (!entries.TryGetValue(key, out var row))
                entries.Add(key, row = new PartnerDialogue { PartnerId = partnerId, InteractionId = interactionId,
                    ActionId = cell.Action.Id, ReactionId = cell.Reaction.Id });
            return row;
        }

        public GenerationReport Report { get; } = new();
        public string DraftSummary => GenerationReport.CountLabel(Current?.Drafts);

        private void DraftChanged(object sender, PropertyChangedEventArgs e)
        {
            OnPropertyChanged(nameof(DraftSummary));
            OnPropertyChanged(nameof(BatchScope));
            CommandManager.InvalidateRequerySuggested();
        }

        private void SelectCell()
        {
            if (loadFailed) return;
            var interaction = owner.InteractionList.SelectedInteraction;
            var cell = owner.Matrix.SelectedCell;
            if (Current != null)
                foreach (var draft in Current.Drafts) draft.PropertyChanged -= DraftChanged;
            var previous = Current;
            Current = SelectedPartner != null && interaction != null && cell != null
                ? GetEntry(SelectedPartner.Id, interaction.Id, cell) : null;
            ResetReferencesIfTargetChanged(previous);
            Report.Refresh();
            OnPropertyChanged(nameof(DraftSummary));
            if (Current != null)
                foreach (var draft in Current.Drafts) draft.PropertyChanged += DraftChanged;
            OnPropertyChanged(nameof(BatchScope));
            Message = SelectedPartner == null ? "キャラクター一覧でお客またはプレイヤーを登録してください。"
                : Current == null ? "交流と行動・反応を選んでください。" : "追加プロンプト・候補・パターン・採用文を変更したら保存してください。";
            OnPropertyChanged(nameof(Current));
            RefreshLegacyLines();
            CommandManager.InvalidateRequerySuggested();
        }

        private static string[] ExistingLines(PartnerDialogue row) =>
            row.Drafts.Select(d => d.Text).Concat(row.Adopted)
                .Where(s => !string.IsNullOrWhiteSpace(s)).Select(s => s.Trim()).Distinct().ToArray();

        public Task GenerateAsync() => RunGenerationAsync(false);
        public Task GenerateBatchAsync() => RunGenerationAsync(true);

        private async Task RunGenerationAsync(bool batch, BatchReferencePreview preview = null, Replacement replacement = null)
        {
            if (replacement != null)
            {
                if (generation != null || Current != replacement.Row) return;
            }
            else if (preview == null && !(batch ? GenerateBatch : Generate).CanExecute(null)) return;
            var model = owner.InteractionText.TextModel?.Trim();
            if (string.IsNullOrWhiteSpace(model))
            {
                Message = "モデル一覧を取得し、使用するモデルを選んでください。";
                return;
            }

            Uri endpoint;
            try { endpoint = LocalTextClient.ResolveEndpoint(owner.InteractionText.TextServer); }
            catch (ArgumentException ex) { Message = ex.Message; return; }

            if (batch && !TrySave()) return;
            if (preview != null)
            {
                try { preview.Save(); }
                catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
                {
                    Message = "参考文設定または元の候補を保存できません。" + ex.Message;
                    return;
                }
            }
            var partner = SelectedPartner;
            var role = partner.PartnerRole;
            var speaker = Speaker;
            var referencePrompt = "";
            if (!batch && !DialogueReference.TryBuildPrompt(this, speaker, out referencePrompt, out var referenceError))
            {
                Message = referenceError;
                return;
            }
            var interaction = owner.InteractionList.SelectedInteraction;
            var cells = batch ? owner.Matrix.Cells.ToArray() : new[] { owner.Matrix.SelectedCell };
            var selected = cells.Where(c => preview == null || preview.Prompts.ContainsKey((c.Action.Id, c.Reaction.Id)));
            var targets = selected.Select(cell =>
            {
                var prompt = preview?.Prompts[(cell.Action.Id, cell.Reaction.Id)] ?? referencePrompt;
                var row = GetEntry(partner.Id, interaction.Id, cell);
                var scene = $"{speaker}：{partner.Name}\n口調：{partner.Voice}\n人物の説明・性格：{partner.Description}"
                    + $"\n交流：{interaction.Name} {interaction.Description}"
                    + $"\n行動：{cell.Action.Label} {cell.Action.Prompt}"
                    + $"\n反応：{cell.Reaction.Label} {cell.Reaction.Prompt}"
                    + (string.IsNullOrWhiteSpace(row.TextInstruction) ? "" : $"\nこの人物のセリフへの追加指示：{row.TextInstruction.Trim()}")
                    + "\n従業員の反応より前に発するセリフです。反応を先取りせず、特定の従業員の名前を使わないでください。" + prompt;
                return (cell, scene, hasReference: prompt.Length > 0, row);
            }).ToArray();
            bool StillSelected() => partner == SelectedPartner && role == partner.PartnerRole &&
                interaction == owner.InteractionList.SelectedInteraction &&
                (batch ? cells.Select(c => (c.Action.Id, c.Reaction.Id)).SequenceEqual(
                    owner.Matrix.Cells.Select(c => (c.Action.Id, c.Reaction.Id))) : Current == targets[0].row);

            var target = Current;
            ICommand retry = preview == null ? (batch ? GenerateBatch : Generate)
                : new RelayCommand(() => ReviewPartnerBatch?.Invoke(preview.Replacing ? TextBatchMode.Resume : TextBatchMode.Missing),
                    () => ReviewPartnerBatch != null && generation == null && (preview.Replacing || GenerateBatch.CanExecute(null)));
            if (replacement != null)
            {
                lastReplacement = replacement;
                retry = new RelayCommand(async () => await RunGenerationAsync(false, replacement: replacement),
                    () => generation == null && lastReplacement == replacement && Current == replacement.Row
                        && replacement.Indices.Any(replacement.Pending));
            }
            using var run = Report.Start(batch, () => SelectedPartner == partner && partner.PartnerRole == role &&
                Current != null && (batch ? Current.InteractionId == interaction.Id : Current == target),
                retry, retryLabel: replacement != null ? "未反映の枠を再試行" : preview == null ? null : "参考文と残りの対象を再確認");
            var added = 0;
            var error = "";
            using var cancellation = new CancellationTokenSource();
            generation = cancellation;
            CommandManager.InvalidateRequerySuggested();
            try
            {
                foreach (var (cell, scene, hasReference, row) in targets)
                {
                    int attempt = 0;
                    var positions = preview?.Replacing == true ? preview.Positions(row.ActionId, row.ReactionId) : null;
                    foreach (var slot in row.Drafts)
                    {
                        cancellation.Token.ThrowIfCancellationRequested();
                        var index = Array.IndexOf(row.Drafts, slot);
                        if (replacement != null ? !replacement.Pending(index)
                            : positions == null ? !string.IsNullOrWhiteSpace(slot.Text) : !positions.Contains(index)) continue;
                        Message = $"{partner.Name} / {cell.Label} のセリフを生成中（追加 {added} 案）";
                        using var record = owner.ResponseHistory.Begin(
                            model, speaker + "のセリフ", partner.Name, $"{interaction.Name} / {cell.Label}", batch,
                            row.PartnerId, row.InteractionId, row.ActionId, row.ReactionId, cancellation.Token);
                        run.Track(record, ++attempt, index + 1);
                        string line;
                        try
                        {
                            var prior = !hasReference ? ExistingLines(row) : Array.Empty<string>();
                            line = await client.GeneratePartnerAsync(endpoint, model, scene, prior, speaker, cancellation.Token, record);
                            cancellation.Token.ThrowIfCancellationRequested();
                            if (!StillSelected())
                            {
                                record.Reject(new InvalidDataException("生成対象が変更されました。"));
                                return;
                            }
                            if (replacement != null ? !replacement.Pending(index)
                                : positions == null ? !string.IsNullOrWhiteSpace(slot.Text)
                                : !preview.Unchanged(row.ActionId, row.ReactionId, index, slot.Text))
                            {
                                record.Reject(new InvalidDataException("生成中に候補欄が入力されました。"));
                                continue;
                            }
                            if (ExistingLines(row).Contains(line))
                                throw new TextGenerationException("重複", "候補または採用済みのセリフと重複しました。");
                        }
                        catch (Exception ex) when (ex is JsonException or InvalidDataException or TextGenerationException)
                        {
                            record.Reject(ex, (ex as TextGenerationException)?.Category ?? "取り込み失敗");
                            if (!StillSelected()) return;
                            error = cell.Label + "：" + (ex is JsonException ? "応答のJSON形式が不正です。" : ex.Message);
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
                                Message = $"保存できないため停止しました（保存済み {added} 案）。{ex.Message}";
                                return;
                            }
                            OnPropertyChanged(nameof(BatchScope));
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
                if (batch && !StillSelected())
                    Message = $"{partner.Name} / {interaction.Name} の対象が変わったため一括生成を停止しました（保存済み {added} 案）。";
                generation = null;
                CommandManager.InvalidateRequerySuggested();
            }
            if (!StillSelected()) return;
            var saveHint = batch ? "生成した案を保存しました。" : "候補を保存してください。";
            Message = $"追加 {added} 案。" + error + (added > 0 ? saveHint : "")
                + (preview != null ? BatchReferencePreview.HeldSummary(new[] { preview })
                    : replacement == null && error.Length > 0 ? "空欄は再生成できます。" : "");
        }

        private void Adopt(string[] lines)
        {
            Current.Adopted = lines;
            Message = lines.Length == 0 ? "採用を解除しました。保存してください。" : $"{lines.Length}案を採用しました。保存してください。";
        }

        private void SaveEntries()
        {
            Directory.CreateDirectory(Path.GetDirectoryName(path));
            var temp = StudioStorage.ResolveDataFile(path + ".tmp");
            var rows = entries.Values.Where(row => !string.IsNullOrWhiteSpace(row.TextInstruction)
                || row.Patterns.Count > 0 || row.Adopted.Length > 0 || row.Drafts.Any(d => !string.IsNullOrWhiteSpace(d.Text)));
            File.WriteAllText(temp, JsonSerializer.Serialize(rows, new JsonSerializerOptions { WriteIndented = true }));
            File.Move(temp, path, true);
        }

        public bool TrySave()
        {
            if (loadFailed || entries.Count == 0) return false;
            try
            {
                if (!owner.TrySave()) { Message = owner.Message; return false; }
                if (!owner.InteractionList.TrySave()) { Message = owner.InteractionList.Message; return false; }
                SaveEntries();
                Message = "全員の追加プロンプト・候補・パターン・採用文を保存しました。";
                return true;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Message = "相手のセリフを保存できません。" + ex.Message;
                return false;
            }
        }
    }
}
