using System;
using System.Collections.ObjectModel;
using PromptMatrixStudio.Models;
using System.Threading;
using System.Windows.Data;

namespace PromptMatrixStudio.ViewModels
{
    public sealed class ResponseHistoryModel
    {
        private readonly ObservableCollection<ResponseRecord> records = new();
        public ListCollectionView Items { get; }
        public bool FailuresOnly
        {
            get => Items.Filter != null;
            set => Items.Filter = value ? item => ((ResponseRecord)item).Failed : null;
        }

        public ResponseHistoryModel()
        {
            Items = new ListCollectionView(records);
        }

        internal ResponseRecord Begin(string model, string kind, string person, string scene, CancellationToken token)
            => new(model, kind, person, scene, token, Add);

        private void Add(ResponseRecord record)
        {
            int index = 0;
            while (index < records.Count && records[index].Started > record.Started) index++;
            records.Insert(index, record);
        }
    }
}
