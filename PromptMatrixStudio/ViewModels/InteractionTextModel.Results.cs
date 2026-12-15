using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public sealed class EmployeeAttempt
    {
        public Guid SessionId { get; }
        public bool Failed { get; }
        public string Description { get; }

        internal EmployeeAttempt(ResponseRecord record, int attempt, int slot)
        {
            SessionId = record.SessionId;
            Failed = record.Failed;
            var outcome = slot > 0 ? $"第{slot}案に追加" : record.Result;
            var prefix = record.Batch ? record.Scene + "　" : "";
            Description = $"{prefix}{attempt}回目　{outcome}" + (Failed ? "　" + record.Reason : "");
        }
    }

    public partial class InteractionTextModel
    {
        private CellText resultTarget;
        private bool resultBatch;
        private EmployeeAttempt[] results = Array.Empty<EmployeeAttempt>();
        private bool SameTarget => EmployeeCell != null && resultTarget != null &&
            (resultBatch ? EmployeeCell.CharacterId == resultTarget.CharacterId &&
                EmployeeCell.InteractionId == resultTarget.InteractionId : EmployeeCell == resultTarget);

        public EmployeeAttempt[] GenerationResults => SameTarget ? results : Array.Empty<EmployeeAttempt>();
        public string ResultSummary { get; private set; }
        public string RetryLabel => resultBatch ? "この交流の不足分を一括生成" : "不足分を再生成";
        public ICommand RetryGeneration { get; private set; }

        private void InitializeResults()
        {
            RetryGeneration = new RelayCommand(async () =>
            {
                if (RetryGeneration.CanExecute(null)) await GenerateAsync(resultBatch);
            }, () => SameTarget && results.Length > 0 &&
                (resultBatch ? GenerateBatch : GenerateDrafts).CanExecute(null));
        }

        private void ShowResults(CellText target, bool batch, List<(ResponseRecord record, int attempt, int slot)> attempts)
        {
            resultTarget = target;
            resultBatch = batch;
            results = attempts.Select(a => new EmployeeAttempt(a.record, a.attempt, a.slot)).ToArray();
            if (batch) results = results.OrderByDescending(a => a.Failed).ToArray();
            var successes = attempts.Count(a => a.slot > 0);
            var failures = results.Count(a => a.Failed);
            var stopped = results.Length - successes - failures;
            ResultSummary = $"直近の{(batch ? "一括" : "単一セル")}生成　成功 {successes}案・失敗 {failures}件"
                + (stopped > 0 ? $"・中断 {stopped}件" : "");
            OnPropertyChanged(nameof(ResultSummary));
            OnPropertyChanged(nameof(RetryLabel));
            OnPropertyChanged(nameof(GenerationResults));
            CommandManager.InvalidateRequerySuggested();
        }
    }
}
