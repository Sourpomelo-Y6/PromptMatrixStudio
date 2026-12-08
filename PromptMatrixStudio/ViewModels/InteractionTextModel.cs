using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public class InteractionTextModel : ObservableObject
    {
        private readonly MainWindowModel owner;
        private readonly string storagePath;
        private readonly Dictionary<string, CellText> entries = new Dictionary<string, CellText>();
        private bool loadFailed;
        private CellText current;
        private string message;
        public CellText Current { get => current; private set { current = value; OnPropertyChanged(); OnPropertyChanged(nameof(CanEdit)); CommandManager.InvalidateRequerySuggested(); } }
        public bool CanEdit => Current != null && !loadFailed;
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public ICommand SaveTexts { get; }

        public InteractionTextModel(MainWindowModel owner, string path)
        {
            this.owner = owner;
            storagePath = StudioStorage.ResolveDataFile(path);
            SaveTexts = new RelayCommand(Save, () => CanEdit);
            try
            {
                if (File.Exists(storagePath))
                {
                    var loaded = JsonSerializer.Deserialize<List<CellText>>(File.ReadAllText(storagePath))
                        ?? throw new InvalidDataException("文章データが空です。");
                    foreach (var entry in loaded)
                    {
                        if (entry == null || string.IsNullOrWhiteSpace(entry.CharacterId) || string.IsNullOrWhiteSpace(entry.InteractionId)
                            || !InteractionAction.Ids.Contains(entry.ActionId) || !InteractionReaction.Ids.Contains(entry.ReactionId)
                            || !entries.TryAdd(Key(entry), entry))
                            throw new InvalidDataException("文章データのIDが不正、または重複しています。");
                    }
                }
                Message = "Matrixの選択セルに対応する文章です。セルを切り替えても編集中の文章は保持されます。";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is InvalidDataException)
            {
                loadFailed = true;
                Message = "文章の読み込みに失敗しました。保存データを確認して再起動してください：" + ex.Message;
            }
            owner.Matrix.PropertyChanged += SelectionChanged;
            SelectCell();
        }

        private static string Key(CellText entry) => JsonSerializer.Serialize(new[] { entry.CharacterId, entry.InteractionId, entry.ActionId, entry.ReactionId });
        private void SelectionChanged(object sender, PropertyChangedEventArgs e)
        {
            if (e.PropertyName == nameof(MatrixModel.SelectedCell)) SelectCell();
        }
        private void SelectCell()
        {
            if (loadFailed || !owner.Matrix.HasCell) { Current = null; return; }
            var cell = owner.Matrix.SelectedCell;
            var entry = new CellText { CharacterId = owner.SelectedCharacter.Id,
                InteractionId = owner.InteractionList.SelectedInteraction.Id,
                ActionId = cell.Action.Id, ReactionId = cell.Reaction.Id };
            var key = Key(entry);
            if (!entries.TryGetValue(key, out var existing)) entries.Add(key, existing = entry);
            Current = existing;
        }
        private void Save()
        {
            try
            {
                // Newly added characters and interactions need their IDs saved as well.
                if (!owner.TrySave()) { Message = owner.Message; return; }
                if (!owner.InteractionList.TrySave()) { Message = owner.InteractionList.Message; return; }
                Directory.CreateDirectory(Path.GetDirectoryName(storagePath));
                var temporaryPath = storagePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(entries.Values.ToList(), new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporaryPath, storagePath, true);
                Message = "すべての編集中セルの文章と、キャラクター・交流の設定を保存しました。";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Message = "文章の保存に失敗しました：" + ex.Message;
            }
        }
    }
}
