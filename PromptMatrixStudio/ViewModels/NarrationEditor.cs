using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Linq;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public class NarrationEditor : ObservableObject
    {
        private readonly NarrationSet set;
        private string message;
        public bool BeforeSpeech { get; }
        public string Title => BeforeSpeech ? "地の文（従業員の発言前）" : "描写文（従業員の発言後）";
        public DialoguePattern[] Drafts => set.Drafts;
        public string[] Adopted => set.Adopted;
        public string Message { get => message; internal set { message = value; OnPropertyChanged(); } }
        public ICommand AdoptOne { get; }
        public ICommand AdoptThree { get; }
        public ICommand ClearAdoption { get; }

        public NarrationEditor(bool beforeSpeech, NarrationSet set)
        {
            BeforeSpeech = beforeSpeech;
            this.set = set;
            AdoptOne = new RelayCommand<DialoguePattern>(draft => Adopt(new[] { draft.Text.Trim() }),
                draft => draft != null && Drafts.Contains(draft) && !string.IsNullOrWhiteSpace(draft.Text));
            AdoptThree = new RelayCommand(() =>
            {
                var lines = Drafts.Select(draft => draft.Text?.Trim()).ToArray();
                if (lines.Any(string.IsNullOrWhiteSpace) || lines.Distinct().Count() != 3)
                    Message = "異なる文章を3案入力してください。";
                else Adopt(lines);
            });
            ClearAdoption = new RelayCommand(() => Adopt(Array.Empty<string>()), () => Adopted.Length > 0);
        }

        private void Adopt(string[] lines)
        {
            set.Adopted = lines;
            OnPropertyChanged(nameof(Adopted));
            Message = lines.Length == 0 ? "採用を解除しました。" : $"{lines.Length}案を採用しました。";
        }
    }
}
