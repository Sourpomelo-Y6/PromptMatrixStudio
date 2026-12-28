using Microsoft.Win32;
using PromptMatrixGame.Rules;
using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using PromptMatrixStudio.Services;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Windows.Input;
using System.Windows.Media.Imaging;

namespace PromptMatrixStudio.ViewModels
{
    public partial class DataExportModel
    {
        private bool includePersonality, omitPersonality;
        public bool IncludePersonality
        {
            get => includePersonality;
            set
            {
                includePersonality = value && UseRuleVersion3;
                if (includePersonality) omitPersonality = false;
                RefreshPersonalityOptions();
            }
        }
        public bool OmitPersonality
        {
            get => omitPersonality;
            set
            {
                omitPersonality = value;
                if (value) includePersonality = false;
                RefreshPersonalityOptions();
            }
        }
        private void RefreshPersonalityOptions()
        {
            OnPropertyChanged(nameof(IncludePersonality));
            OnPropertyChanged(nameof(OmitPersonality));
            InteractionInspection = InspectInteractionPrompt;
            SetCompleteInspection(true, "個性の出力設定を変更しました。再検査してください。", Array.Empty<ExportCellIssue>());
        }
        private bool useRuleVersion3;
        public bool UseRuleVersion3
        {
            get => useRuleVersion3;
            set
            {
                var enabled = UseIndependentText && value;
                if (enabled == useRuleVersion3) return;
                useRuleVersion3 = enabled;
                if (!enabled) IncludePersonality = false;
                if (enabled) UseRuleVersion2 = false;
                OnPropertyChanged();
                InteractionInspection = InspectInteractionPrompt;
                SetCompleteInspection(true, "ルール版を変更しました。再検査してください。", Array.Empty<ExportCellIssue>());
            }
        }

        // Keep the adopted pixels with the text. An edit never changes the original image.
        private sealed class SavedExit
        {
            public SavedExit() { }
            public string Employee { get; set; }
            public string Interaction { get; set; }
            public byte[] Png { get; set; }
            public string Text { get; set; }
        }

        private string switchRoot;
        private bool removeRequested;
        private Character switchEmployee;
        private InteractionType switchFrom, switchTo;
        public Character SwitchEmployee { get => switchEmployee; set { switchEmployee = value; OnPropertyChanged(); LoadExit(); } }
        public InteractionType SwitchFrom { get => switchFrom; set { switchFrom = value; OnPropertyChanged(); LoadExit(); } }
        public InteractionType SwitchTo { get => switchTo; set { switchTo = value; OnPropertyChanged(); RefreshStart(); } }
        public BitmapImage ExitImage { get; private set; }
        public BitmapImage StartImage { get; private set; }
        public string ExitText { get; set; }
        public string StartText { get; private set; }
        public string SwitchMessage { get; private set; }
        public string PreviewText { get; private set; }
        public BitmapImage PreviewFrame { get; private set; }
        public ICommand PickExit { get; private set; }
        public ICommand RemoveExit { get; private set; }
        public ICommand SaveExit { get; private set; }
        public ICommand PreviewSwitch { get; private set; }
        public ICommand RefreshStartImage { get; private set; }

        private bool HasSource => SwitchEmployee?.CharacterType == Character.EmployeeType &&
            owner.Characters.Contains(SwitchEmployee) && owner.InteractionList.Interactions.Contains(SwitchFrom);

        private void InitializeSwitchEditor(string directory)
        {
            switchRoot = StudioStorage.ResolveDataFile(Path.Combine(directory, "switch-outs"));
            PickExit = new RelayCommand(() =>
            {
                var picker = new OpenFileDialog { Filter = "画像|*.png;*.jpg;*.jpeg;*.bmp", CheckFileExists = true };
                if (picker.ShowDialog() == true) TryPickExit(picker.FileName);
            }, () => HasSource);
            RemoveExit = new RelayCommand(() =>
            {
                removeRequested = true;
                ExitImage = null;
                ExitText = "";
                ShowExit("保存すると登録を解除します。元画像は残ります。");
            }, () => HasSource);
            SaveExit = new RelayCommand(() => TrySaveExit(), () => HasSource);
            RefreshStartImage = new RelayCommand(RefreshStart);
            PreviewSwitch = new RelayCommand(PreviewNext, () => HasSource && SwitchTo != null && SwitchTo != SwitchFrom);
        }

