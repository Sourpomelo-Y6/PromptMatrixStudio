using PromptMatrixStudio.Common;
using System;
using System.Linq;
using System.Collections.ObjectModel;

namespace PromptMatrixStudio.Models
{
    public sealed class TextPatterns : ObservableCollection<DialoguePattern>
    {
        public DialoguePattern AddText(string text)
        {
            if (string.IsNullOrWhiteSpace(text)) return null;
            var value = text.Trim();
            var existing = this.FirstOrDefault(p => p.Text?.Trim() == value);
            if (existing != null) return existing;

            var pattern = this.FirstOrDefault(p => string.IsNullOrWhiteSpace(p.Text));
            if (pattern == null)
            {
                pattern = new DialoguePattern { Text = value };
                Add(pattern);
            }
            else pattern.Text = value;
            return pattern;
        }
    }

    public abstract class TextVariantSet : ObservableObject
    {
        public string TextInstruction { get; set; } = "";
        private TextPatterns patterns = new();
        private bool patternsSpecified;
        public TextPatterns Patterns
        {
            get => patterns;
            set { patterns = value; patternsSpecified = true; }
        }

        // Only old records lack the property. An explicitly saved [] must stay empty.
        internal void ImportLegacyPatterns()
        {
            if (patternsSpecified) return;
            foreach (var line in Adopted) Patterns.AddText(line);
            patternsSpecified = true;
        }

        public DialoguePattern[] Drafts { get; set; } =
            new[] { new DialoguePattern(), new DialoguePattern(), new DialoguePattern() };

        private string[] adopted = Array.Empty<string>();
        public string[] Adopted
        {
            get => adopted;
            set { adopted = value; OnPropertyChanged(); }
        }

        public bool IsValid() => Patterns != null && Patterns.All(p => p != null)
            && Drafts?.Length == 3 && Drafts.All(d => d != null)
            && Adopted != null && (Adopted.Length == 0 || Adopted.Length == 1 || Adopted.Length == 3)
            && Adopted.All(s => !string.IsNullOrWhiteSpace(s))
            && Adopted.Select(s => s.Trim()).Distinct().Count() == Adopted.Length;
    }
}
