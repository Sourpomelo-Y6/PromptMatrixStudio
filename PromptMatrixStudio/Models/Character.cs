using PromptMatrixStudio.Common;

namespace PromptMatrixStudio.Models
{
    public class Character : ObservableObject
    {
        public System.Collections.ObjectModel.ObservableCollection<string> FeatureIds { get; set; } =
            new System.Collections.ObjectModel.ObservableCollection<string>();

        public System.Collections.ObjectModel.ObservableCollection<string> PreferredFeatureIds { get; set; } =
            new System.Collections.ObjectModel.ObservableCollection<string>();

        public const string EmployeeType = "employee";
        public const string CustomerOrPlayerType = "customer_or_player";
        private string characterType = EmployeeType;
        public string CharacterType
        {
            get => characterType;
            set
            {
                if (characterType == value) return;
                characterType = value;
                OnPropertyChanged();
            }
        }

        public static bool IsValidType(string value) =>
            value == EmployeeType || value == CustomerOrPlayerType;

        private string prompt = "";
        public string Prompt { get => prompt; set { prompt = value; OnPropertyChanged(); } }
        private string hairPrompt = "";
        public string HairPrompt
        {
            get => hairPrompt;
            set
            {
                if (hairPrompt == value) return;
                hairPrompt = value;
                OnPropertyChanged();
            }
        }

        private string eyesPrompt = "";
        public string EyesPrompt
        {
            get => eyesPrompt;
            set
            {
                if (eyesPrompt == value) return;
                eyesPrompt = value;
                OnPropertyChanged();
            }
        }

        private string chestPrompt = "";
        public string ChestPrompt
        {
            get => chestPrompt;
            set
            {
                if (chestPrompt == value) return;
                chestPrompt = value;
                OnPropertyChanged();
            }
        }

        private string bodyPrompt = "";
        public string BodyPrompt
        {
            get => bodyPrompt;
            set
            {
                if (bodyPrompt == value) return;
                bodyPrompt = value;
                OnPropertyChanged();
            }
        }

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
