using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Globalization;
using System.IO;
using System.Net.Http;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace PromptMatrixStudio.ViewModels
{
    public partial class ImageGenerationModel
    {
        private CandidateStorage candidates;
        private ComfyGenerationClient generationClient;
        private Func<bool> saveProject;
        private CancellationTokenSource generationCancellation;
        private bool isGenerating;
        private bool generationLoadFailed;
        private string seed = "0";
        private string generationMessage;
        private GenerationCandidate lastCandidate;
        private BitmapImage generatedImage;

        public string Seed
        {
            get => seed;
            set { seed = value; OnPropertyChanged(); }
        }
        public bool IsGenerating
        {
            get => isGenerating;
            private set { isGenerating = value; OnPropertyChanged(); CommandManager.InvalidateRequerySuggested(); }
        }
        public string GenerationMessage
        {
            get => generationMessage;
            private set { generationMessage = value; OnPropertyChanged(); }
        }
        public GenerationCandidate LastCandidate
        {
            get => lastCandidate;
            private set
            {
                lastCandidate = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(GeneratedTarget));
                OnPropertyChanged(nameof(CanResume));
            }
        }
        public string GeneratedTarget => LastCandidate == null ? "" :
            LastCandidate.CharacterName + " / " + LastCandidate.InteractionName + " / " + LastCandidate.CellLabel;
        public BitmapImage GeneratedImage
        {
            get => generatedImage;
            private set { generatedImage = value; OnPropertyChanged(); }
        }
        public bool CanResume => !IsGenerating && !HasOpenBatch && !generationLoadFailed && LastCandidate != null
            && !string.IsNullOrWhiteSpace(LastCandidate.PromptId)
            && LastCandidate.Status != "Completed" && LastCandidate.Status != "Failed";
        public ICommand GenerateImage { get; private set; }
        public ICommand ResumeImage { get; private set; }
        public ICommand StopWaiting { get; private set; }

        private void InitializeGeneration(Func<bool> projectSaver, ComfyGenerationClient client)
        {
            saveProject = projectSaver;
            generationClient = client ?? new ComfyGenerationClient();
            candidates = new CandidateStorage(Path.Combine(Path.GetDirectoryName(storagePath), "generated"));
            GenerateImage = new Common.RelayCommand(async () => await GenerateAsync(),
                () => HasSelection && !IsGenerating && !HasOpenBatch && !loadFailed && !generationLoadFailed);
            ResumeImage = new Common.RelayCommand(async () => await ResumeAsync(), () => CanResume);
            StopWaiting = new Common.RelayCommand(() => generationCancellation?.Cancel(), () => IsGenerating);
            try
            {
                LastCandidate = candidates.LoadLatest();
                if (LastCandidate == null) return;
                if (LastCandidate.Status == "Completed")
                {
                    GeneratedImage = DecodeImage(File.ReadAllBytes(candidates.ImagePath(LastCandidate)));
                    GenerationMessage = "前回の生成画像を読み込みました。";
                }
                else if (!string.IsNullOrWhiteSpace(LastCandidate.PromptId))
                    GenerationMessage = LastCandidate.Status == "Failed" ? LastCandidate.Error
                        : "前回の生成は結果待ちです。「結果を再取得」で続けられます。";
                else GenerationMessage = "前回の送信結果を確認できません。ComfyUIの履歴を確認してください。";
            }
            catch (Exception ex) when (IsGenerationError(ex))
            {
                generationLoadFailed = true;
                GenerationMessage = "生成候補を読み込めません。保存データを確認して再起動してください：" + ex.Message;
            }
        }

        public async Task GenerateAsync()
        {
            if (IsGenerating || HasOpenBatch || !HasSelection || loadFailed || generationLoadFailed) return;
            GenerationCandidate candidate = null;
            IsGenerating = true;
            generationCancellation = new CancellationTokenSource();
            try
            {
                if (!ulong.TryParse(Seed, NumberStyles.None, CultureInfo.InvariantCulture, out var seedValue))
                    throw new InvalidDataException("seedには0～18446744073709551615の整数を入力してください。");
                if (!Comfy.Validate()) throw new InvalidDataException(Comfy.WorkflowMessage);
                // Capture every mutable input before the first asynchronous operation.
                candidate = matrix.CaptureGenerationTarget();
                candidate.Positive = PositivePreview;
                candidate.Negative = NegativePreview;
                candidate.Seed = seedValue;
                candidate.ServerUrl = Comfy.ServerUrl.Trim();
                ComfyGenerationClient.Address(candidate.ServerUrl);
                candidate.WorkflowJson = ApiWorkflow.BuildPrompt(Common.StudioStorage.ResolveDataFile(Comfy.WorkflowPath),
                    Comfy.PositiveInput, Comfy.NegativeInput, Comfy.SeedInput,
                    candidate.Positive, candidate.Negative, seedValue);
                if (saveProject != null && !saveProject())
                    throw new InvalidDataException("対象のキャラクター・交流・セル設定を保存できません。各タブの表示を確認してください。");
                if (!TrySave() || !Comfy.TrySave())
                    throw new InvalidDataException("画像生成設定を保存できません。" + Message + " " + Comfy.Message);
                await SubmitCandidateAsync(candidate);
                await CollectCandidateAsync(candidate);
            }
            catch (Exception ex) when (IsGenerationError(ex)) { RecordFailure(candidate, ex); }
            finally { FinishGeneration(); }
        }

        private async Task SubmitCandidateAsync(GenerationCandidate candidate)
        {
            generationCancellation.Token.ThrowIfCancellationRequested();
            candidates.Save(candidate);
            LastCandidate = candidate;
            GeneratedImage = null;
            candidate.Status = "Sending";
            candidates.Save(candidate);
            GenerationMessage = "ComfyUIへ送信しています… " + GeneratedTarget;
            candidate.PromptId = await generationClient.SubmitAsync(candidate, generationCancellation.Token);
            candidate.Status = "Pending";
            candidates.Save(candidate);
        }

        public async Task ResumeAsync()
        {
            if (!CanResume) return;
            var candidate = LastCandidate;
            IsGenerating = true;
            generationCancellation = new CancellationTokenSource();
            try { await CollectCandidateAsync(candidate); }
            catch (Exception ex) when (IsGenerationError(ex)) { RecordFailure(candidate, ex); }
            finally { FinishGeneration(); }
        }

        private async Task CollectCandidateAsync(GenerationCandidate candidate)
        {
            GenerationMessage = "ComfyUIの結果を取得しています… 実行ID " + candidate.PromptId;
            var progress = new Progress<string>(text =>
            {
                if (IsGenerating && LastCandidate == candidate) GenerationMessage = text;
            });
            var result = await generationClient.CollectAsync(candidate, progress, generationCancellation.Token);
            var preview = DecodeImage(result.Bytes);
            using var png = new MemoryStream();
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(preview));
            encoder.Save(png);
            candidate.OutputNodeId = result.NodeId;
            candidate.SourceFilename = result.Filename;
            candidate.SourceSubfolder = result.Subfolder;
            candidate.SourceType = result.Type;
            candidates.SaveImage(candidate, png.ToArray());
            GeneratedImage = preview;
            OnPropertyChanged(nameof(LastCandidate));
            GenerationMessage = "1枚の画像を候補として保存しました。 " + GeneratedTarget
                + " / seed " + candidate.Seed + " / 実行ID " + candidate.PromptId;
        }

        private static BitmapImage DecodeImage(byte[] bytes)
        {
            using var stream = new MemoryStream(bytes);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }

        private void RecordFailure(GenerationCandidate candidate, Exception ex)
        {
            var text = ex is OperationCanceledException ? "結果の取得を停止しました。" : ex.Message;
            if (candidate != null && LastCandidate == candidate)
            {
                if (ex is GenerationFailedException) candidate.Status = "Failed";
                else candidate.Status = string.IsNullOrWhiteSpace(candidate.PromptId) ? "Unknown" : "Pending";
                candidate.Error = text;
                try { candidates.Save(candidate); }
                catch (Exception saveError) when (IsGenerationError(saveError))
                {
                    text += " 候補の状態を保存できません：" + saveError.Message;
                }
                if (candidate.Status == "Pending") text += "「結果を再取得」で同じ実行IDから続けられます。";
                if (candidate.Status == "Unknown") text += "送信結果が不明です。再生成前にComfyUIの履歴を確認してください。";
            }
            GenerationMessage = "生成処理を完了できませんでした：" + text;
        }

        private void FinishGeneration()
        {
            generationCancellation?.Dispose();
            generationCancellation = null;
            IsGenerating = false;
            OnPropertyChanged(nameof(CanResume));
        }

        private static bool IsGenerationError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException
            || ex is HttpRequestException || ex is OperationCanceledException || ex is TimeoutException
            || ex is JsonException || ex is InvalidDataException || ex is InvalidOperationException
            || ex is ArgumentException || ex is NotSupportedException || ex is FormatException
            || ex is GenerationFailedException;
    }
}
