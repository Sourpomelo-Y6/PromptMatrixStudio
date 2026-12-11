using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace PromptMatrixStudio.ViewModels
{
    public class GalleryCandidate : ObservableObject
    {
        private bool isAdopted;
        public bool IsAdopted
        {
            get => isAdopted;
            set
            {
                if (isAdopted == value) return;
                isAdopted = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(AdoptionLabel));
            }
        }
        public string AdoptionLabel => IsAdopted ? "採用済み" : "";
        public GenerationCandidate Candidate { get; }
        public BitmapImage Thumbnail { get; }
        public string ImageError { get; }
        public string CreatedAtLabel => Candidate.CreatedAt.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss zzz");
        public string SeedLabel => "seed " + Candidate.Seed;

        public GalleryCandidate(GenerationCandidate candidate, BitmapImage thumbnail, string imageError)
        {
            Candidate = candidate;
            Thumbnail = thumbnail;
            ImageError = imageError;
        }
    }

    public partial class ImageGalleryModel : ObservableObject
    {
        private readonly MainWindowModel owner;
        private readonly CandidateStorage storage;
        private GalleryCandidate selectedCandidate;
        private BitmapImage preview;
        private string message;
        private string previewMessage;

        public ObservableCollection<GalleryCandidate> Candidates { get; } = new ObservableCollection<GalleryCandidate>();
        public GalleryCandidate SelectedCandidate
        {
            get => selectedCandidate;
            set
            {
                selectedCandidate = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSelection));
                Preview = null;
                PreviewMessage = "";
                if (value == null) return;
                try { Preview = LoadImage(storage.ImagePath(value.Candidate), 0); }
                catch (Exception ex) when (IsImageError(ex))
                {
                    PreviewMessage = "候補画像を表示できません：" + ex.Message;
                }
            }
        }
        public bool HasSelection => SelectedCandidate != null;
        public BitmapImage Preview
        {
            get => preview;
            private set { preview = value; OnPropertyChanged(); UpdateAdoptionCommands(); }
        }
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public string PreviewMessage { get => previewMessage; private set { previewMessage = value; OnPropertyChanged(); } }
        public ICommand RefreshCandidates { get; }

        public ImageGalleryModel(MainWindowModel owner, string directory)
        {
            this.owner = owner;
            storage = new CandidateStorage(directory);
            RefreshCandidates = new RelayCommand(Refresh);
            InitializeAdoption();
            owner.Matrix.PropertyChanged += MatrixChanged;
            owner.ImageGeneration.PropertyChanged += GeneratedImageChanged;
            Refresh();
        }

        private void MatrixChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MatrixModel.SelectedCell)) Refresh();
        }

        private void GeneratedImageChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(ImageGenerationModel.GeneratedImage)
                && owner.ImageGeneration.GeneratedImage != null) Refresh();
        }

        public void Refresh()
        {
            var previousId = SelectedCandidate?.Candidate.Id;
            Candidates.Clear();
            SelectedCandidate = null;
            if (!owner.Matrix.HasCell)
            {
                Message = "交流Matrixでキャラクター・交流・セルを選択してください。";
                return;
            }
            try
            {
                var cell = owner.Matrix.SelectedCell;
                var candidates = storage.LoadCompletedForCell(owner.SelectedCharacter.Id,
                    owner.InteractionList.SelectedInteraction.Id, cell.Action.Id, cell.Reaction.Id, out var warnings);
                var imageErrors = 0;
                foreach (var candidate in candidates)
                {
                    BitmapImage thumbnail = null;
                    string error = "";
                    try { thumbnail = LoadImage(storage.ImagePath(candidate), 180); }
                    catch (Exception ex) when (IsImageError(ex))
                    {
                        imageErrors++;
                        error = "画像を読み込めません。";
                    }
                    Candidates.Add(new GalleryCandidate(candidate, thumbnail, error));
                }
                SelectedCandidate = Candidates.FirstOrDefault(item => item.Candidate.Id == previousId)
                    ?? Candidates.FirstOrDefault();
                Message = Candidates.Count == 0 ? "このセルの生成画像はまだありません。"
                    : "生成候補 " + Candidates.Count + "件（新しい順）";
                if (warnings.Length > 0) Message += " 候補データの読込失敗 " + warnings.Length + "件。";
                if (imageErrors > 0) Message += " 画像の読込失敗 " + imageErrors + "件。";
                RefreshAdoption();
            }
            catch (Exception ex) when (IsImageError(ex))
            {
                Message = "生成画像一覧を読み込めません：" + ex.Message;
            }
        }

        private static BitmapImage LoadImage(string path, int decodeWidth)
        {
            // OnLoad releases the file after decoding so refresh and later writes remain possible.
            using var stream = File.OpenRead(path);
            var image = new BitmapImage();
            image.BeginInit();
            image.CacheOption = BitmapCacheOption.OnLoad;
            if (decodeWidth > 0) image.DecodePixelWidth = decodeWidth;
            image.StreamSource = stream;
            image.EndInit();
            image.Freeze();
            return image;
        }

        private static bool IsImageError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException
            || ex is InvalidDataException || ex is System.Text.Json.JsonException || ex is NotSupportedException
            || ex is ArgumentException || ex is InvalidOperationException || ex is FormatException;
    }
}
