using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading;
using System.Windows.Data;

namespace PromptMatrixStudio.ViewModels
{
    public sealed partial class ResponseHistoryModel : ObservableObject
    {
        private readonly ObservableCollection<ResponseRecord> records;
        private readonly string path;
        private readonly bool loadFailed;
        private bool needsRewrite;
        private string warning = "";
        private ResponseRecord selected;
        public ResponseRecord Selected
        {
            get => selected;
            set
            {
                if (selected == value) return;
                selected = value;
                EditedText = "";
                OnPropertyChanged();
                OnPropertyChanged(nameof(CanDelete));
                RefreshDestination();
            }
        }
        public bool CanClear => !loadFailed && records.Count > 0;
        public bool CanDelete => !loadFailed && Selected != null;
        public string Header => Warning.Length == 0 ? "LLM応答履歴" : "LLM応答履歴 ⚠";

        public string Warning
        {
            get => warning;
            private set { warning = value; OnPropertyChanged(); OnPropertyChanged(nameof(Header)); }
        }

        public ListCollectionView Items { get; }
        public bool FailuresOnly
        {
            get => Items.Filter != null;
            set => Items.Filter = value ? item => ((ResponseRecord)item).Failed : null;
        }

        internal ResponseHistoryModel(MainWindowModel owner, string path)
        {
            this.owner = owner;
            this.path = StudioStorage.ResolveDataFile(path);
            var loaded = new List<ResponseRecord>();
            try
            {
                foreach (var line in File.ReadLines(this.path))
                {
                    if (string.IsNullOrWhiteSpace(line)) continue;
                    try
                    {
                        var record = JsonSerializer.Deserialize<ResponseRecord>(line);
                        if (record?.Result == null) throw new JsonException();
                        loaded.Add(record);
                    }
                    catch (JsonException) { loadFailed = true; }
                }
            }
            catch (FileNotFoundException) { }
            catch (DirectoryNotFoundException) { }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                loadFailed = true;
            }
            records = new ObservableCollection<ResponseRecord>(loaded.OrderByDescending(r => r.Started));
            Items = new ListCollectionView(records);
            records.CollectionChanged += (_, _) => OnPropertyChanged(nameof(CanClear));
            if (loadFailed)
                Warning = "履歴を完全に読み込めません。元ファイル保護のため保存・削除を停止しています。新しい応答は終了前にコピーしてください。";
        }

        internal ResponseRecord Begin(string model, string kind, string person, string scene, bool batch,
            string personId, string interactionId, string actionId, string reactionId, CancellationToken token)
            => new(model, kind, person, scene, batch, personId, interactionId, actionId, reactionId, token, Add)
            { TimeoutSeconds = owner.Settings.TimeoutSeconds };

        internal bool SelectFailure(Guid sessionId)
        {
            var failure = records.FirstOrDefault(r => r.SessionId == sessionId && r.Failed);
            if (failure == null) return false;
            Selected = failure;
            return true;
        }

        private void Add(ResponseRecord record)
        {
            int index = 0;
            while (index < records.Count && records[index].Started > record.Started) index++;
            records.Insert(index, record);
            if (loadFailed) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(path));
                // Append one completed request. Repair a failed append from memory on the next save.
                if (needsRewrite) Rewrite(records);
                else File.AppendAllText(path, JsonSerializer.Serialize(record) + Environment.NewLine);
                Warning = "";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                needsRewrite = true;
                Warning = "履歴を保存できません。未保存の原文は終了前にコピーしてください。" + ex.Message;
            }
        }

        private void Rewrite(IEnumerable<ResponseRecord> remaining)
        {
            var temp = StudioStorage.ResolveDataFile(path + "." + Guid.NewGuid().ToString("N") + ".tmp");
            try
            {
                File.WriteAllLines(temp, remaining.Select(record => JsonSerializer.Serialize(record)));
                File.Move(temp, path, true);
                needsRewrite = false;
            }
            finally
            {
                if (File.Exists(temp)) File.Delete(temp);
            }
        }

        public void Delete(ResponseRecord selected)
        {
            if (selected != null && records.Contains(selected)) Remove(selected);
        }

        public void ClearAll() => Remove(null);

        private void Remove(ResponseRecord selected)
        {
            if (!CanClear) return;
            try
            {
                if (selected == null)
                {
                    File.Delete(path);
                    Selected = null;
                    records.Clear();
                    needsRewrite = false;
                }
                else
                {
                    Rewrite(records.Where(r => r != selected));
                    if (Selected == selected) Selected = null;
                    records.Remove(selected);
                }
                Warning = "";
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                Warning = "履歴を削除できません。" + ex.Message;
            }
        }
    }
}
