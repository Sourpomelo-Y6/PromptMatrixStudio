using PromptMatrixStudio.Common;
using System;
using System.Linq;

namespace PromptMatrixStudio.Models
{
    public class NarrationSet : ObservableObject
    {
        public DialoguePattern[] Drafts { get; set; } =
            new[] { new DialoguePattern(), new DialoguePattern(), new DialoguePattern() };

        private string[] adopted = Array.Empty<string>();
        public string[] Adopted
        {
            get => adopted;
            set { adopted = value; OnPropertyChanged(); }
        }

        public bool IsValid() => Drafts?.Length == 3 && Drafts.All(d => d != null)
            && Adopted != null && (Adopted.Length == 0 || Adopted.Length == 1 || Adopted.Length == 3)
            && Adopted.All(s => !string.IsNullOrWhiteSpace(s))
            && Adopted.Select(s => s.Trim()).Distinct().Count() == Adopted.Length;
    }
}
