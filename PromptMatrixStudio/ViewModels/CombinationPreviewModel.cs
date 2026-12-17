using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Media.Imaging;

namespace PromptMatrixStudio.ViewModels
{
    public sealed class PreviewTextChoice : ObservableObject
    {
        private readonly Action refresh;
        private int index;
        private bool show = true;
        private string[] texts = Array.Empty<string>();

        public string Label { get; }
        public bool IsNarration { get; }
        public string[] Options { get; private set; } = Array.Empty<string>();
        public bool HasText => texts.Length != 0;
        public string Text => HasText && Show ? texts[index] : null;
        public bool Show
        {
            get => show;
            set { show = value; OnPropertyChanged(); refresh(); }
        }
        public int Index
        {
            get => index;
            set
            {
                if (value < 0 || value >= texts.Length || value == index) return;
                index = value;
                OnPropertyChanged();
                refresh();
            }
        }

        public PreviewTextChoice(string label, bool narration, Action refresh)
        {
            Label = label;
            IsNarration = narration;
            this.refresh = refresh;
        }

        internal void SetTexts(IEnumerable<string> adopted)
        {
            texts = adopted?.Where(t => !string.IsNullOrWhiteSpace(t)).ToArray() ?? Array.Empty<string>();
            index = HasText ? 0 : -1;
            Options = Enumerable.Range(1, texts.Length).Select(i => $"案 {i}").ToArray();
            OnPropertyChanged(nameof(Options));
            OnPropertyChanged(nameof(Index));
            OnPropertyChanged(nameof(HasText));
        }
    }

    public sealed record PreviewPartner(Character Person, string Label);

    public sealed class CombinationPreviewModel : ObservableObject
    {
        private readonly MainWindowModel owner;
        private Character employee;
        private InteractionType interaction;
        private MatrixCell cell;
        private PreviewPartner partner;
        public Character[] Employees { get; }
        public InteractionType[] Interactions { get; }
        public MatrixCell[] Cells { get; private set; }
        public PreviewPartner[] Partners { get; }
        public PreviewTextChoice[] Choices { get; }
        public PreviewTextChoice PartnerLine { get; }
        public PreviewTextChoice Before { get; }
        public PreviewTextChoice EmployeeLine { get; }
        public PreviewTextChoice After { get; }
        public BitmapImage Image { get; private set; }
        public string Message { get; private set; }
        public Character Employee
        {
            get => employee;
            set { if (value == null || value == employee) return; employee = value; OnPropertyChanged(); ReadCell(); }
        }
        public InteractionType Interaction
        {
            get => interaction;
            set { if (value == null || value == interaction) return; interaction = value; OnPropertyChanged(); ResetCells(cell); }
        }
        public MatrixCell Cell
        {
            get => cell;
            set { if (value == null || value == cell) return; cell = value; OnPropertyChanged(); ReadCell(); }
        }
        public PreviewPartner Partner
        {
            get => partner;
            set { if (value == null || value == partner) return; partner = value; OnPropertyChanged(); ReadPartner(); }
        }

        public IReadOnlyList<PackageSceneLine> Lines
        {
            get
            {
                var lines = new List<PackageSceneLine>();
                void Add(string speaker, string text)
                {
                    if (!string.IsNullOrWhiteSpace(text)) lines.Add(new PackageSceneLine(speaker, text));
                }
                Add(Partner?.Person?.Name, PartnerLine.Text);
                Add("発言前の描写", Before.Text);
                Add(Employee?.Name, EmployeeLine.Text);
                Add("発言後の描写", After.Text);
                return lines;
            }
        }

        public CombinationPreviewModel(MainWindowModel owner)
        {
            this.owner = owner;
            void Refresh() => OnPropertyChanged(nameof(Lines));
            PartnerLine = new PreviewTextChoice("相手のセリフ", false, Refresh);
            Before = new PreviewTextChoice("発言前の描写", true, Refresh);
            EmployeeLine = new PreviewTextChoice("従業員のセリフ", false, Refresh);
            After = new PreviewTextChoice("発言後の描写", true, Refresh);
            Choices = new[] { PartnerLine, Before, EmployeeLine, After };
            Employees = owner.Characters.Where(c => c.CharacterType == Character.EmployeeType).ToArray();
            Interactions = owner.InteractionList.Interactions.ToArray();
            Partners = owner.PartnerDialogue.Partners.Select(c => new PreviewPartner(c,
                (c.PartnerRole == Character.PlayerRole ? "プレイヤー" : "お客") + "　" + c.Name))
                .Append(new PreviewPartner(null, "相手なし")).ToArray();
            employee = Employees.FirstOrDefault(c => c == owner.SelectedCharacter) ?? Employees.FirstOrDefault();
            interaction = owner.InteractionList.SelectedInteraction ?? Interactions.FirstOrDefault();
            partner = Partners.FirstOrDefault(p => p.Person == owner.PartnerDialogue.SelectedPartner) ?? Partners[0];
            ResetCells(owner.Matrix.SelectedCell);
        }

        private void ResetCells(MatrixCell previous)
        {
            Cells = interaction == null ? Array.Empty<MatrixCell>() : MatrixModel.EnabledCells(interaction).ToArray();
            cell = Cells.FirstOrDefault(c => c.Action.Id == previous?.Action.Id && c.Reaction.Id == previous?.Reaction.Id)
                ?? Cells.FirstOrDefault();
            OnPropertyChanged(nameof(Cells));
            OnPropertyChanged(nameof(Cell));
            ReadCell();
        }

        private void ReadPartner()
        {
            PartnerLine.SetTexts(partner.Person == null || cell == null ? null :
                owner.PartnerDialogue.FindAdoptedLines(partner.Person.Id, interaction.Id, cell));
            OnPropertyChanged(nameof(Lines));
        }

        private void ReadCell()
        {
            Image = null;
            Message = "従業員と交流、行動・反応を選んでください。";
            CellText row = null;
            if (employee != null && cell != null)
            {
                var key = new PackageCell { CharacterId = employee.Id, InteractionId = interaction.Id,
                    ActionId = cell.Action.Id, ReactionId = cell.Reaction.Id };
                try
                {
                    row = owner.InteractionText.FindCellText(key);
                    Message = "このセルの画像と従業員のセリフは未採用です。";
                    if (row?.Adoption?.HasDialogue == true) Message = "画像は未採用です。";
                    if (row?.Adoption?.HasImage == true)
                    {
                        Image = owner.DataExport.ReadAdoptedImage(key, row.Adoption, out _);
                        Message = row.Adoption.HasDialogue ? "" : "従業員のセリフは未採用です。";
                    }
                }
                catch (Exception ex) when (DataExportModel.IsDataError(ex))
                {
                    Message = "採用素材を確認できません。" + ex.Message;
                }
            }
            OnPropertyChanged(nameof(Image));
            OnPropertyChanged(nameof(Message));
            var adoption = row?.Adoption;
            EmployeeLine.SetTexts(adoption == null ? null : new[] { adoption.Dialogue }
                .Concat((adoption.AdditionalText ?? Array.Empty<SceneTextDraft>()).Select(d => d.EmployeeDialogue)));
            Before.SetTexts(row?.BeforeSpeech.Adopted);
            After.SetTexts(row?.AfterSpeech.Adopted);
            ReadPartner();
        }
    }
}
