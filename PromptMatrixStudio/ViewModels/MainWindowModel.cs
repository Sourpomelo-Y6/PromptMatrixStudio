using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public class MainWindowModel : ObservableObject
    {
        public PartnerDialogueModel PartnerDialogue { get; }
        public DemoPlayModel DemoPlay { get; } = new DemoPlayModel();
        public PackagePreviewModel PackagePreview { get; } = new PackagePreviewModel();
        public DataExportModel DataExport { get; }
        public ImageGalleryModel ImageGallery { get; }
        public ImageGenerationModel ImageGeneration { get; }
        public ThemeSettingsModel Settings { get; }
        public ResponseHistoryModel ResponseHistory { get; }
        public TextEditorModel BeforeEditor { get; private set; }
        public TextEditorModel AfterEditor { get; private set; }
        public TextEditorModel PartnerEditor { get; private set; }
        public TextEditorModel EmployeeEditor { get; private set; }
        public InteractionTextModel InteractionText { get; }
        public IReadOnlyList<KeyValuePair<string, string>> CharacterTypes { get; } =
            new[]
            {
                new KeyValuePair<string, string>(Character.EmployeeType, "従業員"),
                new KeyValuePair<string, string>(Character.CustomerRole, "お客"),
                new KeyValuePair<string, string>(Character.PlayerRole, "プレイヤー"),
                new KeyValuePair<string, string>(Character.CustomerOrPlayerType, "役割未設定（旧データ）")
            };
        public ObservableCollection<CharacterFeatureChoice> FeatureChoices { get; } =
            new ObservableCollection<CharacterFeatureChoice>();
        public FeatureListModel FeatureList { get; }
        public MatrixModel Matrix { get; }
        public InteractionListModel InteractionList { get; }
        private readonly string storagePath;
        private bool loadFailed;
        private Character selectedCharacter;
        private string message;
        public ObservableCollection<Character> Characters { get; } = new ObservableCollection<Character>();
        public Character SelectedCharacter
        {
            get => selectedCharacter;
            set
            {
                selectedCharacter = value;
                RefreshFeatureChoices();
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSelection));
            }
        }
        public bool HasSelection => SelectedCharacter != null;
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public ICommand AddCharacter { get; }
        public ICommand SaveCharacters { get; }

        public MainWindowModel() : this(Path.Combine(StudioStorage.DataDirectory, "characters.json")) { }

        public MainWindowModel(string path)
        {
            storagePath = StudioStorage.ResolveDataFile(path);
            ResponseHistory = new ResponseHistoryModel(this, Path.Combine(Path.GetDirectoryName(storagePath), "llm-responses.jsonl"));
            Settings = new ThemeSettingsModel(Path.Combine(Path.GetDirectoryName(storagePath), "settings.json"));
            FeatureList = new FeatureListModel(Path.Combine(Path.GetDirectoryName(storagePath), "features.json"));
            FeatureList.Features.CollectionChanged += (sender, args) => RefreshFeatureChoices();
            InteractionList = new InteractionListModel(Path.Combine(Path.GetDirectoryName(storagePath), "interaction-types.json"));
            AddCharacter = new RelayCommand(() =>
            {
                var character = new Character();
                Characters.Add(character);
                SelectedCharacter = character;
                Message = "キャラクターを追加しました。編集後に「保存」を押してください。";
            }, () => !loadFailed);
            SaveCharacters = new RelayCommand(() => TrySave(), () => !loadFailed && Characters.Count > 0);
            Matrix = new MatrixModel(this);
            InteractionText = new InteractionTextModel(this, Path.Combine(Path.GetDirectoryName(storagePath), "cell-texts.json"));
            Matrix.BindTextModel(InteractionText);
            ImageGeneration = new ImageGenerationModel(Matrix, Path.Combine(Path.GetDirectoryName(storagePath), "generation-settings.json"), InteractionText.TrySave);
            ImageGallery = new ImageGalleryModel(this, Path.Combine(Path.GetDirectoryName(storagePath), "generated"));
            InteractionText.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName == nameof(InteractionTextModel.NarrationEditors))
                {
                    var editors = InteractionText.NarrationEditors;
                    TextEditorModel Create(NarrationEditor source) =>
                        new TextEditorModel(this, source, regenerate: source.RegenerateCell);
                    BeforeEditor = editors.Length == 0 ? null : Create(editors[0]);
                    AfterEditor = editors.Length == 0 ? null : Create(editors[1]);
                    OnPropertyChanged(nameof(BeforeEditor));
                    OnPropertyChanged(nameof(AfterEditor));
                    return;
                }
                if (e.PropertyName != nameof(InteractionTextModel.EmployeeCell)) return;
                EmployeeEditor = InteractionText.EmployeeCell == null ? null :
                    new TextEditorModel(this, InteractionText, ImageGallery.AdoptPatterns, InteractionText.RegenerateCell);
                OnPropertyChanged(nameof(EmployeeEditor));
            };
            PartnerDialogue = new PartnerDialogueModel(this, Path.Combine(Path.GetDirectoryName(storagePath), "partner-dialogues.json"));
            PartnerDialogue.PropertyChanged += (_, e) =>
            {
                if (e.PropertyName != nameof(PartnerDialogueModel.Current)) return;
                if (PartnerEditor?.PartnerCell == PartnerDialogue.Current) return;
                PartnerEditor = PartnerDialogue.Current == null ? null :
                    new TextEditorModel(this, PartnerDialogue, regenerate: PartnerDialogue.RegenerateCell);
                OnPropertyChanged(nameof(PartnerEditor));
            };
            DataExport = new DataExportModel(this, Path.Combine(Path.GetDirectoryName(storagePath), "generated"));
            try
            {
                if (File.Exists(storagePath))
                {
                    var loaded = JsonSerializer.Deserialize<List<Character>>(File.ReadAllText(storagePath))
                        ?? throw new InvalidDataException("キャラクターデータが空です。");
                    if (loaded.Any(c => c == null || string.IsNullOrWhiteSpace(c.Id) || string.IsNullOrWhiteSpace(c.Name) || !c.HasValidRole() || !HasValidFeatures(c))
                        || loaded.Select(c => c.Id).Distinct().Count() != loaded.Count)
                        throw new InvalidDataException("キャラクターのID、名前、種類、または特徴の参照が不正です。");
                    foreach (var character in loaded) { character.AcceptPersonality(); Characters.Add(character); }
                }
                SelectedCharacter = Characters.FirstOrDefault();
                Message = Characters.Count == 0 ? "「追加」からキャラクターを登録してください。" : "キャラクターを読み込みました。";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is InvalidDataException)
            {
                loadFailed = true;
                Message = "読み込みに失敗しました。保存データを確認してから再起動してください：" + ex.Message;
            }
        }

        private void RefreshFeatureChoices()
        {
            FeatureChoices.Clear();
            if (SelectedCharacter == null) return;
            foreach (var feature in FeatureList.Features)
                FeatureChoices.Add(new CharacterFeatureChoice(SelectedCharacter, feature));
        }

        private bool HasValidFeatures(Character character)
        {
            return character.FeatureIds != null
                && character.FeatureIds.Distinct().Count() == character.FeatureIds.Count
                && character.FeatureIds.All(id => FeatureList.Features.Any(feature => feature.Id == id))
                && character.PreferredFeatureIds != null
                && character.PreferredFeatureIds.Distinct().Count() == character.PreferredFeatureIds.Count
                && character.PreferredFeatureIds.All(id => FeatureList.Features.Any(feature => feature.Id == id));
        }

        public bool TrySave()
        {
            if (loadFailed) return false;
            var invalid = Characters.FirstOrDefault(c => string.IsNullOrWhiteSpace(c.Name));
            if (invalid != null)
            {
                SelectedCharacter = invalid;
                Message = "キャラクター名を入力してください。";
                return false;
            }
            var invalidType = Characters.FirstOrDefault(c => !c.HasValidRole());
            if (invalidType != null)
            {
                SelectedCharacter = invalidType;
                Message = "キャラクターの種類を選択してください。";
                return false;
            }
            var invalidPersonality = Characters.FirstOrDefault(c => c.PersonalityError != null);
            if (invalidPersonality != null)
            {
                SelectedCharacter = invalidPersonality;
                Message = invalidPersonality.Id + " " + invalidPersonality.PersonalityError;
                return false;
            }
            var invalidFeatures = Characters.FirstOrDefault(c => !HasValidFeatures(c));
            if (invalidFeatures != null)
            {
                SelectedCharacter = invalidFeatures;
                Message = "特徴または好みの特徴に、未登録または重複したIDが設定されています。";
                return false;
            }
            if (!FeatureList.TrySave())
            {
                Message = FeatureList.Message;
                return false;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(storagePath)));
                string temporaryPath = storagePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(Characters, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporaryPath, storagePath, true);
                foreach (var character in Characters) character.AcceptPersonality();
                Message = "キャラクター一覧を保存しました。";
                return true;
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Message = "保存に失敗しました：" + ex.Message;
                return false;
            }
        }
    }
}
