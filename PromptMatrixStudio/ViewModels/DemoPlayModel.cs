using Microsoft.Win32;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace PromptMatrixStudio.ViewModels
{
    public sealed class DemoAction : PackageLabel
    {
        public string ButtonText { get; }

        internal DemoAction(PackageLabel action, bool normalPlay, bool ruleV2)
        {
            Id = action.Id;
            Name = action.Name;
            ButtonText = normalPlay ? $"{Name}（消費体力 {(ruleV2 ? NormalPlayRulesV2.StaminaCost(Id) : NormalPlayRules.StaminaCost(Id))}）" : Name;
        }
    }

    public partial class DemoPlayModel : ObservableObject
    {
        private GamePackage package;
        private NormalPlaySession normalSession;
        private (BitmapImage Image, IReadOnlyList<PackageSceneLine> Lines) decodedAsset;
        private readonly uint normalPlaySeed;
        private readonly Dictionary<PackageLabel, DemoAction> actionButtons = new Dictionary<PackageLabel, DemoAction>();
        private string packageDirectory;
        private string manifestPath = "";
        private string state = "selection";
        private string message = "データ出力で作成したmanifest.jsonを開いてください。";
        private PackageCharacter selectedEmployee;
        private PackageCharacter selectedCustomer;
        private PackageInteraction selectedInteraction;
        private bool isPlayer;
        public ObservableCollection<PackageCharacter> Employees { get; } = new ObservableCollection<PackageCharacter>();
        public ObservableCollection<PackageCharacter> Customers { get; } = new ObservableCollection<PackageCharacter>();
        public ObservableCollection<PackageInteraction> Interactions { get; } = new ObservableCollection<PackageInteraction>();
        public ObservableCollection<PackageLabel> AvailableActions { get; } = new ObservableCollection<PackageLabel>();
        public string ManifestPath { get => manifestPath; set { manifestPath = value; OnPropertyChanged(); } }
        public string LoadedManifestPath { get; private set; }
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public string State => state;
        public bool IsRuleV2 => NormalPlayPackage.RuleVersion(package) == 2;
        public bool IsRuleV3 => NormalPlayPackage.RuleVersion(package) == 3;
        public bool UsesGauges => IsRuleV2 || IsRuleV3;
        public bool IsNormalPlay => NormalPlayPackage.Supports(package);
        public bool IsFullInteraction => CanChooseRole || package?.SchemaVersion == GamePackageStorage.IndependentTextVersion;
        public bool CanChooseRole => package?.SchemaVersion == GamePackageStorage.FullInteractionVersion;
        public bool CanContinue => IsNormalPlay && IsShowingResult;
        public int RemainingStamina => Rule2State?.Stamina ?? normalSession?.Stamina ?? 0;
        public string StaminaStatus => UsesGauges ? $"体力 {RemainingStamina}/{MaxEnergy}" : normalSession == null ? "" : $"残り体力：{RemainingStamina}";
        public string HistorySummary => UsesGauges ? string.Join(Environment.NewLine, HistoryV2.Select(h => h.Title)) : !IsFinished || normalSession == null ? "" : normalSession.History.Count == 0 ? "行動履歴なし"
            : string.Join(Environment.NewLine, normalSession.History.Select(turn =>
                $"{turn.Number}. {ActionName(turn.ActionId)} → {ReactionName(turn.Draw.ReactionId)}（残り体力 {turn.Stamina}）"));
        public string MissingCells { get; private set; }
        public bool IsChoosing => package != null && state == "selection";
        public bool IsPlaying => state == "playing";
        public bool IsShowingResult => state == "result";
        public bool IsFinished => state == "finished";
        public bool CanStart => IsChoosing && Employees.Contains(SelectedEmployee) && Customers.Contains(SelectedCustomer)
            && Interactions.Contains(SelectedInteraction) && AvailableActions.Count > 0;
        private bool SessionActive => state != "selection";
        public PackageCharacter SelectedEmployee
        {
            get => selectedEmployee;
            set { if (SessionActive) return; selectedEmployee = value; OnPropertyChanged(); SelectionChanged(); }
        }
        public PackageCharacter SelectedCustomer
        {
            get => selectedCustomer;
            set { if (SessionActive) return; selectedCustomer = value; OnPropertyChanged(nameof(IsPlayer)); OnPropertyChanged(); SelectionChanged(); }
        }
        public PackageInteraction SelectedInteraction
        {
            get => selectedInteraction;
            set { if (SessionActive) return; selectedInteraction = value; OnPropertyChanged(); SelectionChanged(); }
        }
        public IReadOnlyList<KeyValuePair<bool, string>> Roles => PackageSceneText.Roles;
        public bool IsPlayer
        {
            get => package?.SchemaVersion == GamePackageStorage.IndependentTextVersion
                ? SelectedCustomer?.PartnerRole == Character.PlayerRole : isPlayer;
            set
            {
                if (SessionActive || !CanChooseRole || isPlayer == value) return;
                isPlayer = value;
                OnPropertyChanged();
            }
        }
        public string MatchingFeatures => package == null || SelectedEmployee == null || SelectedCustomer == null ? ""
            : string.Join("、", package.Features.Where(f => SelectedEmployee.FeatureIds.Contains(f.Id)
                && SelectedCustomer.PreferredFeatureIds.Contains(f.Id)).Select(f => f.Name).DefaultIfEmpty("なし"));
        public string SelectionStatus => package == null ? "パッケージ未読込"
            : Employees.Count == 0 ? "従業員が不足しています。制作側で登録して再出力してください。"
            : Customers.Count == 0 ? "客、またはプレイヤーが不足しています。制作側で登録して再出力してください。"
            : SelectedEmployee == null || SelectedCustomer == null || SelectedInteraction == null ? "参加者と交流を選択してください。"
            : UsesGauges ? Rule2Selection
            : IsFullInteraction && !SelectedInteraction.Actions.Any(HasNormalPlayRule) ? "この交流には通常交流の判定規則がある行動がありません。収録素材の確認タブで確認できます。"
            : IsNormalPlay ? AvailableActions.Count > 0 ? "採用素材の揃った行動で通常交流を始められます。"
                : "選択した従業員・交流に必要な反応セルが未収録です。別の組を選ぶか、制作側で出力してください。"
            : AvailableActions.Count == 0 ? "選択した従業員・交流のセルは未収録です。別の組を選ぶか、制作側で出力してください。"
            : "収録された行動を1回選択できます。反応は収録セルに固定した検証用プレイです。";
        public BitmapImage ResultImage { get; private set; }
        public string ResultDialogue { get; private set; }
        public string ResultNarration { get; private set; }
        public IReadOnlyList<PackageSceneLine> ResultLines { get; private set; } = Array.Empty<PackageSceneLine>();
        public string ResultReaction { get; private set; }
        public string ResultAction { get; private set; }
        public string ResultCandidateId { get; private set; }
        public string SpeakerName { get; private set; }
        public int TurnCount { get; private set; }
        public string SessionStatus => IsNormalPlay
            ? IsPlaying ? "行動を選んでください。"
                : IsShowingResult ? "画像と文章を確認し、「読み終えた」を押してください。"
                : IsFinished ? "交流終了（" + EndReason + "）" : "参加者選択"
            : IsPlaying ? "行動を選んでください（1回で終了）"
            : IsShowingResult ? "結果を確認して「交流を終える」を押してください。"
            : IsFinished ? "交流終了（1回）。同じ組で再プレイするか、参加者を選び直せます。" : "参加者選択";
        public ICommand ChoosePackage { get; }
        public ICommand LoadPackage { get; }
        public ICommand Start { get; }
        public ICommand PlayAction { get; }
        public ICommand Finish { get; }
        public ICommand Continue { get; }
        private string EndReason => UsesGauges ? Rule2End : normalSession?.End switch
        {
            NormalPlayEnd.Stamina => "体力切れ",
            NormalPlayEnd.TurnLimit => "手数上限",
            NormalPlayEnd.Manual => "手動終了",
            _ => ""
        };
        public ICommand Replay { get; }
        public ICommand ChooseParticipants { get; }

        public DemoPlayModel() : this(NormalPlayRules.DefaultSeed) { }

        public DemoPlayModel(uint normalPlaySeed)
        {
            this.normalPlaySeed = normalPlaySeed;
            InitializeSwitchCommands();
            ChoosePackage = new RelayCommand(() =>
            {
                var dialog = new OpenFileDialog { Title = "デモ用のmanifest.jsonを開く", Filter = "manifest.json|manifest.json", CheckFileExists = true };
                if (dialog.ShowDialog() == true) { ManifestPath = dialog.FileName; TryLoad(ManifestPath); }
            });
            LoadPackage = new RelayCommand(() => TryLoad(ManifestPath));
            Start = new RelayCommand(() => TryStart(), () => CanStart);
            PlayAction = new RelayCommand<PackageLabel>(action => TryPlay(action), CanPlayAction);
            Finish = new RelayCommand(() => FinishSession(), () => IsNormalPlay ? IsPlaying : IsShowingResult);
            Continue = new RelayCommand(() => AdvanceResult(), () => CanContinue);
            Replay = new RelayCommand(() => ReplaySession(), () => IsFinished);
            ChooseParticipants = new RelayCommand(() => ResetParticipants(), () => SessionActive && (!IsRuleV3 || IsPlaying || IsFinished));
        }

        public bool TryLoad(string path)
        {
            ManifestPath = path ?? "";
            // An unsuccessful replacement clears the previous session to avoid stale results.
            package = null;
            packageDirectory = null;
            LoadedManifestPath = null;
            isPlayer = false;
            SetState("selection");
            OnPropertyChanged(nameof(IsPlayer));
            ClearResult();
            Employees.Clear(); Customers.Clear(); Interactions.Clear(); AvailableActions.Clear(); actionButtons.Clear();
            selectedEmployee = null; selectedCustomer = null; selectedInteraction = null;
            try
            {
                if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("manifest.jsonを指定してください。");
                var fullPath = StudioStorage.ResolveDataFile(path);
                if (!string.Equals(Path.GetFileName(fullPath), "manifest.json", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("パッケージのmanifest.jsonを指定してください。");
                var root = Path.GetDirectoryName(fullPath);
                var loaded = GamePackageStorage.Load(root);
                package = loaded;
                packageDirectory = root;
                LoadedManifestPath = fullPath;
                var recordedEmployees = loaded.Scenes.Select(scene => scene.CharacterId).ToHashSet();
                foreach (var character in loaded.Characters)
                {
                    if (character.CharacterType == Character.CustomerOrPlayerType) Customers.Add(character);
                    else if (!IsFullInteraction || recordedEmployees.Contains(character.Id)) Employees.Add(character);
                }
                foreach (var interaction in loaded.Interactions) Interactions.Add(interaction);
                SelectedEmployee = Employees.FirstOrDefault(c => recordedEmployees.Contains(c.Id)) ?? Employees.FirstOrDefault();
                SelectedCustomer = Customers.FirstOrDefault();
                SelectedInteraction = Interactions.FirstOrDefault();
                Message = IsRuleV3 ? "版4パッケージ（ルール版3）を読み込みました。"
                    : UsesGauges ? "版4パッケージ（ルール版2）を読み込みました。"
                    : IsFullInteraction ? $"版{loaded.SchemaVersion}パッケージを読み込みました。通常交流はルール版1を使用します。"
                    : IsNormalPlay ? "通常交流パッケージを読み込みました。" : "1セル部分パッケージを読み込みました。";
                return true;
            }
            catch (Exception ex) when (IsDataError(ex))
            {
                Message = "パッケージを読み込めません：" + path + "／" + ex.Message;
                return false;
            }
            finally
            {
                OnPropertyChanged(nameof(LoadedManifestPath));
                OnPropertyChanged(nameof(SelectedEmployee)); OnPropertyChanged(nameof(SelectedCustomer)); OnPropertyChanged(nameof(SelectedInteraction));
                SelectionChanged();
                NotifyState();
            }
        }

        private void SelectionChanged()
        {
            AvailableActions.Clear();
            MissingCells = "";
            if (package != null && Employees.Contains(SelectedEmployee) && Interactions.Contains(SelectedInteraction))
            {
                if (IsNormalPlay)
                {
                    var missing = new List<string>();
                    foreach (var action in SelectedInteraction.Actions.Where(HasNormalPlayRule))
                    {
                        var reactions = UsesGauges ? NormalPlayRulesV2.Reactions : new[] { NormalPlayRules.Normal, NormalPlayRules.Confused };
                        var absent = reactions.Where(reaction =>
                            package.FindScene(new PackageCell { CharacterId = SelectedEmployee.Id, InteractionId = SelectedInteraction.Id,
                                ActionId = action.Id, ReactionId = reaction }) == null).ToArray();
                        if (absent.Length == 0) AvailableActions.Add(GetActionButton(action));
                        else missing.AddRange(absent.Select(reaction => action.Name + " × " + ReactionName(reaction)));
                    }
                    if (missing.Count > 0) MissingCells = "未収録セル：" + string.Join("、", missing);
                }
                else
                {
                    foreach (var action in SelectedInteraction.Actions.Where(a => package.Scenes.Any(s => s.CharacterId == SelectedEmployee.Id
                        && s.InteractionId == SelectedInteraction.Id && s.ActionId == a.Id))) AvailableActions.Add(GetActionButton(action));
                }
            }
            RefreshRule2();
            OnPropertyChanged(nameof(MissingCells));
            OnPropertyChanged(nameof(MatchingFeatures)); OnPropertyChanged(nameof(SelectionStatus));
            OnPropertyChanged(nameof(CanStart));
            CommandManager.InvalidateRequerySuggested();
        }
        private bool HasNormalPlayRule(PackageLabel action) => UsesGauges ? NormalPlayRulesV2.Actions.Contains(action.Id) :
            action.Id == NormalPlayRules.MatchPartner || action.Id == NormalPlayRules.MoveIntensely;

        private DemoAction GetActionButton(PackageLabel action)
        {
            if (!actionButtons.TryGetValue(action, out var button))
            {
                button = new DemoAction(action, IsNormalPlay, UsesGauges);
                actionButtons.Add(action, button);
            }
            return button;
        }

        private void ClearResult()
        {
            normalSession = null; decodedAsset = default;
            ResetRule2();
            ResultImage = null; ResultDialogue = null; ResultNarration = null; ResultReaction = null;
            ResultLines = Array.Empty<PackageSceneLine>();
            ResultAction = null; ResultCandidateId = null; SpeakerName = null; TurnCount = 0;
            NotifyResult();
        }
        private void NotifyResult()
        {
            foreach (var name in new[] { nameof(ResultImage), nameof(ResultDialogue), nameof(ResultNarration), nameof(ResultReaction),
                nameof(ResultAction), nameof(ResultCandidateId), nameof(ResultLines), nameof(SpeakerName), nameof(TurnCount), nameof(RemainingStamina), nameof(StaminaStatus) }) OnPropertyChanged(name);
        }
        private void SetState(string value) { state = value; NotifyState(); }
        private void NotifyState()
        {
            RefreshRule2();
            foreach (var name in new[] { nameof(State), nameof(IsChoosing), nameof(IsPlaying), nameof(IsShowingResult), nameof(IsFinished),
                nameof(CanStart), nameof(SessionStatus), nameof(IsNormalPlay), nameof(UsesGauges), nameof(IsRuleV2), nameof(IsRuleV3), nameof(IsFullInteraction), nameof(CanChooseRole), nameof(CanContinue), nameof(HistorySummary) }) OnPropertyChanged(name);
            CommandManager.InvalidateRequerySuggested();
        }
        public bool TryStart()
        {
            if (!CanStart) { Message = SelectionStatus; return false; }
            return BeginSession("参加者を確定しました。収録済みの行動を選んでください。");
        }
        public bool TryPlay(PackageLabel action)
        {
            if (!CanPlayAction(action)) return false;
            if (UsesGauges) return TryPlayRule2(action);
            if (IsNormalPlay) return TryPlayNormal(action);
            var scene = package.Scenes.SingleOrDefault(s => s.CharacterId == SelectedEmployee.Id
                && s.InteractionId == SelectedInteraction.Id && s.ActionId == action.Id);
            try
            {
                if (scene == null) throw new InvalidDataException("選択したセルは未収録です。");
                var variant = scene.Variants[0];
                var image = GamePackageStorage.ReadImage(GamePackageStorage.ResolveImage(packageDirectory, variant.Image));
                // Commit the result only after the image has been decoded; failures do not consume a turn.
                ResultImage = image; ResultDialogue = variant.Dialogue[package.DefaultLanguage];
                ResultNarration = variant.Narration[package.DefaultLanguage]; ResultCandidateId = variant.Id;
                ResultAction = action.Name;
                ResultReaction = SelectedInteraction.Reactions.Single(r => r.Id == scene.ReactionId).Name;
                SpeakerName = SelectedEmployee.Name; TurnCount = 1;
                NotifyResult(); SetState("result");
                Message = "収録セルの固定反応を表示しています。";
                return true;
            }
            catch (Exception ex) when (IsDataError(ex))
            {
                Message = SelectedEmployee.Name + "／" + SelectedInteraction.Name + "／" + action.Name + "／"
                    + (scene?.ReactionId ?? "未収録") + "：素材を表示できません。行動回数は進めていません。" + ex.Message;
                return false;
            }
        }
        private bool BeginSession(string confirmation)
        {
            ClearResult();
            try
            {
                if (IsRuleV3)
                {
                    initialInteraction = SelectedInteraction;
                    sessionV3 = NormalPlayPackage.StartV3(package, packageDirectory, SelectedEmployee.Id,
                        SelectedCustomer.Id, SelectedInteraction.Id, normalPlaySeed, ReceiveRule2Asset);
                }
                else if (IsRuleV2)
                    sessionV2 = NormalPlayPackage.StartV2(package, packageDirectory, SelectedEmployee.Id, SelectedCustomer.Id,
                        SelectedInteraction.Id, normalPlaySeed, ReceiveRule2Asset);
                else if (IsNormalPlay)
                {
                    var showSceneLines = IsFullInteraction;
                    var employeeName = SelectedEmployee.Name;
                    var playerRole = IsPlayer;
                    normalSession = NormalPlayPackage.StartWithAsset(package, packageDirectory, SelectedEmployee.Id, SelectedCustomer.Id,
                        SelectedInteraction.Id, NormalPlayRules.DefaultStamina, normalPlaySeed,
                        (image, variant) => decodedAsset = (image, showSceneLines ? PackageSceneText.Read(variant, employeeName, playerRole) : null));
                }
                NotifyResult();
                SetState("playing");
                Message = confirmation;
                return true;
            }
            catch (Exception ex) when (IsDataError(ex))
            {
                SetState("selection");
                Message = ex.Message;
                return false;
            }
        }

        private string ActionName(string id) => SelectedInteraction.Actions.Single(a => a.Id == id).Name;
        private string ReactionName(string id) => SelectedInteraction.Reactions.FirstOrDefault(r => r.Id == id)?.Name
            ?? new InteractionReaction { Id = id }.Label;

        private bool TryPlayNormal(PackageLabel action)
        {
            decodedAsset = default;
            if (!normalSession.TryPlay(action.Id, TurnCount, out var turn, out var error))
            {
                Message = SelectedEmployee.Name + "／" + SelectedInteraction.Name + "：" + error + " 行動回数は進めていません。";
                return false;
            }
            ResultImage = decodedAsset.Image;
            ResultLines = decodedAsset.Lines ?? Array.Empty<PackageSceneLine>();
            decodedAsset = default;
            ResultDialogue = turn.Asset.Dialogue;
            ResultNarration = turn.Asset.Narration;
            ResultCandidateId = turn.Asset.CandidateId;
            ResultAction = action.Name;
            ResultReaction = ReactionName(turn.Draw.ReactionId);
            SpeakerName = SelectedEmployee.Name;
            TurnCount = turn.Number;
            NotifyResult();
            SetState("result");
            Message = "通常交流の結果を表示しています。";
            return true;
        }

        public bool AdvanceResult()
        {
            if (!CanContinue) return false;
            if (ShowingSwitch && ShowNextSwitchFrame()) return true;
            if (UsesGauges && NextRule2Page()) return true;
            if (IsRuleV3 && !sessionV3.TryRead(sessionV3.Cursor)) return false;
            if (UsesGauges ? Rule2State.End != NormalPlayEndV2.None : normalSession.End != NormalPlayEnd.None)
            {
                SetState("finished");
                Message = "交流を終了しました。";
            }
            else
            {
                SetState("playing");
                Message = "次の行動を選んでください。";
            }
            return true;
        }

        public bool FinishSession()
        {
            if (IsNormalPlay)
            {
                if (IsRuleV3) return RequestEnd();
                if (!IsPlaying || !(IsRuleV2 ? sessionV2.TryEnd(TurnCount) : normalSession.TryEnd(TurnCount))) return false;
                SetState("finished");
                Message = "交流を終了しました。";
                return true;
            }
            if (!IsShowingResult) return false;
            SetState("finished"); Message = "1回の交流を終了しました。"; return true;
        }
        public bool ReplaySession()
        {
            if (!IsFinished) return false;
            if (IsRuleV3) SelectInteraction(initialInteraction);
            return BeginSession("同じ組で新しい交流を開始しました。");
        }
        public void ResetParticipants()
        {
            ClearResult(); SetState("selection"); SelectionChanged(); Message = "参加者を選び直してください。";
        }
        private static bool IsDataError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException
            || ex is InvalidDataException || ex is JsonException || ex is ArgumentException || ex is FormatException
            || ex is NotSupportedException || ex is InvalidOperationException || ex is System.Security.SecurityException;
    }
}