        private string ExitPath(string employee, string interaction)
        {
            var key = JsonSerializer.SerializeToUtf8Bytes(new[] { employee, interaction });
            var name = Convert.ToHexString(System.Security.Cryptography.SHA256.HashData(key));
            return StudioStorage.ResolveDataFile(Path.Combine(switchRoot, name + ".json"));
        }

        private SavedExit ReadExit(string employee, string interaction)
        {
            var path = ExitPath(employee, interaction);
            string json;
            try { json = File.ReadAllText(path); }
            catch (FileNotFoundException) { return null; }
            catch (DirectoryNotFoundException) { return null; }
            var row = JsonSerializer.Deserialize<SavedExit>(json);
            if (row?.Employee != employee || row.Interaction != interaction || row.Png == null)
                throw new InvalidDataException("区切り素材の登録内容が不正です。");
            return row;
        }

        private void LoadExit()
        {
            ExitImage = null;
            ExitText = "";
            removeRequested = false;
            RefreshStart();
            if (!HasSource) { ShowExit("担当の従業員と切り替え元を選択してください。"); return; }
            try
            {
                var row = ReadExit(SwitchEmployee.Id, SwitchFrom.Id);
                if (row != null)
                {
                    using var input = new MemoryStream(row.Png);
                    ExitImage = GamePackageStorage.DecodeImage(input);
                    ExitText = row.Text;
                }
                ShowExit(row == null ? "区切り絵は未登録です。" : "登録済みの区切り素材です。");
            }
            catch (Exception ex) when (IsDataError(ex)) { ShowExit("読込失敗：" + ex.Message); }
        }

        private void ShowExit(string text)
        {
            CommandManager.InvalidateRequerySuggested();
            ResetPreview();
            SwitchMessage = text;
            OnPropertyChanged(nameof(SwitchMessage));
            OnPropertyChanged(nameof(ExitImage));
            OnPropertyChanged(nameof(ExitText));
        }

        public bool TryPickExit(string path)
        {
            if (!HasSource) return false;
            try
            {
                ExitImage = GamePackageStorage.ReadImage(path);
                removeRequested = false;
                ShowExit("未保存です。担当・切り替え元を変更する前に保存してください。");
                return true;
            }
            catch (Exception ex) when (IsDataError(ex)) { ShowExit(ex.Message); return false; }
        }

        public bool TrySaveExit()
        {
            if (!HasSource) return false;
            try
            {
                var path = ExitPath(SwitchEmployee.Id, SwitchFrom.Id);
                if (ExitImage == null)
                {
                    if (!string.IsNullOrWhiteSpace(ExitText)) throw new InvalidDataException("描写には区切り画像が必要です。");
                    if (!removeRequested) throw new InvalidDataException("画像を選択してください。解除には「登録解除」を使用してください。");
                    if (Directory.Exists(switchRoot)) File.Delete(path);
                }
                else
                {
                    var row = new SavedExit { Employee = SwitchEmployee.Id, Interaction = SwitchFrom.Id,
                        Png = EncodePng(ExitImage), Text = ExitText?.Trim() };
                    Directory.CreateDirectory(switchRoot);
                    var temp = StudioStorage.ResolveDataFile(path + "." + Guid.NewGuid().ToString("N") + ".tmp");
                    try
                    {
                        File.WriteAllBytes(temp, JsonSerializer.SerializeToUtf8Bytes(row));
                        File.Move(temp, path, true);
                    }
                    finally { if (File.Exists(temp)) File.Delete(temp); }
                }
                removeRequested = false;
                ShowExit(ExitImage == null ? "登録を解除しました。" : "区切り素材を保存しました。");
                InteractionInspection = InspectInteractionPrompt;
                SetCompleteInspection(true, "区切り素材を変更しました。再検査してください。", Array.Empty<ExportCellIssue>());
                return true;
            }
            catch (Exception ex) when (IsDataError(ex)) { ShowExit(ex.Message); return false; }
        }

