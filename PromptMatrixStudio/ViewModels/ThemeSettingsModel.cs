using PromptMatrixStudio.Common;
using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using System.Windows;

namespace PromptMatrixStudio.ViewModels
{
    public class ThemeSettingsModel : ObservableObject
    {
        private readonly string storagePath;
        private bool loadFailed;
        private string selectedTheme = "Light";
        private string message;
        private static ResourceDictionary activePalette;

        public IReadOnlyList<KeyValuePair<string, string>> Themes { get; } = new[]
        {
            new KeyValuePair<string, string>("Light", "ライト"),
            new KeyValuePair<string, string>("Dark", "ダーク")
        };

        public string SelectedTheme
        {
            get => selectedTheme;
            set
            {
                if (value != "Light" && value != "Dark") return;
                if (selectedTheme == value) return;
                selectedTheme = value;
                OnPropertyChanged();
                ApplyTheme();
                Save();
            }
        }

        public string Message
        {
            get => message;
            private set { message = value; OnPropertyChanged(); }
        }

        public ThemeSettingsModel(string path)
        {
            storagePath = StudioStorage.ResolveDataFile(path);
            try
            {
                if (File.Exists(storagePath))
                {
                    var settings = JsonSerializer.Deserialize<ThemeData>(File.ReadAllText(storagePath));
                    if (settings == null || (settings.Theme != "Light" && settings.Theme != "Dark"))
                        throw new InvalidDataException("テーマの設定値が不正です。");
                    selectedTheme = settings.Theme;
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                || ex is JsonException || ex is InvalidDataException)
            {
                loadFailed = true;
                Message = "設定の読み込みに失敗しました。保存データを確認して再起動してください：" + ex.Message;
            }
            ApplyTheme();
        }

        private void ApplyTheme()
        {
            if (Application.Current == null) return;
            var resources = Application.Current.Resources.MergedDictionaries;
            var palette = new ResourceDictionary
            {
                Source = new Uri("/PromptMatrixStudio;component/Themes/" + selectedTheme + ".xaml", UriKind.Relative)
            };
            if (activePalette != null) resources.Remove(activePalette);
            resources.Add(palette);
            activePalette = palette;
        }

        private void Save()
        {
            if (loadFailed) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(storagePath));
                var temporaryPath = storagePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(new ThemeData { Theme = selectedTheme }));
                File.Move(temporaryPath, storagePath, true);
                Message = "テーマ設定を保存しました。";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Message = "テーマ設定の保存に失敗しました：" + ex.Message;
            }
        }

        public class ThemeData
        {
            public string Theme { get; set; } = "Light";
        }
    }
}
