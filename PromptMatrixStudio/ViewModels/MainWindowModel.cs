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
        public InteractionTextModel InteractionText { get; }
        public IReadOnlyList<KeyValuePair<string, string>> CharacterTypes { get; } =
            new[]
            {
                new KeyValuePair<string, string>(Character.EmployeeType, "従業員"),
                new KeyValuePair<string, string>(Character.CustomerOrPlayerType, "客、またはプレイヤー")
            };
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
            set { selectedCharacter = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSelection)); }
        }
        public bool HasSelection => SelectedCharacter != null;
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public ICommand AddCharacter { get; }
        public ICommand SaveCharacters { get; }

        public MainWindowModel() : this(Path.Combine(StudioStorage.DataDirectory, "characters.json")) { }

        public MainWindowModel(string path)
        {
            storagePath = StudioStorage.ResolveDataFile(path);
            FeatureList = new FeatureListModel(Path.Combine(Path.GetDirectoryName(storagePath), "features.json"));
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
            try
            {
                if (File.Exists(storagePath))
                {
                    var loaded = JsonSerializer.Deserialize<List<Character>>(File.ReadAllText(storagePath))
                        ?? throw new InvalidDataException("キャラクターデータが空です。");
                    if (loaded.Any(c => c == null || string.IsNullOrWhiteSpace(c.Id) || string.IsNullOrWhiteSpace(c.Name) || !Character.IsValidType(c.CharacterType))
                        || loaded.Select(c => c.Id).Distinct().Count() != loaded.Count)
                        throw new InvalidDataException("キャラクターのID、名前、または種類が不正です。");
                    foreach (var character in loaded) Characters.Add(character);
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
            var invalidType = Characters.FirstOrDefault(c => !Character.IsValidType(c.CharacterType));
            if (invalidType != null)
            {
                SelectedCharacter = invalidType;
                Message = "キャラクターの種類を選択してください。";
                return false;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(storagePath)));
                string temporaryPath = storagePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(Characters, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporaryPath, storagePath, true);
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
