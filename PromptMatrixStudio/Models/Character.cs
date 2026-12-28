using PromptMatrixStudio.Common;

namespace PromptMatrixStudio.Models
{
    public partial class Character : ObservableObject
    {
        public System.Collections.ObjectModel.ObservableCollection<string> FeatureIds { get; set; } =
            new System.Collections.ObjectModel.ObservableCollection<string>();

        public System.Collections.ObjectModel.ObservableCollection<string> PreferredFeatureIds { get; set; } =
            new System.Collections.ObjectModel.ObservableCollection<string>();

        public const string EmployeeType = "employee";
        public const string CustomerOrPlayerType = "customer_or_player";
        public const string CustomerRole = "customer";
        public const string PlayerRole = "player";

        // Versions 1–3 share one partner type. Only studio data records the specific role.
        private string characterType = EmployeeType;
        public string CharacterType
        {
            get => characterType;
            set
            {
                if (characterType == value) return;
                characterType = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(StudioRole));
            }
        }

        [System.Text.Json.Serialization.JsonIgnore(Condition = System.Text.Json.Serialization.JsonIgnoreCondition.WhenWritingNull)]
        [System.Text.Json.Serialization.JsonInclude]
        public string PartnerRole { get; private set; }

        [System.Text.Json.Serialization.JsonIgnore]
        public string StudioRole
        {
            get => PartnerRole ?? CharacterType;
            set
            {
                if (value == StudioRole || (value != EmployeeType && value != CustomerRole && value != PlayerRole)) return;
                characterType = value == EmployeeType ? EmployeeType : CustomerOrPlayerType;
                PartnerRole = value == EmployeeType ? null : value;
                OnPropertyChanged(nameof(CharacterType));
                OnPropertyChanged(nameof(PartnerRole));
                OnPropertyChanged();
            }
        }

        public bool HasValidRole() => IsValidType(CharacterType) &&
            (PartnerRole == null || (CharacterType == CustomerOrPlayerType &&
                (PartnerRole == CustomerRole || PartnerRole == PlayerRole)));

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
