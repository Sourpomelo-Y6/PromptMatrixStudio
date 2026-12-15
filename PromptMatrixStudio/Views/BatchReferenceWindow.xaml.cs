using PromptMatrixStudio.ViewModels;
using System.Linq;
using System.Windows;

namespace PromptMatrixStudio.Views
{
    public partial class BatchReferenceWindow : Window
    {
        public BatchReferenceWindow(BatchReferencePreview[] previews)
        {
            InitializeComponent();
            DataContext = previews;
            void Refresh()
            {
                StartBatch.IsEnabled = BatchReferencePreview.CanRun(previews);
                var pending = previews.FirstOrDefault(p => !p.Ready);
                BatchNotice.Text = pending != null ? pending.Title + " の設定を確認してください。"
                    : previews.Length > 1 ? "両タブの生成予定　" + string.Join(" ／ ", previews.Select(p =>
                        (p.BeforeSpeech == true ? "地の文 " : "描写文 ") + p.Rows.Where(r => !r.Held).Sum(r => r.Missing) + "案"))
                    : "";
            }
            foreach (var preview in previews)
                preview.PropertyChanged += (_, args) =>
                {
                    if (args.PropertyName == nameof(preview.CanStart)) Refresh();
                };
            Refresh();
        }

        private void StartGeneration(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }
    }
}
