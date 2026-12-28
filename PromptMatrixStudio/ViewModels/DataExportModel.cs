using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace PromptMatrixStudio.ViewModels
{
    public class ExportCellIssue
    {
        internal PackageCell Cell { get; }
        public string Label { get; }
        public string Reason { get; }
        public bool CanEditNarration { get; }

        internal ExportCellIssue(PackageCell cell, string label, string reason, bool canEditNarration = false)
        {
            Cell = cell;
            Label = label;
            Reason = reason;
            CanEditNarration = canEditNarration;
        }
    }

    public partial class DataExportModel : ObservableObject
    {
        private const string InspectInteractionPrompt = "従業員と交流を選択して検査してください。";
        private readonly MainWindowModel owner;
        private readonly CandidateStorage storage;
        private CellText current;
        private string outputDirectory = "";
        private string message;
        private string interactionInspection = InspectInteractionPrompt;
        private BitmapImage preview;
        public string OutputDirectory { get => outputDirectory; set { outputDirectory = value; OnPropertyChanged(); } }
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public string LastExportDirectory { get; private set; }
        public BitmapImage Preview { get => preview; private set { preview = value; OnPropertyChanged(); } }
        public AdoptedScene Adoption => current?.Adoption;
        public ICommand ChooseDirectory { get; }
        public ICommand CheckData { get; }
        public ICommand ExportCell { get; }
        public ICommand CheckNormalPlay { get; }
        public ICommand ExportNormalPlay { get; }
        public ICommand CheckInteraction { get; }
        public ICommand ExportInteraction { get; }
        public ICommand CheckAll { get; }
        public ICommand ExportAll { get; }
        public string AllInspection { get; private set; } = "全従業員・全交流の有効セルを検査します。";
        public IReadOnlyList<ExportCellIssue> AllIssues { get; private set; } = Array.Empty<ExportCellIssue>();
        public string InteractionInspection
        {
            get => interactionInspection;
            private set
            {
                if (interactionInspection == value) return;
                interactionInspection = value;
                OnPropertyChanged();
            }
        }
        private bool includeMatchPartner = true;
        private bool includeMoveIntensely = true;
        public bool IncludeMatchPartner
        {
            get => includeMatchPartner;
            set { includeMatchPartner = value; OnPropertyChanged(); }
        }
        public bool IncludeMoveIntensely
        {
            get => includeMoveIntensely;
            set { includeMoveIntensely = value; OnPropertyChanged(); }
        }

        public DataExportModel(MainWindowModel owner, string candidateDirectory)
        {
            this.owner = owner;
            storage = new CandidateStorage(candidateDirectory);
            InitializeSwitchEditor(Path.GetDirectoryName(StudioStorage.ResolveDataFile(candidateDirectory)));
            ChooseDirectory = new RelayCommand(() =>
            {
                using var dialog = new System.Windows.Forms.FolderBrowserDialog
                {
                    Description = "パッケージの出力先フォルダーを選択",
                    UseDescriptionForTitle = true,
                    ShowNewFolderButton = true
                };
                if (dialog.ShowDialog() == System.Windows.Forms.DialogResult.OK) OutputDirectory = dialog.SelectedPath;
            });
            CheckData = new RelayCommand(() => TryCheck());
            ExportCell = new RelayCommand(() => TryExport());
            CheckNormalPlay = new RelayCommand(() => TryPrepareNormalPlay(false));
            ExportNormalPlay = new RelayCommand(() => TryPrepareNormalPlay(true));
            CheckInteraction = new RelayCommand(() => TryPrepareInteraction(false));
            ExportInteraction = new RelayCommand(() => TryPrepareInteraction(true));
            CheckAll = new RelayCommand(() => TryPrepareAll(false));
            ExportAll = new RelayCommand(() => TryPrepareAll(true));
            owner.Matrix.Cells.CollectionChanged += (_, _) => InteractionInspection = InspectInteractionPrompt;
            owner.InteractionText.PropertyChanged += (sender, args) =>
            {
                if (args.PropertyName == nameof(InteractionTextModel.Current)) BindCurrent();
            };
            BindCurrent();
        }

        private void BindCurrent()
        {
            if (current != null) current.PropertyChanged -= CurrentChanged;
            current = owner.InteractionText.Current;
            if (current != null) current.PropertyChanged += CurrentChanged;
            Refresh();
        }
        private void CurrentChanged(object sender, PropertyChangedEventArgs args)
        {
            if (args.PropertyName != nameof(CellText.Adoption)) return;
            InteractionInspection = InspectInteractionPrompt;
            Refresh();
        }
        private void Refresh()
        {
            Preview = null;
            OnPropertyChanged(nameof(Adoption));
            Message = Adoption == null ? "選択セルの画像と従業員のセリフは未採用です。" : "選択セルの採用済みデータを確認してください。";
            if (Adoption != null) TryCheck();
        }

        private GamePackage Prepare(out byte[] png)
        {
            png = null;
            var character = owner.SelectedCharacter;
            var interaction = owner.InteractionList.SelectedInteraction;
            var cell = owner.Matrix.SelectedCell;
            if (!owner.InteractionText.CanEdit || character == null || interaction == null || cell == null || current == null)
                throw new InvalidDataException("キャラクター・交流・セルを選択してください。読込エラーがある場合は解消してください。");
            if (current.CharacterId != character.Id || current.InteractionId != interaction.Id
                || current.ActionId != cell.Action.Id || current.ReactionId != cell.Reaction.Id
                || !interaction.Actions.Any(a => a.Id == cell.Action.Id && a.Enabled))
                throw new InvalidDataException("選択セルと登録データが一致しません。交流Matrixで選び直してください。");
            var key = new PackageCell
            {
                CharacterId = current.CharacterId, InteractionId = current.InteractionId,
                ActionId = current.ActionId, ReactionId = current.ReactionId
            };
            var scene = PrepareScene(key, current.Adoption, out png);
            var package = BuildPackage(1, new[] { interaction }, new List<PackageScene> { scene });
            GamePackageStorage.Validate(package);
            return package;
        }

        private PackageScene PrepareScene(PackageCell key, AdoptedScene adoption, out byte[] png, int version = 1)
        {
            RequirePair(adoption);
            var image = ReadAdoptedImage(key, adoption, out var candidate);
            png = EncodePng(image);
            return BuildScene(key, adoption, candidate.Id, version);
        }

        private static byte[] EncodePng(BitmapImage image)
        {
            using var stream = new MemoryStream();
            SavePng(image, stream);
            return stream.ToArray();
        }

        private static void SavePng(BitmapImage image, Stream output)
        {
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            encoder.Save(output);
        }

        private static PackageScene BuildScene(PackageCell key, AdoptedScene adoption, string candidateId, int version)
        {
            PackageVariant MakeVariant(string id, string dialogue, string narration) => new PackageVariant
            {
                Id = id, Image = "images/image.png",
                Dialogue = new Dictionary<string, string> { ["ja"] = dialogue },
                Narration = GamePackageStorage.IsIndependent(version) ? null : new Dictionary<string, string> { ["ja"] = narration }
            };
            void AddOptionalText(PackageVariant variant, string customer, string player, string beforeDialogue)
            {
                if (version != GamePackageStorage.FullInteractionVersion) return;
                Dictionary<string, string> OptionalJapanese(string value) => string.IsNullOrWhiteSpace(value)
                    ? null : new Dictionary<string, string> { ["ja"] = value };
                variant.CustomerDialogue = OptionalJapanese(customer);
                variant.PlayerDialogue = OptionalJapanese(player);
                variant.PreDialogueNarration = OptionalJapanese(beforeDialogue);
            }

            void CheckText(int number, string dialogue, string narration)
            {
                if (string.IsNullOrWhiteSpace(dialogue))
                    throw new InvalidDataException($"採用済みの{number}案目に従業員のセリフがありません。");
                if (!GamePackageStorage.IsIndependent(version) && string.IsNullOrWhiteSpace(narration))
                    throw new InvalidDataException($"採用済みの{number}案目に発言後の描写がありません。版{version}用に「データ出力」で該当セルの「旧版の発言後の描写を編集」を開き、再採用してください。");
            }

            CheckText(1, adoption.Dialogue, adoption.Narration);
            var main = MakeVariant(candidateId, adoption.Dialogue, adoption.Narration);
            AddOptionalText(main, adoption.CustomerDialogue, adoption.PlayerDialogue, adoption.PreDialogueNarration);
            var variants = new List<PackageVariant> { main };
            if (version != 1 && adoption.AdditionalText != null)
            {
                foreach (var draft in adoption.AdditionalText)
                {
                    if (draft == null) throw new InvalidDataException("採用した文章案が不足しています。");
                    CheckText(variants.Count + 1, draft.EmployeeDialogue, draft.Narration);
                    var variant = MakeVariant(draft.Id, draft.EmployeeDialogue, draft.Narration);
                    AddOptionalText(variant, draft.CustomerDialogue, draft.PlayerDialogue, draft.PreDialogueNarration);
                    variants.Add(variant);
                }
            }
            return new PackageScene
            {
                CharacterId = key.CharacterId, InteractionId = key.InteractionId,
                ActionId = key.ActionId, ReactionId = key.ReactionId,
                Variants = variants
            };
        }

        private static void RequirePair(AdoptedScene adoption)
        {
            if (adoption == null) throw new InvalidDataException("未採用です。画像と従業員のセリフが必要です。");
            if (!adoption.HasImage) throw new InvalidDataException("画像が未採用です。「生成画像一覧」で画像を採用してください。");
            if (!adoption.HasDialogue) throw new InvalidDataException("従業員のセリフが未採用です。「従業員のセリフ」で文章を採用してください。");
        }

        private GenerationCandidate FindAdoptedCandidate(PackageCell key, AdoptedScene adoption)
        {
            if (adoption?.HasImage != true) throw new InvalidDataException("画像が未採用です。");
            var candidate = storage.Load(adoption.CandidateId) ?? throw new InvalidDataException("採用画像の候補データが見つかりません。");
            if (candidate.Status != "Completed" || candidate.CharacterId != key.CharacterId
                || candidate.InteractionId != key.InteractionId || candidate.ActionId != key.ActionId
                || candidate.ReactionId != key.ReactionId)
                throw new InvalidDataException("採用画像と選択セルの4つのID、または完了状態が一致しません。");
            return candidate;
        }

        internal BitmapImage ReadAdoptedImage(PackageCell key, AdoptedScene adoption, out GenerationCandidate candidate)
        {
            candidate = FindAdoptedCandidate(key, adoption);
            return GamePackageStorage.ReadImage(storage.ImagePath(candidate));
        }

        public bool TryPrepareInteraction(bool export)
        {
            var character = owner.SelectedCharacter;
            var interaction = owner.InteractionList.SelectedInteraction;
            if (character?.CharacterType != Character.EmployeeType || interaction == null)
            {
                InteractionInspection = "従業員と交流を選択してください。";
                return false;
            }

            return TryPrepareComplete(new[] { character }, new[] { interaction }, all: false, export);
        }

        public bool TryPrepareAll(bool export)
        {
            var employees = owner.Characters.Where(c => c.CharacterType == Character.EmployeeType).ToArray();
            var interactions = owner.InteractionList.Interactions.ToArray();
            if (employees.Length == 0 || interactions.Length == 0)
            {
                SetCompleteInspection(true, "全件出力には従業員と交流を1件以上登録してください。", Array.Empty<ExportCellIssue>());
                return false;
            }
            return TryPrepareComplete(employees, interactions, all: true, export);
        }

        internal bool TryOpenIssue(ExportCellIssue issue)
        {
            var key = issue.Cell;
            var employee = owner.Characters.FirstOrDefault(c => c.Id == key.CharacterId && c.CharacterType == Character.EmployeeType);
            var interaction = owner.InteractionList.Interactions.FirstOrDefault(i => i.Id == key.InteractionId);
            if (employee == null || interaction == null || !MatrixModel.EnabledCells(interaction)
                .Any(c => c.Action.Id == key.ActionId && c.Reaction.Id == key.ReactionId))
            {
                AllInspection = "対象セルが変更されました。全件を再検査してください。";
                OnPropertyChanged(nameof(AllInspection));
                return false;
            }

            owner.SelectedCharacter = employee;
            owner.InteractionList.SelectedInteraction = interaction;
            owner.Matrix.SelectedCell = owner.Matrix.Cells.First(c => c.Action.Id == key.ActionId && c.Reaction.Id == key.ReactionId);
            return true;
        }

        private void SetCompleteInspection(bool all, string status, IReadOnlyList<ExportCellIssue> issues)
        {
            if (all)
            {
                AllInspection = status;
                AllIssues = issues;
                OnPropertyChanged(nameof(AllInspection));
                OnPropertyChanged(nameof(AllIssues));
            }
            else
            {
                InteractionInspection = issues.Count == 0 ? status : status + Environment.NewLine
                    + string.Join(Environment.NewLine, issues.Select(issue => issue.Label + "：" + issue.Reason));
            }
        }

        private bool TryPrepareComplete(IReadOnlyList<Character> employees, IReadOnlyList<InteractionType> interactions,
            bool all, bool export)
        {
            var targetCount = 0;
            var adoptedCount = 0;
            var issues = new List<ExportCellIssue>();
            var scenes = new List<PackageScene>();
            var images = new List<(string Path, string Label)>();
            var version = IncludePersonality ? GamePackageStorage.PersonalityVersion : UseIndependentText ? GamePackageStorage.IndependentTextVersion : GamePackageStorage.FullInteractionVersion;
            var scope = all ? GamePackageStorage.AllInteractionsScope : GamePackageStorage.FullInteractionScope;
            var heading = all ? $"全件（従業員 {employees.Count} 人・交流 {interactions.Count} 種類）"
                : employees[0].Name + "／" + interactions[0].Name;
            try
            {
                var targets = from employee in employees
                              from interaction in interactions
                              from cell in MatrixModel.EnabledCells(interaction)
                              select (employee, interaction, cell);
                foreach (var (employee, interaction, cell) in targets)
                {
                    targetCount++;
                    var label = all ? employee.Name + "／" + interaction.Name + "／" + cell.Label : cell.Label;
                    var key = new PackageCell
                    {
                        CharacterId = employee.Id, InteractionId = interaction.Id,
                        ActionId = cell.Action.Id, ReactionId = cell.Reaction.Id
                    };
                    var adoption = owner.InteractionText.FindAdoption(key);
                    if (adoption?.Complete == true) adoptedCount++;
                    try
                    {
                        RequirePair(adoption);
                        var candidate = FindAdoptedCandidate(key, adoption);
                        var path = storage.ImagePath(candidate);
                        GamePackageStorage.ReadImage(path);
                        var scene = BuildScene(key, adoption, candidate.Id, version);
                        GamePackageStorage.ValidateVariants(scene, version);
                        if (export) images.Add((path, label));
                        scenes.Add(scene);
                    }
                    catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                    {
                        issues.Add(new ExportCellIssue(key, label, "採用画像のファイルが見つかりません。"));
                    }
                    catch (Exception ex) when (IsDataError(ex))
                    {
                        var missingNarration = !UseIndependentText && adoption?.Complete == true && (string.IsNullOrWhiteSpace(adoption.Narration)
                            || adoption.AdditionalText?.Any(d => string.IsNullOrWhiteSpace(d?.Narration)) == true);
                        issues.Add(new ExportCellIssue(key, label, ex.Message, missingNarration));
                    }
                }
            }
            catch (Exception ex) when (IsDataError(ex))
            {
                SetCompleteInspection(all, ex.Message, issues);
                return false;
            }

            if (UseIndependentText) heading = (UseRuleVersion3 ? $"版{version}　ルール版3　" : UseRuleVersion2 ? "版4　ルール版2　" : "版4　ルール版1　") + heading;
            heading += $"：対象 {targetCount} セル、採用済み {adoptedCount} セル、出力可能 {scenes.Count} セル";
            try
            {
                if (GamePackageStorage.IsIndependent(version) && (UseRuleVersion2 || UseRuleVersion3))
                {
                    int CountCells(string action) => scenes.Count(scene => scene.ActionId == action);
                    heading += Environment.NewLine + $"特殊素材（出力可能セル数） 心をつかむ {CountCells(NormalPlayRulesV2.Capture)}、"
                        + $"心を開く {CountCells(NormalPlayRulesV2.Open)}、同時発動 {CountCells(NormalPlayRulesV2.Together)}";
                }
                var package = BuildPackage(version, interactions, scenes, scope);
                if (UseIndependentText)
                    heading += Environment.NewLine + AddIndependentText(package, employees, all);
                if (UseRuleVersion3)
                    heading += Environment.NewLine + AddSwitchOuts(package);
                if (targetCount == 0 || issues.Count > 0)
                {
                    var incomplete = targetCount == 0 ? heading + Environment.NewLine + "有効なセルがありません。" : heading;
                    SetCompleteInspection(all, incomplete, issues);
                    return false;
                }
                if (export)
                {
                    if (string.IsNullOrWhiteSpace(OutputDirectory))
                        throw new InvalidDataException("出力先フォルダーを指定してください。");
                    LastExportDirectory = GamePackageStorage.ExportComplete(OutputDirectory, package, (index, destination) =>
                    {
                        var source = images[index];
                        try
                        {
                            var image = GamePackageStorage.ReadImage(source.Path);
                            using var output = File.Create(destination);
                            SavePng(image, output);
                        }
                        catch (Exception ex) when (IsDataError(ex))
                        {
                            throw new InvalidDataException(source.Label + "：" + ex.Message, ex);
                        }
                    });
                    OnPropertyChanged(nameof(LastExportDirectory));
                }
                else GamePackageStorage.Validate(package);
                var status = export ? (all ? "全件を出力しました。" : "この交流をすべて出力しました。") : "すべての対象セルを出力できます。";
                if (export && UseIndependentText) status += Environment.NewLine + LastExportDirectory;
                SetCompleteInspection(all, heading + Environment.NewLine + status, issues);
                return true;
            }
            catch (Exception ex) when (IsDataError(ex))
            {
                SetCompleteInspection(all, heading + Environment.NewLine + "出力できません：" + ex.Message, issues);
                return false;
            }
        }

        private GamePackage BuildPackage(int version, IEnumerable<InteractionType> interactions, List<PackageScene> scenes, string scope = "partial")
        {
            bool include = version == GamePackageStorage.PersonalityVersion;
            foreach (var character in owner.Characters)
            {
                if (character.PersonalityError != null)
                    throw new InvalidDataException(character.Id + " " + character.PersonalityError);
                if (!include && !OmitPersonality && character.HasPersonality)
                    throw new InvalidDataException("個性を含めて版5で出力するか、旧形式に個性を含めないことを確認してください。");
            }
            return new GamePackage
            {
                PersonalityVersion = include ? PersonalityContract.Version : 0,
                SchemaVersion = version, DefaultLanguage = "ja",
                RuleVersion = version == 2 ? 1 :
                    GamePackageStorage.IsIndependent(version) ? (UseRuleVersion3 ? 3 : UseRuleVersion2 ? 2 : 0) : 0,
                Scope = new PackageScope { Mode = scope, Cells = scenes.Select(scene => new PackageCell
                {
                    CharacterId = scene.CharacterId, InteractionId = scene.InteractionId,
                    ActionId = scene.ActionId, ReactionId = scene.ReactionId
                }).ToList() },
                // Include participants and their preferences, but no authoring prompts or history.
                Features = owner.FeatureList.Features.Select(f => new PackageFeature { Id = f.Id, Name = f.Name }).ToList(),
                Characters = owner.Characters.Select(c => new PackageCharacter
                {
                    Id = c.Id, Name = c.Name, CharacterType = c.CharacterType,
                    PersonalityId = include && c.CharacterType == Character.EmployeeType ? c.PersonalityId : null,
                    ReactionStyleId = include && c.CharacterType == Character.EmployeeType ? c.ReactionStyleId : null,
                    SkillId = include && c.CharacterType == Character.EmployeeType ? c.SkillId : null,
                    FeatureIds = c.FeatureIds?.ToList(), PreferredFeatureIds = c.PreferredFeatureIds?.ToList()
                }).ToList(),
                Interactions = interactions.Select(interaction => new PackageInteraction
                {
                    Id = interaction.Id, Name = interaction.Name,
                    Actions = interaction.Actions.Where(a => a.Enabled && (version != 2 || scenes.Any(s => s.ActionId == a.Id))).Select(a => new PackageLabel { Id = a.Id, Name = a.Label }).ToList(),
                    Reactions = interaction.Reactions.Select(r => new PackageLabel { Id = r.Id, Name = r.Label }).ToList()
                }).ToList(),
                Scenes = scenes
            };
        }

        public bool TryPrepareNormalPlay(bool export)
        {
            var details = new List<string>();
            try
            {
                var character = owner.SelectedCharacter;
                var interaction = owner.InteractionList.SelectedInteraction;
                if (character?.CharacterType != Character.EmployeeType || interaction == null)
                    throw new InvalidDataException("従業員と交流を選択してください。");
                var actions = new List<string>();
                if (IncludeMatchPartner) actions.Add("match_partner");
                if (IncludeMoveIntensely) actions.Add("move_intensely");
                if (actions.Count == 0) throw new InvalidDataException("出力する行動を選択してください。");

                var scenes = new List<PackageScene>();
                var images = new List<byte[]>();
                foreach (var actionId in actions)
                {
                    var action = interaction.Actions.FirstOrDefault(a => a.Id == actionId);
                    var actionLabel = new InteractionAction { Id = actionId }.Label;
                    // Rule version 1 gives both reactions positive weight for either action.
                    foreach (var reactionId in new[] { "normal", "confused" })
                    {
                        var label = actionLabel + " × " + new InteractionReaction { Id = reactionId }.Label;
                        try
                        {
                            if (action?.Enabled != true) throw new InvalidDataException("この行動は交流で有効になっていません。");
                            if (!interaction.Reactions.Any(r => r.Id == reactionId))
                                throw new InvalidDataException("この反応は交流に登録されていません。");
                            var key = new PackageCell
                            {
                                CharacterId = character.Id, InteractionId = interaction.Id,
                                ActionId = actionId, ReactionId = reactionId
                            };
                            scenes.Add(PrepareScene(key, owner.InteractionText.FindAdoption(key), out var png, version: 2));
                            images.Add(png);
                            details.Add(label + "：出力可能");
                        }
                        catch (Exception ex) when (IsDataError(ex))
                        {
                            details.Add(label + "：" + ex.Message);
                        }
                    }
                }

                var heading = character.Name + "／" + interaction.Name;
                var listing = Environment.NewLine + string.Join(Environment.NewLine, details);
                if (scenes.Count != details.Count)
                {
                    Message = heading + "：必要な素材が不足しています。" + listing;
                    return false;
                }
                var package = BuildPackage(2, new[] { interaction }, scenes);
                GamePackageStorage.Validate(package);
                if (export)
                {
                    if (string.IsNullOrWhiteSpace(OutputDirectory))
                        throw new InvalidDataException("出力先フォルダーを指定してください。");
                    LastExportDirectory = GamePackageStorage.ExportNormalPlay(OutputDirectory, package, images);
                    OnPropertyChanged(nameof(LastExportDirectory));
                }
                Message = heading + (export ? "：通常交流を出力しました。" : "：通常交流を出力できます。") + listing;
                return true;
            }
            catch (Exception ex) when (IsDataError(ex))
            {
                Message = "通常交流：" + ex.Message;
                return false;
            }
        }

        internal string CellDescription => (owner.SelectedCharacter?.Name ?? "未選択") + "／"
            + (owner.InteractionList.SelectedInteraction?.Name ?? "未選択") + "／" + (owner.Matrix.SelectedCell?.Label ?? "未選択");
        internal static bool IsDataError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException
            || ex is InvalidDataException || ex is JsonException || ex is ArgumentException
            || ex is FormatException || ex is NotSupportedException || ex is InvalidOperationException || ex is System.Security.SecurityException
            || ex is System.Runtime.InteropServices.COMException;

        public bool TryCheck()
        {
            try
            {
                Prepare(out _);
                Preview = GamePackageStorage.ReadImage(storage.ImagePath(storage.Load(Adoption.CandidateId)));
                Message = CellDescription + "：画像・セリフ・発言後の描写と参照IDを確認しました。1セルを部分出力できます。";
                return true;
            }
            catch (Exception ex) when (IsDataError(ex))
            {
                Preview = null;
                Message = CellDescription + "：" + ex.Message;
                return false;
            }
        }

        public bool TryExport()
        {
            try
            {
                if (string.IsNullOrWhiteSpace(OutputDirectory)) throw new InvalidDataException("出力先フォルダーを指定してください。");
                var package = Prepare(out var png);
                LastExportDirectory = GamePackageStorage.Export(OutputDirectory, package, png);
                OnPropertyChanged(nameof(LastExportDirectory));
                Message = CellDescription + "：採用済みの1組を出力しました。";
                return true;
            }
            catch (Exception ex) when (IsDataError(ex))
            {
                Message = CellDescription + "：出力できません：" + ex.Message;
                return false;
            }
        }
    }
}
