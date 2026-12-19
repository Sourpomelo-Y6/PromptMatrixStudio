using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace PromptMatrixStudio.ViewModels
{
    public sealed record SwitchChoice(PackageInteraction Target, string Detail, bool Enabled);

    public partial class DemoPlayModel
    {
        private NormalPlaySessionV3 sessionV3;
        private PackageInteraction initialInteraction;
        private int MaxTurns => IsRuleV3 ? NormalPlaySessionV3.DefaultTurnLimit : NormalPlayRulesV2.TurnLimit;
        private int MaxEnergy => IsRuleV3 ? NormalPlaySessionV3.DefaultStamina : NormalPlayRulesV2.DefaultStamina;
        private ActionBlockV2? CheckMove(string id) => sessionV3?.CheckAction(id) ?? sessionV2?.Check(id);
        private bool HasCells(PackageInteraction target, string action) => NormalPlayRulesV2.Reactions.All(r =>
            package.FindScene(new PackageCell { CharacterId = SelectedEmployee.Id, InteractionId = target.Id,
                ActionId = action, ReactionId = r }) != null);

        public bool ChoosingSwitch => state == "switch";
        public bool ConfirmingEnd => state == "confirm";
        public bool ShowSwitchButton => IsRuleV3 && IsPlaying;
        public bool LastWasSwitch => frames != null;
        public bool ShowingSwitch => IsShowingResult && LastWasSwitch;
        private string SwitchPage => frames.Count == 1 ? "" : lastPage ? "切り替え　2/2" : "切り替え　1/2";
        public string SwitchHint => !ShowSwitchButton ? "" :
            TurnCount == 0 ? "最初の行動を読み終えると切り替えられます。" :
            Rule2State.RecoveryOnly ? "限定回復中は切り替えられません。" :
            sessionV3.Remaining < 2 ? "切り替えには残り2手以上必要です。" :
            LastWasSwitch ? "次の行動後に切り替えられます。" :
            CanSwitch ? "切り替えは1手・体力消費なし" : "切り替え可能な交流がありません。";
        private bool CanSwitch => ShowSwitchButton && sessionV3.Interactions.Any(id => sessionV3.CheckSwitch(id) == SwitchBlock.None);
        public string SwitchCost => ChoosingSwitch ? $"1手消費　残り {sessionV3.Remaining} → {sessionV3.Remaining - 1} 手　体力消費なし" : "";
        public string EndQuestion => ConfirmingEnd ? (TurnCount == 0 ? "交流を取り消しますか？　0円" :
            $"交流を終了しますか？　参考料金 {sessionV3.ManualFeeEstimate}円\n{Rule2FinishGuide}") : "";
        public IReadOnlyList<SwitchChoice> SwitchChoices { get; private set; } = Array.Empty<SwitchChoice>();
        private SwitchChoice selectedSwitch;
        public SwitchChoice SelectedSwitch
        {
            get => selectedSwitch;
            set
            {
                selectedSwitch = value;
                SwitchError = "";
                OnPropertyChanged();
                OnPropertyChanged(nameof(SwitchError));
                OnPropertyChanged(nameof(SwitchCaption));
                CommandManager.InvalidateRequerySuggested();
            }
        }
        public string SwitchError { get; private set; } = "";
        public string SwitchCaption => SwitchError.Length == 0 ? "切り替える" : "再試行";
        public ICommand ChooseSwitch { get; private set; }
        public ICommand CommitSwitch { get; private set; }
        public ICommand BackToActions { get; private set; }
        public ICommand ConfirmEnd { get; private set; }
        private PlayCursor dialogCursor;
        private sealed record Frame(BitmapImage Image, string Heading, PackageSceneLine Line);
        private List<Frame> frames;

        private void InitializeSwitchCommands()
        {
            ChooseSwitch = new RelayCommand(OpenSwitch, () => CanSwitch);
            CommitSwitch = new RelayCommand(CommitSelected, () => ChoosingSwitch && SelectedSwitch?.Enabled == true);
            BackToActions = new RelayCommand(() =>
            {
                if (sessionV3?.TryBack(dialogCursor) != true) return;
                SelectedSwitch = null;
                SetState("playing");
                Message = "行動を選んでください。";
            }, () => ChoosingSwitch || ConfirmingEnd);
            ConfirmEnd = new RelayCommand(() =>
            {
                if (!ConfirmingEnd || !sessionV3.TryEnd(dialogCursor)) return;
                SetState("finished");
                Message = "交流を終了しました。";
            }, () => ConfirmingEnd);
        }

        private bool RequestEnd()
        {
            if (!IsPlaying || !sessionV3.TryConfirmEnd(sessionV3.Cursor)) return false;
            dialogCursor = sessionV3.Cursor;
            SetState("confirm");
            Message = "";
            return true;
        }

        private void RefreshSwitch()
        {
            foreach (var name in new[] { nameof(ChoosingSwitch), nameof(ConfirmingEnd), nameof(ShowSwitchButton),
                nameof(SwitchHint), nameof(SwitchCost), nameof(EndQuestion), nameof(ShowingSwitch) })
                OnPropertyChanged(name);
        }

        private void ResetSwitch()
        {
            frames = null;
            dialogCursor = null;
            SelectedSwitch = null;
            SwitchChoices = Array.Empty<SwitchChoice>();
            OnPropertyChanged(nameof(SwitchChoices));
        }

        private void SelectInteraction(PackageInteraction target)
        {
            selectedInteraction = target;
            OnPropertyChanged(nameof(SelectedInteraction));
            SelectionChanged();
        }

        private void OpenSwitch()
        {
            if (!CanSwitch || !sessionV3.TryChoose(sessionV3.Cursor)) return;
            dialogCursor = sessionV3.Cursor;
            SwitchChoices = Interactions.Where(i => i != SelectedInteraction).Select(i =>
            {
                var reason = sessionV3.CheckSwitch(i.Id);
                var names = i.Actions.Where(a => NormalPlayRulesV2.Actions.Contains(a.Id) && HasCells(i, a.Id)
                    && NormalPlayRulesV2.StaminaCost(a.Id) <= RemainingStamina).Select(a => a.Name);
                return new SwitchChoice(i, reason == SwitchBlock.None ? string.Join("、", names) :
                    reason == SwitchBlock.Stamina ? "体力不足" : "選べる行動がありません", reason == SwitchBlock.None);
            }).ToArray();
            OnPropertyChanged(nameof(SwitchChoices));
            SelectedSwitch = SwitchChoices.First(c => c.Enabled);
            SetState("switch");
            Message = "";
        }

        private void CommitSelected()
        {
            var item = SelectedSwitch;
            if (!ChoosingSwitch || item?.Enabled != true || !SwitchChoices.Any(c => ReferenceEquals(c, item))) return;
            var target = item.Target;
            var source = SelectedInteraction;
            var title = source.Name + " → " + target.Name;
            var next = new List<Frame>();
            var part = "区切り";
            try
            {
                BitmapImage Read(string path) => GamePackageStorage.ReadImage(GamePackageStorage.ResolveImage(packageDirectory, path));
                var exit = package.SwitchOuts?.SingleOrDefault(s => s.CharacterId == SelectedEmployee.Id && s.InteractionId == source.Id);
                var exitImage = exit == null ? null : Read(exit.Image);
                part = "開始";
                var start = package.FindScene(new PackageCell { CharacterId = SelectedEmployee.Id, InteractionId = target.Id,
                    ActionId = "start", ReactionId = "normal" })?.Variants.First();
                var pages = NormalPlayContract.SwitchFrames(source.Name, target.Name, exitImage,
                    exit?.Narration?["ja"], start == null ? null : Read(start.Image), start?.Dialogue["ja"]);
                if (pages.Length == 2)
                    next.Add(new Frame(pages[0].Image, "いったんやめる", new PackageSceneLine("描写", pages[0].Text)));
                var entry = pages.Last();
                next.Add(new Frame(entry.Image, target.Name,
                    new PackageSceneLine(start == null ? "切り替え" : SelectedEmployee.Name, entry.Text)));
            }
            catch (Exception ex) when (DataExportModel.IsDataError(ex))
            {
                SwitchError = $"{part}画像を読み込めません。手数・体力は変わりません。画像を確認して再試行してください。";
                OnPropertyChanged(nameof(SwitchError));
                OnPropertyChanged(nameof(SwitchCaption));
                return;
            }
            if (!sessionV3.TrySwitch(dialogCursor, target.Id)) return;
            frames = next;
            Zoomed = false;
            TurnCount = sessionV3.State.Turns;
            ResultAction = title;
            ResultCandidateId = null;
            firstPageLength = 0;
            historyV2.Add(new DemoHistoryEntry($"{TurnCount}手目　切り替え　{title}", null, frames[0].Image,
                frames.Select(f => f.Line).ToArray(), BuildGauges(Rule2State, null), frames.ElementAtOrDefault(1)?.Image));
            SelectInteraction(target);
            ShowFrame(0);
            SetState("result");
            Message = "切り替え中です。";
        }

        private void ShowFrame(int index)
        {
            var frame = frames[index];
            lastPage = index == frames.Count - 1;
            ResultImage = frame.Image;
            ResultReaction = frame.Heading;
            ResultLines = new[] { frame.Line };
            ResultDialogue = frame.Line.Text;
            ResultNarration = null;
            SpeakerName = frame.Line.Speaker;
            NotifyResult();
        }

        private bool ShowNextSwitchFrame()
        {
            if (lastPage) return false;
            ShowFrame(1);
            NotifyState();
            return true;
        }
    }
}
