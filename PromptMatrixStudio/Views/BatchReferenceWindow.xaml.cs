using PromptMatrixStudio.ViewModels;
using System.Linq;
using System.Windows;

namespace PromptMatrixStudio.Views
{
    public partial class BatchReferenceWindow : Window
    {
        internal static async System.Threading.Tasks.Task ReviewAsync(Window owner, MainWindowModel model,
            string mode, TextBatchMode generationMode)
        {
            var previews = mode == "Partner" ? model.PartnerDialogue.PreviewBatchReferences()
                : model.InteractionText.PreviewBatchReferences(mode == "Narration");
            if (previews.Length == 0)
            {
                MessageBox.Show(owner, "生成中の処理が終了してから、対象の人物と交流を選択してください。");
                return;
            }
            foreach (var preview in previews) preview.Mode = generationMode;
            var window = new BatchReferenceWindow(previews) { Owner = owner };
            if (window.ShowDialog() != true) return;
            if (mode == "Partner") await model.PartnerDialogue.GenerateReferenceBatchAsync(previews[0]);
            else if (mode == "Narration") await model.InteractionText.GenerateNarrationReferenceBatchAsync(previews);
            else await model.InteractionText.GenerateReferenceBatchAsync(previews[0]);
        }

        public BatchReferenceWindow(BatchReferencePreview[] previews)
        {
            InitializeComponent();
            DataContext = previews;
            Scope.SelectedIndex = (int)previews[0].Mode;
            Scope.SelectionChanged += (_, _) =>
            {
                foreach (var preview in previews) preview.Mode = (TextBatchMode)Scope.SelectedIndex;
            };
            void Refresh()
            {
                Guidance.Text = previews[0].Mode switch
                {
                    TextBatchMode.Regenerate => "手入力を含む元の候補を退避し、成功した案だけを置き換えます。採用内容・画像は変わりません。",
                    TextBatchMode.Resume => "種類ごとに前回の再生成開始時と同じ本文の枠だけを再開します。更新済み・変更済みの枠は除きます。",
                    _ => "空欄だけを生成します。設定は開始時に、候補は1案ごとに保存します。"
                };
                StartBatch.Content = previews[0].Replacing ? "再生成の内容を確認" : "この設定で一括生成・再開";
                StartBatch.IsEnabled = BatchReferencePreview.CanRun(previews);
                var pending = previews.FirstOrDefault(p => !p.Ready);
                BatchNotice.Text = pending != null ? pending.Title + " の設定を確認してください。"
                    : previews.Length > 1 ? "両タブの生成予定　" + string.Join(" ／ ", previews.Select(p =>
                        (p.BeforeSpeech == true ? "発言前の描写 " : "発言後の描写 ") + p.Rows.Where(r => !r.Held).Sum(r => r.Missing) + "案"))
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
            var plans = (BatchReferencePreview[])DataContext;
            if (plans[0].Replacing)
            {
                var summary = string.Join("\n", plans.Select(p => p.Title + "\n" + p.Summary));
                var message = summary + "\n\n手入力を含む入力済みの候補を " + plans.Sum(p => p.ReplacementCount)
                    + " 案置き換える予定です。採用内容は保持します。開始しますか？";
                if (MessageBox.Show(this, message, Scope.Text, MessageBoxButton.YesNo,
                    MessageBoxImage.Warning, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            }
            DialogResult = true;
        }
    }
}
