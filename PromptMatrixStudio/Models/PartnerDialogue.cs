using PromptMatrixStudio.Common;
using System;

namespace PromptMatrixStudio.Models
{
    public class PartnerDialogue : ObservableObject
    {
        public string PartnerId { get; set; }
        public string InteractionId { get; set; }
        public string ActionId { get; set; }
        public string ReactionId { get; set; }
        public string TextInstruction { get; set; } = string.Empty;
        public DialoguePattern[] Drafts { get; set; } =
            new[] { new DialoguePattern(), new DialoguePattern(), new DialoguePattern() };

        private string[] adopted = Array.Empty<string>();
        public string[] Adopted
        {
            get => adopted;
            set { adopted = value; OnPropertyChanged(); }
        }
    }
}
