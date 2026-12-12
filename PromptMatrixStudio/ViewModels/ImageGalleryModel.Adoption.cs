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
            && !string.IsNullOrWhiteSpace(SelectedDialogue.Text) && !string.IsNullOrWhiteSpace(currentText.Narration);
        public bool CanRelease => owner.InteractionText.CanEdit && Adoption != null;
        public ICommand AdoptCandidate { get; private set; }
        public ICommand AdoptThreeDrafts { get; private set; }
        public ICommand ReleaseAdoption { get; private set; }

        private void InitializeAdoption()
        {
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
            if (drafts == null || drafts.Length != 3 || drafts.Any(draft => !draft.IsComplete)
                || drafts.Select(draft => draft.EmployeeDialogue.Trim()).Distinct(StringComparer.Ordinal).Count() != 3)
            {
                AdoptionMessage = "5項目を入力した文章候補を3案用意し、従業員のセリフをそれぞれ変えてください。";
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

        private bool TryAdopt(SceneTextDraft[] drafts)
        {
            if (drafts == null ? !CanAdopt : !owner.InteractionText.CanEdit || SelectedCandidate == null || Preview == null)
            {
                AdoptionMessage = "表示できる画像と、交流文章に登録したセリフ・描写文を選んでください。";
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
                AdditionalText = drafts?.Skip(1).ToArray()
            }, drafts == null ? "画像と文章の組を採用して保存しました。" : "選択画像と文章3案を採用して保存しました。");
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
