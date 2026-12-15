using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Globalization;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public partial class ImageGenerationModel
    {
        private BatchPlanStorage batchStorage;
        private BatchGenerationPlan batchPlan;
        private bool batchLoadFailed;
        private bool isBatchRunning;
        private string batchMessage;

        public BatchGenerationPlan BatchPlan => batchPlan;
        public bool IsBatchRunning
        {
            get => isBatchRunning;
            private set { isBatchRunning = value; OnPropertyChanged(); NotifyBatch(); }
        }
        public bool HasOpenBatch => batchPlan != null && batchPlan.State != "Completed" && batchPlan.State != "Closed";
        public bool CanPrepareBatch => HasSelection && !IsGenerating && !HasOpenBatch
            && !loadFailed && !generationLoadFailed && !batchLoadFailed;
        public bool CanRunBatch => HasOpenBatch && !IsGenerating && !batchLoadFailed && !generationLoadFailed;
        public string BatchMessage { get => batchMessage; private set { batchMessage = value; OnPropertyChanged(); } }
        public string BatchSummary => batchPlan == null ? "対象を確認すると、対象セルの一覧と件数を表示します。"
            : (batchPlan.RegenerateAll ? "全セルを再生成 / " : "")
                + batchPlan.CharacterName + " / " + batchPlan.InteractionName + " / 固定seed " + batchPlan.Seed
                + " / 完了 " + batchPlan.Items.Count(item => item.Status == "Completed") + "/" + batchPlan.Items.Count
                + "件 / 生成済み " + batchPlan.SkippedGeneratedCount + "件・結果待ち "
                + batchPlan.SkippedPendingCount + "件を対象外";
        public string BatchTargets => batchPlan == null ? "" :
            string.Join(Environment.NewLine, batchPlan.Items.Select(item => item.CellLabel
                + (item.SourceTextDraftId == null ? "" : " ／ 文章候補：" + item.SourceEmployeeDialogue)));
        public ICommand PrepareBatch { get; private set; }
        public ICommand PrepareAllCellsBatch { get; private set; }
        public ICommand PrepareTextImageBatch { get; private set; }
        public ICommand GenerateBatch { get; private set; }
        public ICommand StopBatch { get; private set; }
        public ICommand CloseBatch { get; private set; }

        private void InitializeBatch()
        {
            batchStorage = new BatchPlanStorage(Path.Combine(Path.GetDirectoryName(storagePath), "batch-generation.json"));
            PrepareBatch = new RelayCommand(() => PrepareBatchPlan(), () => CanPrepareBatch);
            PrepareAllCellsBatch = new RelayCommand(() => PrepareBatchPlan(regenerateAll: true), () => CanPrepareBatch);
            PrepareTextImageBatch = new RelayCommand(() => PrepareBatchPlan(fromTextDrafts: true), () => CanPrepareBatch);
            GenerateBatch = new RelayCommand(async () => await RunBatchAsync(), () => CanRunBatch);
            StopBatch = new RelayCommand(() => generationCancellation?.Cancel(), () => IsBatchRunning && IsGenerating);
            CloseBatch = new RelayCommand(() => CloseBatchPlan(), () => HasOpenBatch && !IsGenerating && !batchLoadFailed);
            try
            {
                batchPlan = batchStorage.Load();
                if (batchPlan != null)
                {
                    ReconcileBatch(batchPlan);
                    BatchMessage = HasOpenBatch ? "保存済みの一括計画を読み込みました。同じ条件で再開できます。"
                        : "前回の一括計画を読み込みました。";
                }
            }
            catch (Exception ex) when (IsGenerationError(ex))
            {
                batchLoadFailed = true;
                BatchMessage = "一括計画を読み込めません。保存データを確認してください：" + ex.Message;
            }
            NotifyBatch();
        }

        private void NotifyBatch()
        {
            OnPropertyChanged(nameof(BatchPlan));
            OnPropertyChanged(nameof(BatchSummary));
            OnPropertyChanged(nameof(BatchTargets));
            OnPropertyChanged(nameof(HasOpenBatch));
            OnPropertyChanged(nameof(CanPrepareBatch));
            OnPropertyChanged(nameof(CanRunBatch));
            OnPropertyChanged(nameof(CanResume));
            CommandManager.InvalidateRequerySuggested();
        }

        private void ReconcileBatch(BatchGenerationPlan plan)
        {
            for (var index = 0; index < plan.Items.Count; index++)
            {
                var item = plan.Items[index];
                var saved = candidates.Load(item.Id);
                if (saved == null) continue;
                if (saved.CharacterId != plan.CharacterId || saved.InteractionId != plan.InteractionId
                    || saved.ActionId != item.ActionId || saved.ReactionId != item.ReactionId || saved.Seed != plan.Seed
                    || saved.SourceTextDraftId != item.SourceTextDraftId || saved.SourceImagePrompt != item.SourceImagePrompt)
                    throw new InvalidDataException("一括計画と保存済み候補の対象が一致しません。");
                plan.Items[index] = saved;
            }
            if (plan.State != "Closed" && plan.Items.All(item => item.Status == "Completed"))
                plan.State = "Completed";
        }

        public bool PrepareBatchPlan(bool fromTextDrafts = false, bool regenerateAll = false)
        {
            if (!CanPrepareBatch || (fromTextDrafts && regenerateAll)) return false;
            try
            {
                using var planLock = batchStorage.AcquireLock();
                var existing = batchStorage.Load();
                if (existing != null)
                {
                    ReconcileBatch(existing);
                    if (existing.State != "Completed" && existing.State != "Closed")
                    {
                        batchPlan = existing;
                        NotifyBatch();
                        throw new InvalidOperationException("未完了の一括計画があります。再開するか、計画を終了してください。");
                    }
                }
                if (!ulong.TryParse(Seed, NumberStyles.None, CultureInfo.InvariantCulture, out var fixedSeed))
                    throw new InvalidDataException("seedには0～18446744073709551615の整数を入力してください。");
                if (!Comfy.Validate()) throw new InvalidDataException(Comfy.WorkflowMessage);
                var targets = fromTextDrafts ? matrix.CaptureQueuedTextImageTargets() : matrix.CaptureBatchTargets();
                if (targets.Count == 0)
                    throw new InvalidDataException(fromTextDrafts
                        ? "「従業員のセリフ」タブで画像生成に使う案を指定してください。"
                        : "一括生成するセルがありません。");
                var plan = new BatchGenerationPlan
                {
                    CharacterId = targets[0].CharacterId, CharacterName = targets[0].CharacterName,
                    InteractionId = targets[0].InteractionId, InteractionName = targets[0].InteractionName,
                    RegenerateAll = regenerateAll,
                    Seed = fixedSeed
                };
                var workflow = File.ReadAllText(StudioStorage.ResolveDataFile(Comfy.WorkflowPath));
                var server = Comfy.ServerUrl.Trim();
                ComfyGenerationClient.Address(server);
                var existingCandidates = candidates.LoadAll(out var warnings);
                if (warnings.Length > 0)
                    throw new InvalidDataException("読み込めない候補データがあります：" + warnings[0]);
                foreach (var target in targets)
                {
                    var previous = existingCandidates.Where(item => item.CharacterId == target.CharacterId
                        && item.InteractionId == target.InteractionId && item.ActionId == target.ActionId
                        && item.ReactionId == target.ReactionId).ToArray();
                    if (fromTextDrafts)
                        previous = previous.Where(item => item.SourceTextDraftId == target.SourceTextDraftId).ToArray();
                    if (!regenerateAll && previous.Any(item => item.Status == "Completed" && File.Exists(candidates.ImagePath(item))
                        && (!fromTextDrafts || item.SourceImagePrompt == target.SourceImagePrompt)))
                    {
                        plan.SkippedGeneratedCount++;
                        continue;
                    }
                    if (previous.Any(item => item.Status == "Pending" || item.Status == "Sending" || item.Status == "Unknown"))
                    {
                        plan.SkippedPendingCount++;
                        continue;
                    }
                    target.Positive = string.Join(", ", new[] { BasePositive, target.Positive }
                        .Where(text => !string.IsNullOrWhiteSpace(text)).Select(text => text.Trim()));
                    target.Negative = NegativePreview;
                    target.Seed = fixedSeed;
                    target.ServerUrl = server;
                    target.WorkflowJson = ApiWorkflow.BuildPromptFromJson(workflow, Comfy.PositiveInput, Comfy.NegativeInput,
                        Comfy.SeedInput, target.Positive, target.Negative, fixedSeed);
                    plan.Items.Add(target);
                }
                if (saveProject != null && !saveProject())
                    throw new InvalidDataException("対象のキャラクター・交流・セル設定を保存できません。各タブを確認してください。");
                if (!TrySave() || !Comfy.TrySave())
                    throw new InvalidDataException("画像生成設定を保存できません。" + Message + " " + Comfy.Message);
                if (plan.Items.Count == 0) plan.State = "Completed";
                batchStorage.Save(plan);
                batchPlan = plan;
                BatchMessage = plan.Items.Count == 0 ? "新しく送信できるセルはありません。"
                    : "対象と生成条件を保存しました。内容を確認して「一括絵生成・再開」を押してください。";
                NotifyBatch();
                return true;
            }
            catch (Exception ex) when (IsGenerationError(ex))
            {
                BatchMessage = "一括対象を準備できません：" + ex.Message;
                return false;
            }
        }

        public async Task RunBatchAsync()
        {
            if (!CanRunBatch) return;
            GenerationCandidate activeCandidate = null;
            IsGenerating = true;
            IsBatchRunning = true;
            generationCancellation = new CancellationTokenSource();
            FileStream planLock = null;
            var ownsPlan = false;
            try
            {
                planLock = batchStorage.AcquireLock();
                var saved = batchStorage.Load();
                if (saved == null || saved.Id != batchPlan.Id)
                    throw new InvalidDataException("一括計画が更新されています。保存済みの計画を読み直してください。");
                batchPlan = saved;
                ownsPlan = true;
                ReconcileBatch(batchPlan);
                batchPlan.State = "Running";
                batchStorage.Save(batchPlan);
                for (var index = 0; index < batchPlan.Items.Count; index++)
                {
                    activeCandidate = null;
                    generationCancellation.Token.ThrowIfCancellationRequested();
                    var item = batchPlan.Items[index];
                    if (item.Status == "Completed")
                    {
                        if (!File.Exists(candidates.ImagePath(item)))
                            throw new InvalidDataException("完了済みの画像が見つかりません：" + item.CellLabel);
                        continue;
                    }
                    if (item.Status == "Sending" || item.Status == "Unknown")
                        throw new InvalidOperationException("送信結果が不明なセルがあります。ComfyUIの履歴を確認してください：" + item.CellLabel);
                    if (item.Status == "Failed")
                    {
                        item = JsonSerializer.Deserialize<GenerationCandidate>(JsonSerializer.Serialize(item));
                        item.Id = Guid.NewGuid().ToString("N");
                        item.CreatedAt = DateTimeOffset.UtcNow;
                        item.Status = "Prepared";
                        item.PromptId = null;
                        item.Error = null;
                        item.ImageFile = null;
                        batchPlan.Items[index] = item;
                        batchStorage.Save(batchPlan);
                    }
                    activeCandidate = item;
                    BatchMessage = "実行中 " + (index + 1) + "/" + batchPlan.Items.Count + "：" + item.CellLabel;
                    NotifyBatch();
                    if (item.Status == "Prepared") await SubmitCandidateAsync(item);
                    else if (item.Status == "Pending" && !string.IsNullOrWhiteSpace(item.PromptId))
                    {
                        LastCandidate = item;
                        GeneratedImage = null;
                    }
                    else throw new InvalidDataException("実行IDまたは進捗が不正です：" + item.CellLabel);
                    await CollectCandidateAsync(item);
                    batchStorage.Save(batchPlan);
                    NotifyBatch();
                }
                batchPlan.State = "Completed";
                batchStorage.Save(batchPlan);
                BatchMessage = "一括絵生成が完了しました。各セルの生成画像一覧で確認できます。";
            }
            catch (Exception ex) when (IsGenerationError(ex))
            {
                if (activeCandidate != null && activeCandidate.Status != "Completed") RecordFailure(activeCandidate, ex);
                BatchMessage = ex is OperationCanceledException ? "一括絵生成を停止しました。同じ計画から再開できます。"
                    : "一括絵生成を停止しました：" + ex.Message;
                if (activeCandidate?.Status == "Unknown")
                    BatchMessage += " 送信状況が不明なため、自動再送は行いません。";
                if (ownsPlan)
                {
                    batchPlan.State = "Paused";
                    try { batchStorage.Save(batchPlan); }
                    catch (Exception saveError) when (IsGenerationError(saveError))
                    {
                        BatchMessage += " 進捗の保存に失敗しました：" + saveError.Message;
                    }
                }
            }
            finally
            {
                planLock?.Dispose();
                IsBatchRunning = false;
                FinishGeneration();
                NotifyBatch();
            }
        }

        public bool CloseBatchPlan()
        {
            if (!HasOpenBatch || IsGenerating || batchLoadFailed) return false;
            try
            {
                using var planLock = batchStorage.AcquireLock();
                var saved = batchStorage.Load();
                if (saved == null || saved.Id != batchPlan.Id)
                    throw new InvalidDataException("一括計画が更新されています。保存済みの計画を読み直してください。");
                saved.State = "Closed";
                batchStorage.Save(saved);
                batchPlan = saved;
                BatchMessage = "一括計画を終了しました。新しい対象と条件で計画を作成できます。送信済みの結果は実行IDで確認できます。";
                NotifyBatch();
                return true;
            }
            catch (Exception ex) when (IsGenerationError(ex))
            {
                BatchMessage = "一括計画を終了できません：" + ex.Message;
                return false;
            }
        }
    }
}
