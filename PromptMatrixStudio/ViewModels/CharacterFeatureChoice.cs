using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;

namespace PromptMatrixStudio.ViewModels
{
    public class CharacterFeatureChoice : ObservableObject
    {
        private readonly Character character;
        public Feature Feature { get; }

        public CharacterFeatureChoice(Character character, Feature feature)
        {
            this.character = character;
            Feature = feature;
        }

        public bool Preferred
        {
            get => character.PreferredFeatureIds.Contains(Feature.Id);
            set
            {
                if (Preferred == value) return;
                if (value) character.PreferredFeatureIds.Add(Feature.Id);
                else character.PreferredFeatureIds.Remove(Feature.Id);
                OnPropertyChanged();
            }
        }

        public bool Assigned
        {
            get => character.FeatureIds.Contains(Feature.Id);
            set
            {
                if (Assigned == value) return;
                if (value) character.FeatureIds.Add(Feature.Id);
                else character.FeatureIds.Remove(Feature.Id);
                OnPropertyChanged();
            }
        }
    }
}
