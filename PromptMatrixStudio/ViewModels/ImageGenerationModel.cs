using PromptMatrixStudio.Common;
using System;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public partial class ImageGenerationModel : ObservableObject
    {
        private readonly MatrixModel matrix;
        private readonly string storagePath;
        private bool loadFailed;
        private string basePositive = "";
        private string baseNegative = "";
        private string message;

        public ComfySetupModel Comfy { get; }

        public string BasePositive
        {
            get => basePositive;
            set
            {
                if (basePositive == value) return;
                basePositive = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(PositivePreview));
            }
        }

        public string BaseNegative
        {
            get => baseNegative;
            set
            {
                if (baseNegative == value) return;
                baseNegative = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(NegativePreview));
            }
        }

        public bool HasSelection => matrix.HasCell;
        public string PositivePreview => !HasSelection ? "" : string.Join(", ",
            new[] { BasePositive, matrix.CombinedPrompt }
                .Where(text => !string.IsNullOrWhiteSpace(text)).Select(text => text.Trim()));
        public string NegativePreview => BaseNegative ?? "";
        public string SelectionMessage => HasSelection
            ? "交流Matrixで選択中のセル"
            : "交流Matrixでキャラクター・交流・セルを選択してください。";
        public string Message
        {
            get => message;
            private set { message = value; OnPropertyChanged(); }
        }
        public ICommand SaveSettings { get; }

        public ImageGenerationModel(MatrixModel matrix, string path, Func<bool> projectSaver = null,
            Services.ComfyGenerationClient generationClient = null)
        {
            this.matrix = matrix;
            storagePath = StudioStorage.ResolveDataFile(path);
            Comfy = new ComfySetupModel(Path.Combine(Path.GetDirectoryName(storagePath), "comfy-settings.json"));
            SaveSettings = new RelayCommand(() => TrySave(), () => !loadFailed);
            try
            {
                if (File.Exists(storagePath))
                {
                    var settings = JsonSerializer.Deserialize<GenerationSettings>(File.ReadAllText(storagePath))
                        ?? throw new InvalidDataException("画像生成の基礎設定が空です。");
                    basePositive = settings.BasePositive ?? "";
                    baseNegative = settings.BaseNegative ?? "";
                    seed = settings.Seed ?? "0";
                    Message = "基礎設定を読み込みました。";
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                || ex is JsonException || ex is InvalidDataException)
            {
                loadFailed = true;
                Message = "基礎設定の読み込みに失敗しました。保存データを確認して再起動してください：" + ex.Message;
            }

            InitializeGeneration(projectSaver, generationClient);
            InitializeBatch();
            matrix.PropertyChanged += (sender, args) =>
            {
                if (args.PropertyName == nameof(MatrixModel.CombinedPrompt)
                    || args.PropertyName == nameof(MatrixModel.HasCell))
                {
                    OnPropertyChanged(nameof(PositivePreview));
                    OnPropertyChanged(nameof(HasSelection));
                    OnPropertyChanged(nameof(SelectionMessage));
                    OnPropertyChanged(nameof(CanPrepareBatch));
                    CommandManager.InvalidateRequerySuggested();
                }
            };
        }

        public bool TrySave()
        {
            if (loadFailed) return false;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(storagePath));
                var settings = new GenerationSettings { BasePositive = BasePositive, BaseNegative = BaseNegative, Seed = Seed };
                var temporaryPath = storagePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings,
                    new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporaryPath, storagePath, true);
                Message = "画像生成の基礎設定を保存しました。";
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Message = "基礎設定の保存に失敗しました：" + ex.Message;
                return false;
            }
        }

        public class GenerationSettings
        {
            public string Seed { get; set; } = "0";
            public string BasePositive { get; set; } = "";
            public string BaseNegative { get; set; } = "";
        }
    }
}
