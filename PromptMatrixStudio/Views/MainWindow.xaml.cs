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
        public MainWindow() : this(new ViewModels.MainWindowModel()) { }

        public MainWindow(ViewModels.MainWindowModel model)
        {
            InitializeComponent();
            DataContext = model;
        }

        private void DeleteResponse(object sender, RoutedEventArgs e)
        {
            if (ResponseRows.SelectedItem is Models.ResponseRecord record)
                ((ViewModels.MainWindowModel)DataContext).ResponseHistory.Delete(record);
        }

        private void ClearResponseHistory(object sender, RoutedEventArgs e)
        {
            if (MessageBox.Show(this, "絞り込みで非表示の履歴も含め、すべての応答履歴を削除しますか？\n候補・採用済みの文章・画像は残ります。",
                "LLM応答履歴の全削除", MessageBoxButton.YesNo, MessageBoxImage.Warning, MessageBoxResult.No) == MessageBoxResult.Yes)
                ((ViewModels.MainWindowModel)DataContext).ResponseHistory.ClearAll();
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

        private void OpenExportIssue(object sender, RoutedEventArgs e)
        {
            if (sender is FrameworkElement { DataContext: ViewModels.ExportCellIssue issue }
                && DataContext is ViewModels.MainWindowModel model && model.DataExport.TryOpenIssue(issue))
                MatrixTab.IsSelected = true;
        }
    }
}
