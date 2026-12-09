using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;

namespace PromptMatrixStudio.ViewModels
{
    public class FeaturePromptChoice : ObservableObject
    {
        private readonly CellPromptSettings settings;
        public Feature Feature { get; }

        public FeaturePromptChoice(Feature feature, CellPromptSettings settings)
        {
            Feature = feature;
            this.settings = settings;
        }

        public bool Included
        {
            get => !settings.ExcludedFeatureIds.Contains(Feature.Id);
            set
            {
                if (Included == value) return;
                if (value) settings.ExcludedFeatureIds.Remove(Feature.Id);
                else settings.ExcludedFeatureIds.Add(Feature.Id);
                OnPropertyChanged();
            }
        }
    }
}