        private void RefreshStart()
        {
            CommandManager.InvalidateRequerySuggested();
            ResetPreview();
            StartImage = null;
            StartText = "切り替え先を選んでください。";
            if (HasSource && SwitchTo != null && SwitchFrom != SwitchTo)
            {
                var key = new PackageCell { CharacterId = SwitchEmployee.Id, InteractionId = SwitchTo.Id,
                    ActionId = "start", ReactionId = "normal" };
                try
                {
                    if (!SwitchTo.Actions.Any(a => a.Enabled && a.Id == "start")) StartText = "行動開始は無効です。";
                    else
                    {
                        var adoption = owner.InteractionText.FindAdoption(key);
                        RequirePair(adoption);
                        var image = ReadAdoptedImage(key, adoption, out var candidate);
                        StartText = BuildScene(key, adoption, candidate.Id, 4).Variants[0].Dialogue["ja"];
                        StartImage = image;
                    }
                }
                catch (Exception ex) when (IsDataError(ex)) { StartText = ex.Message; }
            }
            OnPropertyChanged(nameof(StartImage));
            OnPropertyChanged(nameof(StartText));
        }

        private void ResetPreview()
        {
            PreviewFrame = null;
            PreviewText = "";
            OnPropertyChanged(nameof(PreviewFrame));
            OnPropertyChanged(nameof(PreviewText));
        }

        private void PreviewNext()
        {
            if (StartImage == null && SwitchTo.Actions.Any(a => a.Enabled && a.Id == "start"))
            {
                RefreshStart();
                if (StartImage == null)
                {
                    PreviewText = "開始素材を確認してください。" + StartText;
                    OnPropertyChanged(nameof(PreviewText));
                    return;
                }
            }
            var pages = NormalPlayContract.SwitchFrames(SwitchFrom.Name, SwitchTo.Name,
                ExitImage, ExitText, StartImage, StartText);
            var index = pages.Length == 2 && PreviewFrame == ExitImage ? 1 : 0;
            PreviewFrame = pages[index].Image;
            PreviewText = (pages.Length == 1 ? "" : $"{index + 1}/2　") + pages[index].Text;
            OnPropertyChanged(nameof(PreviewFrame));
            OnPropertyChanged(nameof(PreviewText));
        }

        private string AddSwitchOuts(GamePackage package)
        {
            var items = new List<PackageSwitchOut>();
            foreach (var key in package.Scenes.Select(s => (s.CharacterId, s.InteractionId)).Distinct()
                .OrderBy(k => k.CharacterId, StringComparer.Ordinal).ThenBy(k => k.InteractionId, StringComparer.Ordinal))
            {
                var row = ReadExit(key.CharacterId, key.InteractionId);
                if (row == null) continue;
                using var input = new MemoryStream(row.Png);
                GamePackageStorage.DecodeImage(input);
                items.Add(new PackageSwitchOut { CharacterId = key.CharacterId, InteractionId = key.InteractionId,
                    Image = $"images/switch-out-{items.Count + 1:D3}.png", Png = row.Png,
                    Narration = string.IsNullOrWhiteSpace(row.Text) ? null : new Dictionary<string,string> { ["ja"] = row.Text } });
            }
            package.SwitchOuts = items;
            return $"区切り画像 {items.Count} 枚（任意）";
        }
    }
}
