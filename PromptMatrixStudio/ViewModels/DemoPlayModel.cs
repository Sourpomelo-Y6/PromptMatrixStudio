using Microsoft.Win32;
using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace PromptMatrixStudio.ViewModels
{
    public class DemoPlayModel : ObservableObject
    {
        private GamePackage package;
        private string packageDirectory;
        private string manifestPath = "";
        private string state = "selection";
        private string message = "データ出力で作成したmanifest.jsonを開いてください。";
        private PackageCharacter selectedEmployee;
        private PackageCharacter selectedCustomer;
        private PackageInteraction selectedInteraction;
        public ObservableCollection<PackageCharacter> Employees { get; } = new ObservableCollection<PackageCharacter>();
        public ObservableCollection<PackageCharacter> Customers { get; } = new ObservableCollection<PackageCharacter>();
        public ObservableCollection<PackageInteraction> Interactions { get; } = new ObservableCollection<PackageInteraction>();
        public ObservableCollection<PackageLabel> AvailableActions { get; } = new ObservableCollection<PackageLabel>();
        public string ManifestPath { get => manifestPath; set { manifestPath = value; OnPropertyChanged(); } }
        public string LoadedManifestPath { get; private set; }
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public string State => state;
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
            set { if (SessionActive) return; selectedCustomer = value; OnPropertyChanged(); SelectionChanged(); }
        }
        public PackageInteraction SelectedInteraction
        {
            get => selectedInteraction;
            set { if (SessionActive) return; selectedInteraction = value; OnPropertyChanged(); SelectionChanged(); }
        }
        public string MatchingFeatures => package == null || SelectedEmployee == null || SelectedCustomer == null ? ""
            : string.Join("、", package.Features.Where(f => SelectedEmployee.FeatureIds.Contains(f.Id)
                && SelectedCustomer.PreferredFeatureIds.Contains(f.Id)).Select(f => f.Name).DefaultIfEmpty("なし"));
        public string SelectionStatus => package == null ? "パッケージ未読込"
            : Employees.Count == 0 ? "従業員が不足しています。制作側で登録して再出力してください。"
            : Customers.Count == 0 ? "客、またはプレイヤーが不足しています。制作側で登録して再出力してください。"
            : SelectedEmployee == null || SelectedCustomer == null || SelectedInteraction == null ? "参加者と交流を選択してください。"
            : AvailableActions.Count == 0 ? "選択した従業員・交流のセルは未収録です。別の組を選ぶか、制作側で出力してください。"
            : "収録された行動を1回選択できます。反応は収録セルに固定した検証用プレイです。";
        public BitmapImage ResultImage { get; private set; }
        public string ResultDialogue { get; private set; }
        public string ResultNarration { get; private set; }
        public string ResultReaction { get; private set; }
        public string ResultAction { get; private set; }
        public string ResultCandidateId { get; private set; }
        public string SpeakerName { get; private set; }
        public int TurnCount { get; private set; }
        public string SessionStatus => IsPlaying ? "行動を選んでください（1回で終了）"
            : IsShowingResult ? "結果を確認して「交流を終える」を押してください。"
            : IsFinished ? "交流終了（1回）。同じ組で再プレイするか、参加者を選び直せます。" : "参加者選択";
        public ICommand ChoosePackage { get; }
        public ICommand LoadPackage { get; }
        public ICommand Start { get; }
        public ICommand PlayAction { get; }
        public ICommand Finish { get; }
        public ICommand Replay { get; }
        public ICommand ChooseParticipants { get; }

        public DemoPlayModel()
        {
            ChoosePackage = new RelayCommand(() =>
            {
                var dialog = new OpenFileDialog { Title = "デモ用のmanifest.jsonを開く", Filter = "manifest.json|manifest.json", CheckFileExists = true };
                if (dialog.ShowDialog() == true) { ManifestPath = dialog.FileName; TryLoad(ManifestPath); }
            });
            LoadPackage = new RelayCommand(() => TryLoad(ManifestPath));
            Start = new RelayCommand(() => TryStart(), () => CanStart);
            PlayAction = new RelayCommand<PackageLabel>(action => TryPlay(action), action => IsPlaying && AvailableActions.Contains(action));
            Finish = new RelayCommand(() => FinishSession(), () => IsShowingResult);
            Replay = new RelayCommand(() => ReplaySession(), () => IsFinished);
            ChooseParticipants = new RelayCommand(() => ResetParticipants(), () => SessionActive);
        }

        public bool TryLoad(string path)
        {
            ManifestPath = path ?? "";
            // An unsuccessful replacement clears the previous session to avoid stale results.
            package = null;
            packageDirectory = null;
            LoadedManifestPath = null;
            SetState("selection");
            ClearResult();
            Employees.Clear(); Customers.Clear(); Interactions.Clear(); AvailableActions.Clear();
            selectedEmployee = null; selectedCustomer = null; selectedInteraction = null;
            try
            {
                if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("manifest.jsonを指定してください。");
                var fullPath = StudioStorage.ResolveDataFile(path);
                if (!string.Equals(Path.GetFileName(fullPath), "manifest.json", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("パッケージのmanifest.jsonを指定してください。");
                var root = Path.GetDirectoryName(fullPath);
                var loaded = GamePackageStorage.Load(root);
                if (loaded.SchemaVersion != 1) throw new InvalidDataException("固定反応デモには版1のパッケージを指定してください。");
                package = loaded;
                packageDirectory = root;
                LoadedManifestPath = fullPath;
                foreach (var character in loaded.Characters)
                {
                    if (character.CharacterType == Character.EmployeeType) Employees.Add(character);
                    else Customers.Add(character);
                }
                foreach (var interaction in loaded.Interactions) Interactions.Add(interaction);
                // Prefer the employee whose cell is actually included in the partial package.
                SelectedEmployee = Employees.FirstOrDefault(c => loaded.Scenes.Any(s => s.CharacterId == c.Id)) ?? Employees.FirstOrDefault();
                SelectedCustomer = Customers.FirstOrDefault();
                SelectedInteraction = Interactions.FirstOrDefault();
                Message = "1セル部分パッケージを読み込みました。";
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
            if (package != null && Employees.Contains(SelectedEmployee) && Interactions.Contains(SelectedInteraction))
                foreach (var action in SelectedInteraction.Actions.Where(a => package.Scenes.Any(s => s.CharacterId == SelectedEmployee.Id
                    && s.InteractionId == SelectedInteraction.Id && s.ActionId == a.Id))) AvailableActions.Add(action);
            OnPropertyChanged(nameof(MatchingFeatures)); OnPropertyChanged(nameof(SelectionStatus));
            OnPropertyChanged(nameof(CanStart));
            CommandManager.InvalidateRequerySuggested();
        }
        private void ClearResult()
        {
            ResultImage = null; ResultDialogue = null; ResultNarration = null; ResultReaction = null;
            ResultAction = null; ResultCandidateId = null; SpeakerName = null; TurnCount = 0;
            NotifyResult();
        }
        private void NotifyResult()
        {
            foreach (var name in new[] { nameof(ResultImage), nameof(ResultDialogue), nameof(ResultNarration), nameof(ResultReaction),
                nameof(ResultAction), nameof(ResultCandidateId), nameof(SpeakerName), nameof(TurnCount) }) OnPropertyChanged(name);
        }
        private void SetState(string value) { state = value; NotifyState(); }
        private void NotifyState()
        {
            foreach (var name in new[] { nameof(State), nameof(IsChoosing), nameof(IsPlaying), nameof(IsShowingResult), nameof(IsFinished),
                nameof(CanStart), nameof(SessionStatus) }) OnPropertyChanged(name);
            CommandManager.InvalidateRequerySuggested();
        }
        public bool TryStart()
        {
            if (!CanStart) { Message = SelectionStatus; return false; }
            ClearResult(); SetState("playing");
            Message = "参加者を確定しました。収録済みの行動を選んでください。";
            return true;
        }
        public bool TryPlay(PackageLabel action)
        {
            if (!IsPlaying || !AvailableActions.Contains(action)) return false;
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
        public bool FinishSession()
        {
            if (!IsShowingResult) return false;
            SetState("finished"); Message = "1回の交流を終了しました。"; return true;
        }
        public bool ReplaySession()
        {
            if (!IsFinished) return false;
            ClearResult(); SetState("playing"); Message = "同じ組で新しい交流を開始しました。"; return true;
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
