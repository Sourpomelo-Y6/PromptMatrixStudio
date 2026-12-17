using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public partial class ImageGalleryModel
    {
        private CellText currentText;
        private DialoguePattern selectedDialogue;
        private string adoptionMessage;

        public DialoguePattern SelectedDialogue
        {
            get => selectedDialogue;
            set
            {
                if (selectedDialogue != null) selectedDialogue.PropertyChanged -= DialogueChanged;
                selectedDialogue = value;
                if (selectedDialogue != null) selectedDialogue.PropertyChanged += DialogueChanged;
                OnPropertyChanged();
                UpdateAdoptionCommands();
            }
        }
        public AdoptedScene Adoption => currentText?.Adoption;
        public string AdoptionStatus => Adoption == null ? "このセルは未採用です。"
            : Candidates.Any(item => item.Candidate.Id == Adoption.CandidateId)
                ? "このセルの採用済み画像・文章"
                : "採用済みの文章を保持しています。採用画像を一覧で確認できません。";
        public string AdoptionMessage
        {
            get => adoptionMessage;
            private set { adoptionMessage = value; OnPropertyChanged(); }
        }
        public bool CanAdopt => owner.InteractionText.CanEdit && SelectedCandidate != null && Preview != null
            && currentText != null && SelectedDialogue != null && currentText.Dialogues.Contains(SelectedDialogue)
            && !string.IsNullOrWhiteSpace(SelectedDialogue.Text);
        public bool CanRelease => owner.InteractionText.CanEdit && Adoption != null;
        internal ICommand AdoptPatterns { get; private set; }
        public ICommand AdoptCandidate { get; private set; }
        public ICommand AdoptThreeDrafts { get; private set; }
        public ICommand ReleaseAdoption { get; private set; }

        private void InitializeAdoption()
        {
            AdoptPatterns = new RelayCommand<string[]>(lines =>
            {
                if (!AdoptPatterns.CanExecute(lines)) return;
                if (lines.Length == 0) TryReleaseAdoption();
                else TryAdoptPatterns(lines);
            }, lines => owner.InteractionText.CanEditEmployee && currentText == owner.InteractionText.EmployeeCell
                && lines != null && (lines.Length == 0 ? CanRelease : lines.Length is 1 or 3
                    && Preview != null && SelectedCandidate != null && !lines.Any(string.IsNullOrWhiteSpace)
                    && lines.Select(s => s.Trim()).Distinct().Count() == lines.Length));
            AdoptCandidate = new RelayCommand(() => TryAdopt(), () => CanAdopt);
            AdoptThreeDrafts = new RelayCommand(() => TryAdoptThreeDrafts(),
                () => owner.InteractionText.CanEdit && Preview != null && currentText?.TextDrafts.Count == 3);
            ReleaseAdoption = new RelayCommand(() => TryReleaseAdoption(), () => CanRelease);
            owner.InteractionText.PropertyChanged += (sender, args) =>
            {
                if (args.PropertyName == nameof(InteractionTextModel.Current)) BindCurrentText();
            };
            BindCurrentText();
        }

        private void BindCurrentText()
        {
            if (currentText != null)
            {
                currentText.PropertyChanged -= TextChanged;
                currentText.Dialogues.CollectionChanged -= DialoguesChanged;
            }
            currentText = owner.InteractionText.Current;
            if (currentText != null)
            {
                currentText.PropertyChanged += TextChanged;
                currentText.Dialogues.CollectionChanged += DialoguesChanged;
            }
            SelectedDialogue = currentText?.Dialogues.FirstOrDefault();
            AdoptionMessage = "";
            RefreshAdoption();
        }

        private void TextChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(CellText.Adoption)) RefreshAdoption();
            UpdateAdoptionCommands();
        }

        private void DialoguesChanged(object sender, NotifyCollectionChangedEventArgs e)
        {
            if (currentText == null || SelectedDialogue == null || !currentText.Dialogues.Contains(SelectedDialogue))
                SelectedDialogue = currentText?.Dialogues.FirstOrDefault();
            UpdateAdoptionCommands();
        }

        private void DialogueChanged(object sender, PropertyChangedEventArgs e) => UpdateAdoptionCommands();

        private void UpdateAdoptionCommands()
        {
            OnPropertyChanged(nameof(CanAdopt));
            OnPropertyChanged(nameof(CanRelease));
            CommandManager.InvalidateRequerySuggested();
        }

        private void RefreshAdoption()
        {
            foreach (var item in Candidates) item.IsAdopted = item.Candidate.Id == Adoption?.CandidateId;
            OnPropertyChanged(nameof(Adoption));
            OnPropertyChanged(nameof(AdoptionStatus));
            UpdateAdoptionCommands();
        }

        public bool TryAdopt() => TryAdopt(null);

        public bool TryAdoptThreeDrafts()
        {
            var drafts = currentText?.TextDrafts.ToArray();
            if (drafts == null || drafts.Length != 3 || drafts.Any(draft => !draft.HasEmployeeDialogue)
                || drafts.Select(draft => draft.EmployeeDialogue.Trim()).Distinct(StringComparer.Ordinal).Count() != 3)
            {
                AdoptionMessage = "異なる従業員のセリフを3案入力してください。";
                return false;
            }

            return TryAdopt(drafts.Select(draft => new SceneTextDraft
            {
                Id = draft.Id,
                CustomerDialogue = draft.CustomerDialogue,
                PlayerDialogue = draft.PlayerDialogue,
                PreDialogueNarration = draft.PreDialogueNarration,
                EmployeeDialogue = draft.EmployeeDialogue,
                Narration = draft.Narration
            }).ToArray());
        }

        private bool TryAdoptPatterns(string[] lines)
        {
            // Keep legacy fields in their existing variant positions when replacing dialogue.
            var previous = Adoption;
            var first = new SceneTextDraft
            {
                EmployeeDialogue = lines[0],
                CustomerDialogue = previous == null ? currentText.CustomerDialogue : previous.CustomerDialogue,
                PlayerDialogue = previous == null ? currentText.PlayerDialogue : previous.PlayerDialogue,
                PreDialogueNarration = previous == null ? currentText.PreDialogueNarration : previous.PreDialogueNarration,
                Narration = previous == null ? currentText.Narration : previous.Narration
            };
            var drafts = new[] { first }.Concat(lines.Skip(1).Select((line, i) =>
                (previous?.AdditionalText?.ElementAtOrDefault(i) ?? new SceneTextDraft()).WithEmployeeDialogue(line)));
            return TryAdopt(drafts.ToArray());
        }

        private bool TryAdopt(SceneTextDraft[] drafts)
        {
            if (drafts == null ? !CanAdopt : !owner.InteractionText.CanEdit || SelectedCandidate == null || Preview == null)
            {
                AdoptionMessage = "表示できる画像と、「従業員のセリフ」で登録したパターンを選んでください。";
                return false;
            }
            var candidate = SelectedCandidate.Candidate;
            if (candidate.CharacterId != currentText.CharacterId || candidate.InteractionId != currentText.InteractionId
                || candidate.ActionId != currentText.ActionId || candidate.ReactionId != currentText.ReactionId)
            {
                AdoptionMessage = "選択セルと画像が一致しません。候補を再読込してください。";
                return false;
            }
            try
            {
                // Recheck the file at adoption time so a stale preview cannot hide a missing image.
                LoadImage(storage.ImagePath(candidate), 1);
            }
            catch (Exception ex) when (IsImageError(ex))
            {
                AdoptionMessage = "採用画像を確認できません：" + ex.Message;
                return false;
            }
            return SaveAdoption(new AdoptedScene
            {
                CandidateId = candidate.Id,
                Dialogue = drafts == null ? SelectedDialogue.Text : drafts[0].EmployeeDialogue,
                Narration = drafts == null ? currentText.Narration : drafts[0].Narration,
                CustomerDialogue = drafts == null ? currentText.CustomerDialogue : drafts[0].CustomerDialogue,
                PlayerDialogue = drafts == null ? currentText.PlayerDialogue : drafts[0].PlayerDialogue,
                PreDialogueNarration = drafts == null ? currentText.PreDialogueNarration : drafts[0].PreDialogueNarration,
                AdditionalText = drafts?.Length == 3 ? drafts.Skip(1).ToArray() : null
            }, drafts?.Length != 3 ? "画像と文章の組を採用して保存しました。" : "選択画像と文章3案を採用して保存しました。");
        }

        public bool TryReadoptNarrations(AdoptedScene original, string[] values)
        {
            if (!CanRelease || Adoption != original || currentText != owner.InteractionText.Current
                || values?.Length != original.TextCount || original.AdditionalText?.Any(d => d == null) == true)
            {
                AdoptionMessage = "採用内容を確認できません。セルと採用案を選び直してください。";
                return false;
            }
            var next = new AdoptedScene
            {
                CandidateId = original.CandidateId,
                Dialogue = original.Dialogue,
                CustomerDialogue = original.CustomerDialogue,
                PlayerDialogue = original.PlayerDialogue,
                PreDialogueNarration = original.PreDialogueNarration,
                Narration = values[0],
                AdditionalText = original.AdditionalText?.Select((d, index) => d.WithNarration(values[index + 1])).ToArray()
            };
            bool changed = false;
            for (int i = 0; i < values.Length; i++)
            {
                var previous = i == 0 ? original.Narration : original.AdditionalText[i - 1].Narration;
                if (values[i] == previous) continue;
                if (string.IsNullOrWhiteSpace(values[i]))
                {
                    AdoptionMessage = $"{i + 1}案目の発言後の描写を空白に変更できません。";
                    return false;
                }
                changed = true;
            }
            if (!changed)
            {
                AdoptionMessage = "発言後の描写に変更がありません。";
                return false;
            }
            try
            {
                owner.DataExport.ReadAdoptedImage(new PackageCell
                {
                    CharacterId = currentText.CharacterId, InteractionId = currentText.InteractionId,
                    ActionId = currentText.ActionId, ReactionId = currentText.ReactionId
                }, original, out _);
            }
            catch (Exception ex) when (IsImageError(ex))
            {
                AdoptionMessage = "採用画像を確認できません：" + ex.Message;
                return false;
            }
            return SaveAdoption(next, "旧版用の発言後の描写を再採用して保存しました。");
        }

        public bool TryReleaseAdoption()
        {
            if (!CanRelease) return false;
            return SaveAdoption(null, "このセルの採用を解除して保存しました。");
        }

        private bool SaveAdoption(AdoptedScene next, string successMessage)
        {
            var entry = currentText;
            var previous = entry.Adoption;
            entry.Adoption = next;
            if (!owner.InteractionText.TrySave())
            {
                entry.Adoption = previous;
                AdoptionMessage = "採用設定を保存できません：" + owner.InteractionText.Message;
                RefreshAdoption();
                return false;
            }
            AdoptionMessage = successMessage;
            RefreshAdoption();
            return true;
        }
    }
}
