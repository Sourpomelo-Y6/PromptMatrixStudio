using PromptMatrixStudio.ViewModels;
using System;
using System.Linq;
using System.Windows;
using System.Windows.Controls;

namespace PromptMatrixStudio.Views
{
    public partial class ReferenceWindow : Window
    {
        private readonly ReferenceLine[] options;
        public ReferenceLine Selection => Lines.SelectedItem as ReferenceLine;

        public ReferenceWindow(DialogueReference slot, ReferenceLine[] options)
        {
            InitializeComponent();
            this.options = options;
            Title = slot.Label + "を選択";
            RefreshList();
            Lines.SelectedItem = slot.Selected;
            if (Selection != null) Lines.ScrollIntoView(Selection);
        }

        private void FilterLines(object sender, TextChangedEventArgs e) => RefreshList();

        private void RefreshList()
        {
            var query = Search.Text.Trim();
            var matches = options.Where(line => line.Source.Contains(query, StringComparison.OrdinalIgnoreCase)
                || line.Text.Contains(query, StringComparison.OrdinalIgnoreCase)).ToArray();
            Lines.ItemsSource = matches;
            CountLabel.Text = matches.Length == 0 ? "該当する文章がありません。" :
                $"{matches.Length} 件（先頭 {matches.Count(line => line.SameScene)} 件が同じ場面）";
        }

        private void LineChanged(object sender, SelectionChangedEventArgs e) => Choose.IsEnabled = Selection != null;
        private void AcceptLine(object sender, RoutedEventArgs e) => DialogResult = Selection != null;
    }
}
