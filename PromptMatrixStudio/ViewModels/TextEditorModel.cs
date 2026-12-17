using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Collections.Specialized;
using System.ComponentModel;
using System.Linq;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    // Selection belongs to this editor session, never to the saved pattern.
    public sealed class PatternChoice : ObservableObject
    {
        private readonly Action changed;
        private bool selected;
        public DialoguePattern Pattern { get; }
        public int Number { get; }
        public bool Selected
        {
            get => selected;
            set
            {
                if (selected == value) return;
                selected = value;
                OnPropertyChanged();
                changed();
            }
        }

        internal PatternChoice(DialoguePattern pattern, int number, bool selected, Action changed)
        {
            Pattern = pattern;
            Number = number;
            this.selected = selected;
            this.changed = changed;
        }
    }

    // Construct for one cell and replace the DataContext when the target changes.
    public sealed class TextEditorModel : ObservableObject
    {
        private readonly CellText employee;
        private readonly TextVariantSet variants;
        private readonly TextPatterns patterns;
        private readonly PartnerDialogueModel partner;
        private readonly NarrationEditor narration;
        private readonly ICommand employeeAdoption;
        internal MainWindowModel Owner { get; }
        internal PartnerDialogue PartnerCell => variants as PartnerDialogue;
        public bool IsNarration => narration != null;
        public bool HasVariantSet => variants != null;
        public GenerationReport VariantReport => partner?.Report ?? narration?.Report;
        public ICommand UndoRegeneration => IsEmployee ? Settings.UndoCellRegeneration : partner?.UndoCellRegeneration ?? narration?.UndoCellRegeneration;
        public bool IsEmployee => employee != null;
        public ImageGalleryModel Gallery => Owner.ImageGallery;
        public string AdoptLabel => IsEmployee ? "選択したセリフを採用" : "選択した文章を採用";
        public string ReleaseLabel => IsEmployee ? "セリフの採用を解除" : "採用を解除";
        public InteractionTextModel Settings { get; }
        public IDialogueReferences Source { get; }
        public PatternChoice[] Choices { get; private set; } = Array.Empty<PatternChoice>();
        public object[] Drafts { get; }
        public string Instruction
        {
            get => variants != null ? variants.TextInstruction : employee.TextInstruction;
            set
            {
                if (narration != null) narration.TextInstruction = value;
                else if (variants != null) variants.TextInstruction = value;
                else employee.TextInstruction = value;
                OnPropertyChanged();
            }
        }

        public string[] Adopted => variants?.Adopted ?? (employee?.Adoption is { HasDialogue: true } scene
            ? new[] { scene.Dialogue }.Concat((scene.AdditionalText ?? Array.Empty<SceneTextDraft>())
                .Select(d => d.EmployeeDialogue)).ToArray() : Array.Empty<string>());

        public string BatchKind => partner != null ? "Partner" : narration != null ? "Narration" : "Employee";
        public string BatchScope => partner?.BatchScope ?? (narration != null ? Settings.NarrationScope : Settings.BatchScope);
        public ICommand Generate => partner?.Generate ?? (narration != null ? Settings.GenerateNarration : Settings.GenerateDrafts);
        public NarrationEditor GenerateParameter => narration;
        public ICommand Batch => partner?.GenerateBatch ?? (narration != null ? Settings.GenerateNarrationBatch : Settings.GenerateBatch);
        public ICommand Stop => partner?.StopGeneration ?? Settings.StopGeneration;
        public ICommand Save => partner?.Save ?? Settings.SaveTexts;
        public ICommand Regenerate { get; }
        public bool CanRegenerate => Regenerate != null;
        public ICommand AddPattern { get; }
        public ICommand RemovePattern { get; }
        public ICommand CopyDraft { get; }
        public ICommand CopyAll { get; }
        public ICommand ClearDraft { get; }
        public ICommand Adopt { get; }
        public ICommand Release { get; }

        private string message;
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        private string[] Selected => Choices.Where(c => c.Selected).Select(c => c.Pattern.Text?.Trim()).ToArray();
        public string SelectionSummary => $"{Selected.Length}案選択中";
        public string Reason
        {
            get
            {
                var lines = Selected;
                if (lines.Any(string.IsNullOrWhiteSpace)) return "空欄を選択から外してください。";
                if (lines.Distinct().Count() != lines.Length) return "同じ文章が選択されています。";
                if (lines.Length is not (1 or 3)) return "1案または3案を選択してください。";
                if (!CanApply(lines)) return "人物とセルを選び直してください。";
                return "";
            }
        }

        public TextEditorModel(MainWindowModel owner, IDialogueReferences source,
            ICommand employeeAdoption = null, ICommand regenerate = null)
        {
            Owner = owner;
            Settings = owner.InteractionText;
            Source = source;
            this.employeeAdoption = employeeAdoption;
            Regenerate = regenerate;
            partner = source as PartnerDialogueModel;
            narration = source as NarrationEditor;
            if (partner != null && partner == owner.PartnerDialogue)
            {
                variants = partner.Current;
                Message = partner.Message;
            }
            else if (narration != null && Settings.NarrationEditors.Contains(narration))
                variants = narration.BeforeSpeech ? Settings.Current.BeforeSpeech : Settings.Current.AfterSpeech;
            else if (source == Settings)
                employee = Settings.EmployeeCell;
            if (variants == null && employee == null) throw new ArgumentException("編集対象のセルを選択してください。", nameof(source));

            patterns = variants?.Patterns ?? employee.Dialogues;
            Drafts = variants != null ? variants.Drafts : Settings.DraftSlots;
            AddPattern = new RelayCommand(() => patterns.Add(new DialoguePattern()));
            RemovePattern = new RelayCommand<PatternChoice>(c => patterns.Remove(c.Pattern), c => Choices.Contains(c));
            CopyDraft = new RelayCommand<object>(d => Copy(new[] { d }), HasText);
            CopyAll = new RelayCommand(() => Copy(Drafts), () => Drafts.Any(HasText));
            ClearDraft = new RelayCommand<object>(d =>
            {
                if (!HasText(d)) return;
                if (d is EmployeeDraftSlot slot) slot.EmployeeDialogue = "";
                else ((DialoguePattern)d).Text = "";
                Message = "候補の本文を消去しました。";
            }, HasText);
            Adopt = new RelayCommand(() => Apply(Selected), () => Reason.Length == 0);
            Release = new RelayCommand(() => Apply(Array.Empty<string>(), release: true),
                () => Adopted.Length > 0 && CanApply(Array.Empty<string>()));

            CollectionChangedEventManager.AddHandler(patterns, PatternsChanged);
            PropertyChangedEventManager.AddHandler((ObservableObject)variants ?? employee, SourceChanged,
                variants != null ? nameof(TextVariantSet.Adopted) : nameof(CellText.Adoption));
            PropertyChangedEventManager.AddHandler((ObservableObject)partner ?? Settings, SourceChanged, "");
            if (employee != null)
                PropertyChangedEventManager.AddHandler(Gallery, SourceChanged, "");
            if (narration != null)
                PropertyChangedEventManager.AddHandler(narration, SourceChanged, nameof(NarrationEditor.Message));
            RefreshChoices();
        }

        private void SourceChanged(object sender, PropertyChangedEventArgs e)
        {
            if (sender == Gallery)
            {
                if (e.PropertyName == nameof(Gallery.Preview)) SelectionChanged();
                if (e.PropertyName == nameof(Gallery.AdoptionMessage)) Message = Gallery.AdoptionMessage;
                return;
            }
            if (e.PropertyName == "Message")
                Message = sender == narration ? narration.Message : partner?.Message ?? Settings.Message;
            if (e.PropertyName == "GenerationMessage" && employee != null) Message = Settings.GenerationMessage;
            if (e.PropertyName == "NarrationStatus" && narration != null) Message = Settings.NarrationStatus;
            if (e.PropertyName is "BatchScope" or "NarrationScope") OnPropertyChanged(nameof(BatchScope));
            if (e.PropertyName is "Adoption" or "Adopted")
            {
                OnPropertyChanged(nameof(Adopted));
                SelectionChanged();
            }
        }

        private static string Read(object draft) => draft is EmployeeDraftSlot slot
            ? slot.EmployeeDialogue : (draft as DialoguePattern)?.Text;
        private bool HasText(object draft) => Drafts.Contains(draft) && !string.IsNullOrWhiteSpace(Read(draft));

        private void Copy(IEnumerable<object> drafts)
        {
            int before = patterns.Count(p => !string.IsNullOrWhiteSpace(p.Text));
            foreach (var draft in drafts.Where(HasText))
            {
                var pattern = patterns.AddText(Read(draft));
                if (IsEmployee) Gallery.SelectedDialogue = pattern;
            }
            int added = patterns.Count(p => !string.IsNullOrWhiteSpace(p.Text)) - before;
            Message = added == 0 ? "空欄または追加済みの文章です。" : $"{added}件をパターンに追加しました。";
        }

        private void PatternsChanged(object sender, NotifyCollectionChangedEventArgs args) => RefreshChoices();

        private void RefreshChoices()
        {
            var selected = Choices.Where(c => c.Selected).Select(c => c.Pattern).ToHashSet();
            foreach (var c in Choices)
                PropertyChangedEventManager.RemoveHandler(c.Pattern, PatternChanged, nameof(DialoguePattern.Text));
            Choices = patterns.Select((p, i) => new PatternChoice(p, i + 1, selected.Contains(p), SelectionChanged)).ToArray();
            foreach (var c in Choices)
                PropertyChangedEventManager.AddHandler(c.Pattern, PatternChanged, nameof(DialoguePattern.Text));
            OnPropertyChanged(nameof(Choices));
            SelectionChanged();
        }

        private void PatternChanged(object sender, PropertyChangedEventArgs e) => SelectionChanged();

        private void SelectionChanged()
        {
            OnPropertyChanged(nameof(SelectionSummary));
            OnPropertyChanged(nameof(Reason));
            CommandManager.InvalidateRequerySuggested();
        }

        // Employee adoption is owned by the image gallery, including release.
        private bool CanApply(string[] lines) => partner != null ? PartnerCell == partner.Current
            : narration != null ? Settings.NarrationEditors.Contains(narration)
            : (employee == Settings.EmployeeCell && employeeAdoption?.CanExecute(lines) == true);

        private void Apply(string[] lines, bool release = false)
        {
            if (!(release ? Release : Adopt).CanExecute(null)) return;
            if (variants == null) employeeAdoption.Execute(lines);
            else
            {
                variants.Adopted = lines;
                Message = lines.Length == 0 ? "採用を解除しました。保存してください。" : $"{lines.Length}案を採用しました。保存してください。";
            }
        }
    }
}
