using PromptMatrixStudio.ViewModels;
using System.Windows;

namespace PromptMatrixStudio.Views
{
    public partial class BatchReferenceWindow : Window
    {
        public BatchReferenceWindow(BatchReferencePreview[] previews)
        {
            InitializeComponent();
            DataContext = previews;
            if (previews.Length == 1 && previews[0].SettingsPath != null)
            {
                Guidance.Text = "従業員のセリフの空欄だけを生成します。開始時に参考文設定を保存し、生成した候補は1案ごとに保存します。";
                StartBatch.Visibility = Visibility.Visible;
                if (previews[0].NeedsConfirmation) ConfirmChanges.Visibility = Visibility.Visible;
            }
        }

        private void StartGeneration(object sender, RoutedEventArgs e)
        {
            DialogResult = true;
        }
    }
}
