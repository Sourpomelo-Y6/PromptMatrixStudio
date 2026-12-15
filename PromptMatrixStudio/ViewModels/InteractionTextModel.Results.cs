using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public sealed class GenerationAttempt
    {
        public Guid SessionId { get; }
        public bool Failed { get; }
        public string Description { get; }

        internal GenerationAttempt(ResponseRecord record, int attempt, int slot)
        {
            SessionId = record.SessionId;
            Failed = record.Failed;
            var outcome = slot > 0 ? $"第{slot}案に追加" : record.Result;
            var prefix = record.Batch ? record.Scene + "　" : "";
            Description = $"{prefix}{attempt}回目　{outcome}（{record.Duration}）" + (Failed ? "　" + record.Reason : "");
        }
    }

    public sealed class GenerationReport : ObservableObject
    {
        private GenerationAttempt[] rows = Array.Empty<GenerationAttempt>();
        private Func<bool> matches;
        private ICommand retry;
        private object parameter;

        public GenerationAttempt[] Rows => matches?.Invoke() == true ? rows : Array.Empty<GenerationAttempt>();
        public string Summary { get; private set; }
        public string RetryLabel { get; private set; }
        public ICommand Retry { get; }

        public GenerationReport()
        {
            Retry = new RelayCommand(() =>
            {
                if (CanRetry()) retry.Execute(parameter);
            }, CanRetry);
        }

        private bool CanRetry() => Rows.Length > 0 && retry.CanExecute(parameter);

        internal void Refresh()
        {
            OnPropertyChanged(nameof(Rows));
            CommandManager.InvalidateRequerySuggested();
        }

        internal Run Start(bool batch, Func<bool> sameTarget, ICommand command, object argument = null, string retryLabel = null)
        {
            matches = sameTarget;
            retry = command;
            parameter = argument;
            rows = Array.Empty<GenerationAttempt>();
            Refresh();
            return new Run(this, batch, retryLabel);
        }

        // ResponseRecord finalizes cancellation and transport errors on disposal.
        // Read the results after all requests have finished, including early exits.
        internal sealed class Run : IDisposable
        {
            private readonly GenerationReport report;
            private readonly bool batch;
            private readonly List<(ResponseRecord record, int attempt, int slot)> attempts = new();

            private readonly string retryLabel;

            internal Run(GenerationReport report, bool batch, string retryLabel)
            {
                this.report = report;
                this.retryLabel = retryLabel;
                this.batch = batch;
            }

            internal void Track(ResponseRecord record, int attempt, int slot = 0) =>
                attempts.Add((record, attempt, slot));

            internal void SetAddedSlot(int slot)
            {
                var last = attempts[^1];
                attempts[^1] = (last.record, last.attempt, slot);
            }

            public void Dispose()
            {
                var results = attempts.Select(a => new GenerationAttempt(a.record, a.attempt,
                    a.record.Result == "候補追加成功" ? a.slot : 0)).ToArray();
                report.rows = batch ? results.OrderByDescending(a => a.Failed).ToArray() : results;
                var failures = results.Count(a => a.Failed);
                var stopped = attempts.Count(a => a.record.Result == "中断");
                var successes = results.Length - failures - stopped;
                report.Summary = $"直近の{(batch ? "一括" : "単一セル")}生成　成功 {successes}案・失敗 {failures}件"
                    + (stopped > 0 ? $"・中断 {stopped}件" : "");
                report.RetryLabel = retryLabel ?? (batch ? "この交流の不足分を一括生成" : "不足分を再生成");
                report.OnPropertyChanged(nameof(Summary));
                report.OnPropertyChanged(nameof(RetryLabel));
                report.Refresh();
            }
        }

        internal static string CountLabel(DialoguePattern[] drafts)
        {
            if (drafts == null) return "";
            int filled = drafts.Count(d => !string.IsNullOrWhiteSpace(d.Text));
            return $"入力済み {filled}/{drafts.Length}案・残り{drafts.Length - filled}案";
        }
    }
}
