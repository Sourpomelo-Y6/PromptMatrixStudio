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
    public class DataExportModel : ObservableObject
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
            CheckInteraction = new RelayCommand(InspectInteraction);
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
            Message = Adoption == null ? "選択セルは未採用です。生成画像一覧で画像と文章を採用してください。" : "選択セルの採用済みデータを確認してください。";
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
            var package = BuildPackage(1, character, interaction, new List<PackageScene> { scene });
            GamePackageStorage.Validate(package);
            return package;
        }

        private PackageScene PrepareScene(PackageCell key, AdoptedScene adoption, out byte[] png, bool includeAlternatives = false)
        {
            var image = ReadAdoptedImage(key, adoption, out var candidate);
            // Normalize the copied asset to PNG and release the source before publishing the package.
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = new MemoryStream()) { encoder.Save(stream); png = stream.ToArray(); }
            PackageVariant MakeVariant(string id, string dialogue, string narration) => new PackageVariant
            {
                Id = id, Image = "images/image.png",
                Dialogue = new Dictionary<string, string> { ["ja"] = dialogue },
                Narration = new Dictionary<string, string> { ["ja"] = narration }
            };
            var variants = new List<PackageVariant> { MakeVariant(candidate.Id, adoption.Dialogue, adoption.Narration) };
            if (includeAlternatives && adoption.AdditionalText != null)
                variants.AddRange(adoption.AdditionalText.Select(draft => MakeVariant(draft.Id, draft.EmployeeDialogue, draft.Narration)));
            return new PackageScene
            {
                CharacterId = key.CharacterId, InteractionId = key.InteractionId,
                ActionId = key.ActionId, ReactionId = key.ReactionId,
                Variants = variants
            };
        }

        private BitmapImage ReadAdoptedImage(PackageCell key, AdoptedScene adoption, out GenerationCandidate candidate)
        {
            if (adoption == null) throw new InvalidDataException("未採用です。生成画像一覧で画像と文章を採用してください。");
            if (string.IsNullOrWhiteSpace(adoption.Dialogue) || string.IsNullOrWhiteSpace(adoption.Narration))
                throw new InvalidDataException("採用済みのセリフまたは描写文が不足しています。");
            candidate = storage.Load(adoption.CandidateId) ?? throw new InvalidDataException("採用画像の候補データが見つかりません。");
            if (candidate.Status != "Completed" || candidate.CharacterId != key.CharacterId
                || candidate.InteractionId != key.InteractionId || candidate.ActionId != key.ActionId
                || candidate.ReactionId != key.ReactionId)
                throw new InvalidDataException("採用画像と選択セルの4つのID、または完了状態が一致しません。");
            return GamePackageStorage.ReadImage(storage.ImagePath(candidate));
        }

        private void InspectInteraction()
        {
            var character = owner.SelectedCharacter;
            var interaction = owner.InteractionList.SelectedInteraction;
            if (character?.CharacterType != Character.EmployeeType || interaction == null)
            {
                InteractionInspection = "従業員と交流を選択してください。";
                return;
            }

            var cells = owner.Matrix.Cells;
            var adoptedCount = 0;
            var issues = new List<string>();
            try
            {
                foreach (var cell in cells)
                {
                    var key = new PackageCell
                    {
                        CharacterId = character.Id, InteractionId = interaction.Id,
                        ActionId = cell.Action.Id, ReactionId = cell.Reaction.Id
                    };
                    var adoption = owner.InteractionText.FindAdoption(key);
                    if (adoption != null) adoptedCount++;
                    try
                    {
                        ReadAdoptedImage(key, adoption, out _);
                    }
                    catch (Exception ex) when (ex is FileNotFoundException || ex is DirectoryNotFoundException)
                    {
                        issues.Add(cell.Label + "：採用画像のファイルが見つかりません。");
                    }
                    catch (Exception ex) when (IsDataError(ex))
                    {
                        issues.Add(cell.Label + "：" + ex.Message);
                    }
                }
            }
            catch (InvalidDataException ex)
            {
                InteractionInspection = ex.Message;
                return;
            }

            var heading = $"{character.Name}／{interaction.Name}：対象 {cells.Count} セル、採用済み {adoptedCount} セル、出力可能 {cells.Count - issues.Count} セル";
            var details = cells.Count == 0 ? "有効なセルがありません。"
                : issues.Count == 0 ? "すべての対象セルに採用済みの画像・セリフ・描写文があります。"
                : string.Join(Environment.NewLine, issues);
            InteractionInspection = heading + Environment.NewLine + details;
        }

        private GamePackage BuildPackage(int version, Character character, InteractionType interaction, List<PackageScene> scenes)
        {
            return new GamePackage
            {
                SchemaVersion = version, RuleVersion = version == 2 ? 1 : 0, DefaultLanguage = "ja",
                Scope = new PackageScope { Mode = "partial", Cells = scenes.Select(scene => new PackageCell
                {
                    CharacterId = character.Id, InteractionId = scene.InteractionId,
                    ActionId = scene.ActionId, ReactionId = scene.ReactionId
                }).ToList() },
                // Include participants and their preferences, but no authoring prompts or history.
                Features = owner.FeatureList.Features.Select(f => new PackageFeature { Id = f.Id, Name = f.Name }).ToList(),
                Characters = owner.Characters.Select(c => new PackageCharacter
                {
                    Id = c.Id, Name = c.Name, CharacterType = c.CharacterType,
                    FeatureIds = c.FeatureIds?.ToList(), PreferredFeatureIds = c.PreferredFeatureIds?.ToList()
                }).ToList(),
                Interactions = new List<PackageInteraction> { new PackageInteraction
                {
                    Id = interaction.Id, Name = interaction.Name,
                    Actions = interaction.Actions.Where(a => a.Enabled && (version == 1 || scenes.Any(s => s.ActionId == a.Id))).Select(a => new PackageLabel { Id = a.Id, Name = a.Label }).ToList(),
                    Reactions = interaction.Reactions.Select(r => new PackageLabel { Id = r.Id, Name = r.Label }).ToList()
                } },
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
                            scenes.Add(PrepareScene(key, owner.InteractionText.FindAdoption(key), out var png, includeAlternatives: true));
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
                var package = BuildPackage(2, character, interaction, scenes);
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

        private string CellDescription => (owner.SelectedCharacter?.Name ?? "未選択") + "／"
            + (owner.InteractionList.SelectedInteraction?.Name ?? "未選択") + "／" + (owner.Matrix.SelectedCell?.Label ?? "未選択");
        private static bool IsDataError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException
            || ex is InvalidDataException || ex is JsonException || ex is ArgumentException
            || ex is FormatException || ex is NotSupportedException || ex is InvalidOperationException || ex is System.Security.SecurityException;

        public bool TryCheck()
        {
            try
            {
                Prepare(out _);
                Preview = GamePackageStorage.ReadImage(storage.ImagePath(storage.Load(Adoption.CandidateId)));
                Message = CellDescription + "：画像・セリフ・描写文と参照IDを確認しました。1セルを部分出力できます。";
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
