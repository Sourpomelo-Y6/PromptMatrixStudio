using PromptMatrixStudio.Common;

namespace PromptMatrixStudio.Models
{
    public class Character : ObservableObject
    {
        private string prompt = "";
        public string Prompt { get => prompt; set { prompt = value; OnPropertyChanged(); } }
        public string Id { get; set; } = System.Guid.NewGuid().ToString("N");
        private string name = "新しいキャラクター";
        private string appearance = "";
        private string voice = "";
        private string description = "";

        public string Name { get => name; set { name = value; OnPropertyChanged(); } }
        public string Appearance { get => appearance; set { appearance = value; OnPropertyChanged(); } }
        public string Voice { get => voice; set { voice = value; OnPropertyChanged(); } }
        public string Description { get => description; set { description = value; OnPropertyChanged(); } }
    }
}
