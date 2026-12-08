using PromptMatrixStudio.Common;

namespace PromptMatrixStudio.Models
{
    public class Character : ObservableObject
    {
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
