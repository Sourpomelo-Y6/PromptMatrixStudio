using PromptMatrixStudio.Common;

namespace PromptMatrixStudio.Models
{
    public class CellText : ObservableObject
    {
        public string CharacterId { get; set; }
        public string InteractionId { get; set; }
        public string ActionId { get; set; }
        public string ReactionId { get; set; }
        private string dialogue = "";
        private string narration = "";
        public string Dialogue { get => dialogue; set { dialogue = value; OnPropertyChanged(); } }
        public string Narration { get => narration; set { narration = value; OnPropertyChanged(); } }
    }
}
