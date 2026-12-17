using PromptMatrixStudio.Models;
using PromptMatrixStudio.ViewModels;
using System.Linq;
using System.Windows;

namespace PromptMatrixStudio.Views
{
    public partial class LegacyNarrationWindow : Window
    {
        private sealed class Row
        {
            public string Label { get; init; }
            public string Dialogue { get; init; }
            public string Narration { get; set; }
        }

        private readonly ImageGalleryModel gallery;
        private readonly AdoptedScene original;
        private readonly Row[] rows;

        public LegacyNarrationWindow(MainWindowModel model, AdoptedScene scene)
        {
            InitializeComponent();
            gallery = model.ImageGallery;
            original = scene;
            CellLabel.Text = model.DataExport.CellDescription;
            rows = Enumerable.Range(0, scene.TextCount).Select(i => new Row
            {
                Label = $"{i + 1}案目の発言後の描写",
                Dialogue = i == 0 ? scene.Dialogue : scene.AdditionalText[i - 1].EmployeeDialogue,
                Narration = i == 0 ? scene.Narration : scene.AdditionalText[i - 1].Narration
            }).ToArray();
            Rows.ItemsSource = rows;
        }

        private void SaveNarrations(object sender, RoutedEventArgs e)
        {
            if (gallery.TryReadoptNarrations(original, rows.Select(row => row.Narration).ToArray()))
                DialogResult = true;
            else
                Feedback.Text = gallery.AdoptionMessage;
        }
    }
}
