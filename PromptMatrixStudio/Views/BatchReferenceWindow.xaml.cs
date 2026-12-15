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
        }
    }
}
