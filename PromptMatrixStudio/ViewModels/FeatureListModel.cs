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
    public class FeatureListModel : ObservableObject
    {
        private readonly string storagePath;
        private bool loadFailed;
        private Feature selectedFeature;
        private string message;

        public ObservableCollection<Feature> Features { get; } = new ObservableCollection<Feature>();
        public Feature SelectedFeature
        {
            get => selectedFeature;
            set
            {
                selectedFeature = value;
                OnPropertyChanged();
                OnPropertyChanged(nameof(HasSelection));
            }
        }
        public bool HasSelection => SelectedFeature != null && !loadFailed;
        public string Message
        {
            get => message;
            private set { message = value; OnPropertyChanged(); }
        }
        public ICommand AddFeature { get; }
        public ICommand SaveFeatures { get; }

        public FeatureListModel(string path)
        {
            storagePath = StudioStorage.ResolveDataFile(path);
            AddFeature = new RelayCommand(Add, () => !loadFailed);
            SaveFeatures = new RelayCommand(() => TrySave(), () => !loadFailed && Features.Count > 0);
            try
            {
                if (File.Exists(storagePath))
                {
                    var loaded = JsonSerializer.Deserialize<List<Feature>>(File.ReadAllText(storagePath))
                        ?? throw new InvalidDataException("特徴データが空です。");
                    if (loaded.Any(f => f == null || string.IsNullOrWhiteSpace(f.Id) || string.IsNullOrWhiteSpace(f.Name))
                        || loaded.Select(f => f.Id).Distinct().Count() != loaded.Count)
                        throw new InvalidDataException("特徴名と一意の特徴IDが必要です。");
                    foreach (var feature in loaded) Features.Add(feature);
                }
                SelectedFeature = Features.FirstOrDefault();
                Message = Features.Count == 0
                    ? "「追加」から特徴を登録してください。"
                    : "特徴一覧を読み込みました。";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                || ex is JsonException || ex is InvalidDataException)
            {
                loadFailed = true;
                Message = "読み込みに失敗しました。保存データを確認して再起動してください：" + ex.Message;
            }
        }

        private void Add()
        {
            var feature = new Feature();
            Features.Add(feature);
            SelectedFeature = feature;
            Message = "特徴を追加しました。編集後に「保存」を押してください。";
        }

        public bool TrySave()
        {
            if (loadFailed) return false;
            var invalid = Features.FirstOrDefault(f => f == null || string.IsNullOrWhiteSpace(f.Name)
                || string.IsNullOrWhiteSpace(f.Id));
            if (invalid != null || Features.Any(f => f == null))
            {
                SelectedFeature = invalid;
                Message = "特徴名と特徴IDが必要です。";
                return false;
            }
            if (Features.Select(f => f.Id).Distinct().Count() != Features.Count)
            {
                Message = "特徴IDが重複しています。";
                return false;
            }
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(storagePath));
                var temporaryPath = storagePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(Features,
                    new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporaryPath, storagePath, true);
                Message = "特徴一覧を保存しました。";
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
