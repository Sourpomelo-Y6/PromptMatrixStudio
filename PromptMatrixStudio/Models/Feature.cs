using PromptMatrixStudio.Common;
using System;

namespace PromptMatrixStudio.Models
{
    public class Feature : ObservableObject
    {
        public string Id { get; set; } = Guid.NewGuid().ToString("N");

        private string name = "新しい特徴";
        public string Name
        {
            get => name;
            set { name = value; OnPropertyChanged(); }
        }

        private string imagePrompt = "";
        public string ImagePrompt
        {
            get => imagePrompt;
            set { imagePrompt = value; OnPropertyChanged(); }
        }
    }
}
