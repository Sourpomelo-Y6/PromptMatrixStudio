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
    public class InteractionListModel : ObservableObject
    {
        private readonly string storagePath;
        private bool loadFailed;
        private InteractionType selectedInteraction;
        private string message;
        public ObservableCollection<InteractionType> Interactions { get; } = new ObservableCollection<InteractionType>();
        public InteractionType SelectedInteraction
        {
            get => selectedInteraction;
            set { selectedInteraction = value; OnPropertyChanged(); OnPropertyChanged(nameof(HasSelection)); }
        }
        public bool HasSelection => SelectedInteraction != null;
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public ICommand AddInteraction { get; }
        public ICommand SaveInteractions { get; }

        public InteractionListModel(string path)
        {
            storagePath = StudioStorage.ResolveDataFile(path);
            AddInteraction = new RelayCommand(() =>
            {
                var interaction = new InteractionType();
                Interactions.Add(interaction);
                SelectedInteraction = interaction;
                Message = "交流を追加しました。編集後に「保存」を押してください。";
            }, () => !loadFailed);
            SaveInteractions = new RelayCommand(() => TrySave(), () => !loadFailed && Interactions.Count > 0);
            try
            {
                if (File.Exists(storagePath))
                {
                    var loaded = JsonSerializer.Deserialize<List<InteractionType>>(File.ReadAllText(storagePath))
                        ?? throw new InvalidDataException("交流データが空です。");
                    if (loaded.Any(t => t == null || string.IsNullOrWhiteSpace(t.Id) || string.IsNullOrWhiteSpace(t.Name)
                        || !ValidActions(t) || !ValidReactions(t)) || loaded.Select(t => t.Id).Distinct().Count() != loaded.Count)
                        throw new InvalidDataException("交流のID、名前、または行動の設定が不正です。");
                    foreach (var interaction in loaded) Interactions.Add(interaction);
                }
                SelectedInteraction = Interactions.FirstOrDefault();
                Message = Interactions.Count == 0 ? "「追加」から交流を登録してください。" : "交流一覧を読み込みました。";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException || ex is JsonException || ex is InvalidDataException)
            {
                loadFailed = true;
                Message = "読み込みに失敗しました。保存データを確認してから再起動してください：" + ex.Message;
            }
        }

        private static bool ValidActions(InteractionType interaction) => interaction.Actions != null
            && interaction.Actions.Count == InteractionAction.Ids.Length
            && interaction.Actions.All(a => a != null && InteractionAction.Ids.Contains(a.Id))
            && interaction.Actions.Select(a => a.Id).Distinct().Count() == InteractionAction.Ids.Length
            && interaction.Actions.Any(a => a.Enabled);

        private static bool ValidReactions(InteractionType interaction) => interaction.Reactions != null
            && interaction.Reactions.Count == InteractionReaction.Ids.Length
            && interaction.Reactions.All(r => r != null && InteractionReaction.Ids.Contains(r.Id))
            && interaction.Reactions.Select(r => r.Id).Distinct().Count() == InteractionReaction.Ids.Length;

        public bool TrySave()
        {
            if (loadFailed) return false;
            foreach (var interaction in Interactions)
            {
                string error = string.IsNullOrWhiteSpace(interaction.Name) ? "交流名を入力してください。"
                    : !ValidActions(interaction) ? "使用する行動を1つ以上選んでください。"
                    : Interactions.Any(other => other != interaction && other.Name.Trim() == interaction.Name.Trim()) ? "同名の交流があります。別の名前を入力してください。" : null;
                if (error != null) { SelectedInteraction = interaction; Message = error; return false; }
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(Path.GetFullPath(storagePath)));
                var temporaryPath = storagePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(Interactions, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporaryPath, storagePath, true);
                Message = "交流一覧を保存しました。";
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
