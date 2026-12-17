using PromptMatrixStudio.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace PromptMatrixStudio.Views
{
    public partial class TextEditor : UserControl
    {
        public TextEditor() => InitializeComponent();

        private async void Review(object sender, RoutedEventArgs e)
        {
            if (DataContext is not TextEditorModel editor) return;
            var mode = ((Button)sender).Tag as string == "Regenerate" ? TextBatchMode.Regenerate : TextBatchMode.Missing;
            await BatchReferenceWindow.ReviewAsync(Window.GetWindow(this), editor.Owner, editor.BatchKind, mode);
        }

        private void ChooseReference(object sender, RoutedEventArgs e)
        {
            if (DataContext is not TextEditorModel editor) return;
            var slot = (DialogueReference)((Button)sender).DataContext;
            var picker = new ReferenceWindow(slot, editor.Source.ReferenceOptions(slot)) { Owner = Window.GetWindow(this) };
            if (picker.ShowDialog() == true && !editor.Source.SelectReference(slot, picker.Selection))
                MessageBox.Show(Window.GetWindow(this), "参考元が変更されました。もう一度選択してください。");
        }
    }
}
