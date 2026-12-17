using PromptMatrixStudio.ViewModels;
using System.Windows;
using System.Windows.Controls;

namespace PromptMatrixStudio.Views
{
    public sealed class ConfirmButton : Button
    {
        public string Prompt { get; set; }

        protected override void OnClick()
        {
            if (DataContext is TextEditorModel editor && (editor.IsEmployee || Command == editor.Regenerate) &&
                MessageBox.Show(Window.GetWindow(this), Prompt, editor.GenerateParameter?.Title ?? (editor.IsEmployee ? "従業員のセリフ" : "客・プレイヤーのセリフ"),
                    MessageBoxButton.YesNo, MessageBoxImage.Question, MessageBoxResult.No) != MessageBoxResult.Yes) return;
            base.OnClick();
        }
    }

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
