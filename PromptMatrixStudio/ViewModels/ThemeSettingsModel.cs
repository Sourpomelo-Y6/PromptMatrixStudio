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

        public int TimeoutSeconds { get; private set; } = 120;
        public string TimeoutInput { get; set; }
        public RelayCommand SaveTimeout { get; }

        private void ApplyTimeout()
        {
            if (loadFailed) return;
            if (!int.TryParse(TimeoutInput, out var seconds) || seconds is < 1 or > 86400)
            {
                Message = $"1～86400の整数を入力してください。現在の設定は{TimeoutSeconds}秒です。";
                return;
            }
            Save(seconds);
        }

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
                Save(TimeoutSeconds);
            }
        }

        public string Message
        {
            get => message;
            private set { message = value; OnPropertyChanged(); }
        }

        public ThemeSettingsModel(string path)
        {
            SaveTimeout = new RelayCommand(ApplyTimeout);
            storagePath = StudioStorage.ResolveDataFile(path);
            try
            {
                if (File.Exists(storagePath))
                {
                    var settings = JsonSerializer.Deserialize<ThemeData>(File.ReadAllText(storagePath));
                    if (settings == null || (settings.Theme != "Light" && settings.Theme != "Dark"))
                        throw new InvalidDataException("テーマの設定値が不正です。");
                    selectedTheme = settings.Theme;
                    if (settings.TimeoutSeconds is >= 1 and <= 86400)
                        TimeoutSeconds = settings.TimeoutSeconds;
                    else
                        Message = "タイムアウト設定が範囲外のため120秒を使用します。";
                }
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException
                || ex is JsonException || ex is InvalidDataException)
            {
                loadFailed = true;
                Message = "設定の読み込みに失敗しました。保存データを確認して再起動してください：" + ex.Message;
            }
            TimeoutInput = TimeoutSeconds.ToString();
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

        private void Save(int seconds)
        {
            if (loadFailed) return;
            try
            {
                Directory.CreateDirectory(Path.GetDirectoryName(storagePath));
                var temporaryPath = storagePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(new ThemeData { Theme = selectedTheme, TimeoutSeconds = seconds }));
                File.Move(temporaryPath, storagePath, true);
                TimeoutSeconds = seconds;
                Message = $"設定を保存しました。文章生成のタイムアウトは{seconds}秒です。";
            }
            catch (Exception ex) when (ex is IOException || ex is UnauthorizedAccessException)
            {
                Message = "設定の保存に失敗しました：" + ex.Message;
            }
        }

        public class ThemeData
        {
            public int TimeoutSeconds { get; set; } = 120;
            public string Theme { get; set; } = "Light";
        }
    }
}
