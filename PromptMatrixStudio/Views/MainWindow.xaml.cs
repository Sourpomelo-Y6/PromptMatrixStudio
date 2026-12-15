using System;
using System.Collections.Generic;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Data;
using System.Windows.Documents;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Shapes;

namespace PromptMatrixStudio.Views
{
    /// <summary>
    /// MainWindow.xaml の相互作用ロジック
    /// </summary>
    public partial class MainWindow : Window
    {
        private void PreviewBatchReferences(object sender, RoutedEventArgs e) =>
            ReviewBatch((string)((Button)sender).Tag, ViewModels.TextBatchMode.Missing);

        private void ReviewRegeneration(object sender, RoutedEventArgs e) =>
            ReviewBatch((string)((Button)sender).Tag, ViewModels.TextBatchMode.Regenerate);

        private void ReviewEmployeeBatch(ViewModels.TextBatchMode mode) => ReviewBatch("Employee", mode);
        private void ReviewPartnerBatch(ViewModels.TextBatchMode mode) => ReviewBatch("Partner", mode);
        private void ReviewNarrationBatch(ViewModels.TextBatchMode mode) => ReviewBatch("Narration", mode);

        private async void ReviewBatch(string mode, ViewModels.TextBatchMode generationMode)
        {
            var model = (ViewModels.MainWindowModel)DataContext;
            var previews = mode == "Partner" ? model.PartnerDialogue.PreviewBatchReferences()
                : model.InteractionText.PreviewBatchReferences(mode == "Narration");
            if (previews.Length == 0)
            {
                MessageBox.Show(this, "生成中の処理が終了してから、対象の人物と交流を選択してください。");
                return;
            }
            foreach (var preview in previews) preview.Mode = generationMode;
            var window = new BatchReferenceWindow(previews) { Owner = this };
            if (window.ShowDialog() != true) return;
            if (mode == "Partner") await model.PartnerDialogue.GenerateReferenceBatchAsync(previews[0]);
            else if (mode == "Narration") await model.InteractionText.GenerateNarrationReferenceBatchAsync(previews);
            else await model.InteractionText.GenerateReferenceBatchAsync(previews[0]);
        }

        private void CopyResponseDetails(object sender, RoutedEventArgs e)
        {
            if (ResponseRows.SelectedItem is not Models.ResponseRecord record) return;
            try { Clipboard.SetText(record.Details); }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                MessageBox.Show(this, "クリップボードを使用できません。もう一度お試しください。");
            }
        }

        public MainWindow() : this(new ViewModels.MainWindowModel()) { }

        public MainWindow(ViewModels.MainWindowModel model)
        {
            InitializeComponent();
            DataContext = model;
            model.InteractionText.ReviewEmployeeBatch += ReviewEmployeeBatch;
            model.InteractionText.ReviewNarrationBatch += ReviewNarrationBatch;
            model.PartnerDialogue.ReviewPartnerBatch += ReviewPartnerBatch;
            Closed += (_, _) =>
            {
                model.InteractionText.ReviewEmployeeBatch -= ReviewEmployeeBatch;
                model.InteractionText.ReviewNarrationBatch -= ReviewNarrationBatch;
                model.PartnerDialogue.ReviewPartnerBatch -= ReviewPartnerBatch;
            };
        }

        private ViewModels.ResponseHistoryModel History => ((ViewModels.MainWindowModel)DataContext).ResponseHistory;

        private void HistoryTabSelected(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource == sender && DataContext is ViewModels.MainWindowModel)
                History.RefreshDestination();
        }

        private void OpenGenerationFailure(object sender, RoutedEventArgs e)
        {
            if (sender is not Button { DataContext: ViewModels.GenerationAttempt attempt }) return;
            if (!History.SelectFailure(attempt.SessionId))
            {
                MessageBox.Show(this, "該当する応答履歴は削除されています。");
                return;
            }
            HistoryTab.IsSelected = true;
            ResponseRows.ScrollIntoView(History.Selected);
        }

        private void EditResponseSelection(object sender, RoutedEventArgs e)
        {
            History.UseSelection(ResponseRaw.SelectedText);
            ResponseEditor.Focus();
        }

        private void AddResponseText(object sender, RoutedEventArgs e) => History.AddCandidate();

        private void OpenResponseSource(object sender, RoutedEventArgs e)
        {
            if (!History.OpenSource()) return;
            var tab = History.Selected.Kind switch
            {
                "従業員のセリフ" => EmployeeTab,
                "地の文" or "描写文" => NarrationTab,
                _ => PartnerTab
            };
            tab.IsSelected = true;
        }

        private void DeleteResponse(object sender, RoutedEventArgs e)
        {
            if (ResponseRows.SelectedItem is Models.ResponseRecord record)
                History.Delete(record);
        }

        private void ClearResponseHistory(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, "絞り込みで非表示の履歴も含め、すべての応答履歴を削除しますか？\n候補・採用済みの文章・画像は残ります。",
                "LLM応答履歴の全削除", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                History.ClearAll();
        }

        private void CombinationTabSelected(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource == sender && DataContext is ViewModels.MainWindowModel model)
                CombinationPanel.DataContext = new ViewModels.CombinationPreviewModel(model);
        }

        private void NarrationTabSelected(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource == sender && DataContext is ViewModels.MainWindowModel model)
                foreach (var editor in model.InteractionText.NarrationEditors) editor.RefreshLegacyLines();
        }

        private void PartnerTabSelected(object sender, RoutedEventArgs e)
        {
            if (e.OriginalSource == sender && DataContext is ViewModels.MainWindowModel model)
                model.PartnerDialogue.RefreshLegacyLines();
        }

        private void ChooseReference(object sender, RoutedEventArgs e)
        {
            var model = (ViewModels.IDialogueReferences)((Button)sender).Tag;
            var slot = (ViewModels.DialogueReference)((Button)sender).DataContext;
            var picker = new ReferenceWindow(slot, model.ReferenceOptions(slot)) { Owner = this };
            if (picker.ShowDialog() == true && !model.SelectReference(slot, picker.Selection))
                MessageBox.Show(this, "参考元が変更されました。もう一度選択してください。");
        }

        private void EditLegacyNarration(object sender, RoutedEventArgs e)
        {
            var model = (ViewModels.MainWindowModel)DataContext;
            if (sender is FrameworkElement { DataContext: ViewModels.ExportCellIssue issue }
                && !model.DataExport.TryOpenIssue(issue)) return;
            var scene = model.DataExport.Adoption;
            if (scene == null || scene.AdditionalText?.Any(d => d == null) == true)
            {
                MessageBox.Show(this, "採用案を確認できません。生成画像一覧で採用状態を確認してください。");
                return;
            }
            var editor = new LegacyNarrationWindow(model, scene) { Owner = this };
            if (editor.ShowDialog() == true && model.DataExport.AllIssues.Count > 0)
                model.DataExport.TryPrepareAll(false);
        }

        private void OpenExportIssue(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: ViewModels.ExportCellIssue issue }
                && DataContext is ViewModels.MainWindowModel model && model.DataExport.TryOpenIssue(issue))
                MatrixTab.IsSelected = true;
        }
    }
}
