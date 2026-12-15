using PromptMatrixStudio.Common;
using System.Collections.ObjectModel;
using System.Text.Json.Serialization;

namespace PromptMatrixStudio.Models
{
    public class DialoguePattern : ObservableObject
    {
        private string text = "";
        public string Text { get => text; set { text = value; OnPropertyChanged(); OnPropertyChanged(nameof(Status)); } }
        [JsonIgnore]
        public string Status => string.IsNullOrWhiteSpace(Text) ? "未生成" : "入力済み";
    }

    public class CellText : ObservableObject
    {
        public NarrationSet BeforeSpeech { get; set; } = new NarrationSet();
        public NarrationSet AfterSpeech { get; set; } = new NarrationSet();

        private AdoptedScene adoption;
        public AdoptedScene Adoption
        {
            get => adoption;
            set { adoption = value; OnPropertyChanged(); }
        }

        public CellPromptSettings PromptSettings { get; set; } = new CellPromptSettings();
        public string CharacterId { get; set; }
        public string InteractionId { get; set; }
        public string ActionId { get; set; }
        public string ReactionId { get; set; }
        public ObservableCollection<DialoguePattern> Dialogues { get; set; } = new ObservableCollection<DialoguePattern>();

        public string QueuedImageDraftId { get; set; }
        public string TextInstruction { get; set; } = "";
        public ObservableCollection<SceneTextDraft> TextDrafts { get; set; } = new ObservableCollection<SceneTextDraft>();

        private string legacyDialogue;
        // Read the original single-dialogue format without writing it again.
        [JsonPropertyName("Dialogue")]
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public string LegacyDialogue { get => null; set => legacyDialogue = value; }
        public void ImportLegacyDialogue()
        {
            if (Dialogues != null && Dialogues.Count == 0 && legacyDialogue != null)
                Dialogues.Add(new DialoguePattern { Text = legacyDialogue });
            legacyDialogue = null;
        }

        private string customerDialogue = "";
        public string CustomerDialogue { get => customerDialogue; set { customerDialogue = value; OnPropertyChanged(); } }

        private string playerDialogue = "";
        public string PlayerDialogue { get => playerDialogue; set { playerDialogue = value; OnPropertyChanged(); } }

        private string preDialogueNarration = "";
        public string PreDialogueNarration { get => preDialogueNarration; set { preDialogueNarration = value; OnPropertyChanged(); } }

        private string narration = "";
        public string Narration { get => narration; set { narration = value; OnPropertyChanged(); } }
    }
}
