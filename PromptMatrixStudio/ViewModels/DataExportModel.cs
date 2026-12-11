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
        private readonly MainWindowModel owner;
        private readonly CandidateStorage storage;
        private CellText current;
        private string outputDirectory = "";
        private string message;
        private BitmapImage preview;
        public string OutputDirectory { get => outputDirectory; set { outputDirectory = value; OnPropertyChanged(); } }
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public string LastExportDirectory { get; private set; }
        public BitmapImage Preview { get => preview; private set { preview = value; OnPropertyChanged(); } }
        public AdoptedScene Adoption => current?.Adoption;
        public ICommand ChooseDirectory { get; }
        public ICommand CheckData { get; }
        public ICommand ExportCell { get; }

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
            if (args.PropertyName == nameof(CellText.Adoption)) Refresh();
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
            var adoption = current.Adoption ?? throw new InvalidDataException("このセルは未採用です。生成画像一覧で画像と文章を採用してください。");
            var candidate = storage.Load(adoption.CandidateId) ?? throw new InvalidDataException("採用画像の候補データが見つかりません。");
            if (candidate.Status != "Completed" || candidate.CharacterId != current.CharacterId
                || candidate.InteractionId != current.InteractionId || candidate.ActionId != current.ActionId
                || candidate.ReactionId != current.ReactionId)
                throw new InvalidDataException("採用画像と選択セルの4つのID、または完了状態が一致しません。");
            var image = GamePackageStorage.ReadImage(storage.ImagePath(candidate));
            // Normalize the copied asset to PNG and release the source before publishing the package.
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(image));
            using (var stream = new MemoryStream()) { encoder.Save(stream); png = stream.ToArray(); }
            var scene = new PackageScene
            {
                CharacterId = current.CharacterId, InteractionId = current.InteractionId,
                ActionId = current.ActionId, ReactionId = current.ReactionId,
                Variants = new List<PackageVariant> { new PackageVariant
                {
                    Id = candidate.Id, Image = "images/image.png",
                    Dialogue = new Dictionary<string, string> { ["ja"] = adoption.Dialogue },
                    Narration = new Dictionary<string, string> { ["ja"] = adoption.Narration }
                } }
            };
            var package = new GamePackage
            {
                SchemaVersion = 1, DefaultLanguage = "ja",
                Scope = new PackageScope { Mode = "partial", Cells = new List<PackageCell> { new PackageCell
                {
                    CharacterId = scene.CharacterId, InteractionId = scene.InteractionId,
                    ActionId = scene.ActionId, ReactionId = scene.ReactionId
                } } },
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
                    Actions = interaction.Actions.Where(a => a.Enabled).Select(a => new PackageLabel { Id = a.Id, Name = a.Label }).ToList(),
                    Reactions = interaction.Reactions.Select(r => new PackageLabel { Id = r.Id, Name = r.Label }).ToList()
                } },
                Scenes = new List<PackageScene> { scene }
            };
            GamePackageStorage.Validate(package);
            return package;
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
