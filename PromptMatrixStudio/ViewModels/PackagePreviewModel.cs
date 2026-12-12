using Microsoft.Win32;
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
    public sealed record PackagePreviewLine(string Speaker, string Text);

    public class PackagePreviewModel : ObservableObject
    {
        private static readonly string[] SingleVariantName = { "1案目" };
        private static readonly string[] ThreeVariantNames = { "1案目", "2案目", "3案目" };
        private Dictionary<string, PackageScene> scenes = new Dictionary<string, PackageScene>();
        private string directory;
        private string packageStatus;
        private string manifestPath = "";
        private string message = "版3パッケージのmanifest.jsonを開いてください。";
        private int selectedEmployeeIndex = -1;
        private int selectedInteractionIndex = -1;
        private int selectedActionIndex = -1;
        private int selectedReactionIndex = -1;
        private IReadOnlyList<PackageVariant> variants = Array.Empty<PackageVariant>();
        private int selectedVariantIndex = -1;
        private bool isPlayer;

        public string ManifestPath { get => manifestPath; set { manifestPath = value; OnPropertyChanged(); } }
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public bool HasPackage => directory != null;
        public BitmapImage Image { get; private set; }
        public IReadOnlyList<PackagePreviewLine> Lines { get; private set; } = Array.Empty<PackagePreviewLine>();
        public IReadOnlyList<PackageCharacter> Employees { get; private set; } = Array.Empty<PackageCharacter>();
        public IReadOnlyList<PackageInteraction> Interactions { get; private set; } = Array.Empty<PackageInteraction>();
        private PackageCharacter SelectedEmployee => Employees.ElementAtOrDefault(selectedEmployeeIndex);
        private PackageInteraction SelectedInteraction => Interactions.ElementAtOrDefault(selectedInteractionIndex);
        private PackageLabel SelectedAction => Actions.ElementAtOrDefault(selectedActionIndex);
        private PackageLabel SelectedReaction => Reactions.ElementAtOrDefault(selectedReactionIndex);
        public IReadOnlyList<PackageLabel> Actions => SelectedInteraction?.Actions ?? (IReadOnlyList<PackageLabel>)Array.Empty<PackageLabel>();
        public IReadOnlyList<PackageLabel> Reactions => SelectedInteraction?.Reactions ?? (IReadOnlyList<PackageLabel>)Array.Empty<PackageLabel>();
        public IReadOnlyList<string> VariantNames => variants.Count == 3 ? ThreeVariantNames
            : variants.Count == 1 ? SingleVariantName : Array.Empty<string>();
        public IReadOnlyList<KeyValuePair<bool, string>> Roles { get; } = new[]
        {
            new KeyValuePair<bool, string>(false, "客"),
            new KeyValuePair<bool, string>(true, "プレイヤー")
        };

        public int SelectedEmployeeIndex
        {
            get => selectedEmployeeIndex;
            set
            {
                if (value == selectedEmployeeIndex || value < 0 || value >= Employees.Count) return;
                selectedEmployeeIndex = value;
                OnPropertyChanged();
                SelectScene();
            }
        }

        public int SelectedInteractionIndex
        {
            get => selectedInteractionIndex;
            set
            {
                if (value == selectedInteractionIndex || value < 0 || value >= Interactions.Count) return;
                selectedInteractionIndex = value;
                SelectDefaultActionAndReaction();
                OnPropertyChanged();
                SelectScene();
            }
        }

        public int SelectedActionIndex
        {
            get => selectedActionIndex;
            set
            {
                if (value == selectedActionIndex || value < 0 || value >= Actions.Count) return;
                selectedActionIndex = value;
                OnPropertyChanged();
                SelectScene();
            }
        }

        public int SelectedReactionIndex
        {
            get => selectedReactionIndex;
            set
            {
                if (value == selectedReactionIndex || value < 0 || value >= Reactions.Count) return;
                selectedReactionIndex = value;
                OnPropertyChanged();
                SelectScene();
            }
        }

        public int SelectedVariantIndex
        {
            get => selectedVariantIndex;
            set
            {
                if (value == selectedVariantIndex || value < 0 || value >= variants.Count) return;
                selectedVariantIndex = value;
                OnPropertyChanged();
                UpdateLines();
            }
        }

        public bool IsPlayer
        {
            get => isPlayer;
            set
            {
                if (isPlayer == value) return;
                isPlayer = value;
                OnPropertyChanged();
                UpdateLines();
            }
        }

        public ICommand ChoosePackage { get; }
        public ICommand LoadPackage { get; }

        public PackagePreviewModel()
        {
            ChoosePackage = new RelayCommand(() =>
            {
                var dialog = new OpenFileDialog
                {
                    Title = "版3パッケージのmanifest.jsonを開く", Filter = "manifest.json|manifest.json", CheckFileExists = true
                };
                if (dialog.ShowDialog() == true) TryLoad(dialog.FileName);
            });
            LoadPackage = new RelayCommand(() => TryLoad(ManifestPath));
        }

        public bool TryLoad(string path)
        {
            ManifestPath = path ?? "";
            try
            {
                if (string.IsNullOrWhiteSpace(path)) throw new InvalidDataException("manifest.jsonを指定してください。");
                var fullPath = StudioStorage.ResolveDataFile(path);
                if (!string.Equals(Path.GetFileName(fullPath), "manifest.json", StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException("パッケージのmanifest.jsonを指定してください。");
                var root = Path.GetDirectoryName(fullPath);
                var package = GamePackageStorage.Load(root);
                if (package.SchemaVersion != GamePackageStorage.FullInteractionVersion)
                    throw new InvalidDataException("収録素材の確認には版3が必要です。版1・版2はデモプレイで開いてください。");
                SetPackage(package, root);
                return true;
            }
            catch (Exception ex) when (IsReadError(ex))
            {
                SetPackage(null, null);
                Message = "パッケージを読み込めません。" + ex.Message;
                return false;
            }
        }

        private void SetPackage(GamePackage package, string root)
        {
            selectedEmployeeIndex = selectedInteractionIndex = -1;
            OnPropertyChanged(nameof(SelectedEmployeeIndex));
            OnPropertyChanged(nameof(SelectedInteractionIndex));

            directory = root;
            var employeeIds = package?.Scenes.Select(scene => scene.CharacterId).ToHashSet();
            Employees = package?.Characters.Where(character => employeeIds.Contains(character.Id)).ToArray() ?? Array.Empty<PackageCharacter>();
            Interactions = package?.Interactions.ToArray() ?? Array.Empty<PackageInteraction>();
            scenes = package?.Scenes.ToDictionary(scene => scene.Key) ?? new Dictionary<string, PackageScene>();
            var scope = package?.Scope.Mode == GamePackageStorage.AllInteractionsScope ? "全件出力" : "交流全セル出力";
            packageStatus = $"{scope}（版3）／収録 {scenes.Count} セル";
            isPlayer = false;
            OnPropertyChanged(nameof(Employees));
            OnPropertyChanged(nameof(Interactions));
            selectedEmployeeIndex = Employees.Count == 0 ? -1 : 0;
            selectedInteractionIndex = Interactions.Count == 0 ? -1 : 0;
            OnPropertyChanged(nameof(SelectedEmployeeIndex));
            OnPropertyChanged(nameof(SelectedInteractionIndex));
            OnPropertyChanged(nameof(HasPackage));
            OnPropertyChanged(nameof(IsPlayer));
            SelectDefaultActionAndReaction();
            SelectScene();
        }

        private void SelectDefaultActionAndReaction()
        {
            // Clear the controls before swapping their item sources, even if the new index is also zero.
            selectedActionIndex = selectedReactionIndex = -1;
            OnPropertyChanged(nameof(SelectedActionIndex));
            OnPropertyChanged(nameof(SelectedReactionIndex));
            OnPropertyChanged(nameof(Actions));
            OnPropertyChanged(nameof(Reactions));
            selectedActionIndex = Actions.Count == 0 ? -1 : 0;
            selectedReactionIndex = Reactions.Count == 0 ? -1 : 0;
            OnPropertyChanged(nameof(SelectedActionIndex));
            OnPropertyChanged(nameof(SelectedReactionIndex));
        }

        private void SelectScene()
        {
            selectedVariantIndex = -1;
            OnPropertyChanged(nameof(SelectedVariantIndex));
            Image = null;
            var key = new PackageCell
            {
                CharacterId = SelectedEmployee?.Id, InteractionId = SelectedInteraction?.Id,
                ActionId = SelectedAction?.Id, ReactionId = SelectedReaction?.Id
            };
            if (scenes.TryGetValue(key.Key, out var scene))
            {
                variants = scene.Variants;
                var label = $"{SelectedEmployee.Name}／{SelectedInteraction.Name}／{SelectedAction.Name} × {SelectedReaction.Name}";
                try
                {
                    Image = GamePackageStorage.ReadImage(GamePackageStorage.ResolveImage(directory, scene.Variants[0].Image));
                    Message = packageStatus;
                }
                catch (Exception ex) when (IsReadError(ex))
                {
                    Message = label + "の素材を表示できません。" + ex.Message;
                }
            }
            else variants = Array.Empty<PackageVariant>();

            OnPropertyChanged(nameof(Image));
            OnPropertyChanged(nameof(VariantNames));
            selectedVariantIndex = variants.Count == 0 ? -1 : 0;
            OnPropertyChanged(nameof(SelectedVariantIndex));
            UpdateLines();
        }

        private void UpdateLines()
        {
            var lines = new List<PackagePreviewLine>(4);
            void Add(string speaker, Dictionary<string, string> text)
            {
                if (text != null && text.TryGetValue("ja", out var value) && !string.IsNullOrWhiteSpace(value))
                    lines.Add(new PackagePreviewLine(speaker, value));
            }
            if (Image != null && SelectedVariantIndex >= 0)
            {
                var variant = variants[SelectedVariantIndex];
                Add(IsPlayer ? "プレイヤー" : "客", IsPlayer ? variant.PlayerDialogue : variant.CustomerDialogue);
                Add("地の文", variant.PreDialogueNarration);
                Add(SelectedEmployee.Name, variant.Dialogue);
                Add("描写文", variant.Narration);
            }
            Lines = lines;
            OnPropertyChanged(nameof(Lines));
        }

        private static bool IsReadError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException
            || ex is InvalidDataException || ex is JsonException || ex is ArgumentException || ex is FormatException
            || ex is NotSupportedException || ex is InvalidOperationException || ex is System.Security.SecurityException
            || ex is System.Runtime.InteropServices.COMException;
    }
}
