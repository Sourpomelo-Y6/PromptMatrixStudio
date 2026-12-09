using PromptMatrixStudio.Common;

namespace PromptMatrixStudio.Models
{
    public class CellPromptSettings : ObservableObject
    {
        public System.Collections.ObjectModel.ObservableCollection<string> ExcludedFeatureIds { get; set; } =
            new System.Collections.ObjectModel.ObservableCollection<string>();

        private bool includeCommon = true;
        private bool includeHair = true;
        private bool includeEyes = true;
        private bool includeChest = true;
        private bool includeBody = true;

        public bool IncludeCommon
        {
            get => includeCommon;
            set { if (includeCommon == value) return; includeCommon = value; OnPropertyChanged(); }
        }
        public bool IncludeHair
        {
            get => includeHair;
            set { if (includeHair == value) return; includeHair = value; OnPropertyChanged(); }
        }
        public bool IncludeEyes
        {
            get => includeEyes;
            set { if (includeEyes == value) return; includeEyes = value; OnPropertyChanged(); }
        }
        public bool IncludeChest
        {
            get => includeChest;
            set { if (includeChest == value) return; includeChest = value; OnPropertyChanged(); }
        }
        public bool IncludeBody
        {
            get => includeBody;
            set { if (includeBody == value) return; includeBody = value; OnPropertyChanged(); }
        }
    }
}
