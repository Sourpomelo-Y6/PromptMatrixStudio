using Microsoft.Win32;
using PromptMatrixStudio.Common;
using PromptMatrixStudio.Models;
using System;
using System.Collections.Generic;
using System.Collections.ObjectModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;
using System.Windows.Input;

namespace PromptMatrixStudio.ViewModels
{
    public class ComfySetupModel : ObservableObject
    {
        private static readonly HttpClient defaultClient = new HttpClient { Timeout = TimeSpan.FromSeconds(10) };
        private readonly HttpClient client;
        private readonly string storagePath;
        private bool loadFailed;
        private string serverUrl = "http://127.0.0.1:8188";
        private string workflowPath = "";
        private string connectionMessage;
        private string workflowMessage;
        private string message;
        private bool isChecking;
        private JsonElement? nodeCatalog;
        private string checkedUrl;
        private WorkflowInput positiveInput;
        private WorkflowInput negativeInput;
        private WorkflowInput seedInput;

        public string ServerUrl
        {
            get => serverUrl;
            set
            {
                if (serverUrl == value) return;
                serverUrl = value;
                checkedUrl = null;
                nodeCatalog = null;
                ConnectionMessage = "接続先が変更されました。接続確認してください。";
                MappingChanged();
                OnPropertyChanged();
            }
        }
        public string WorkflowPath { get => workflowPath; private set { workflowPath = value; OnPropertyChanged(); } }
        public ObservableCollection<WorkflowInput> TextInputs { get; } = new ObservableCollection<WorkflowInput>();
        public ObservableCollection<WorkflowInput> IntegerInputs { get; } = new ObservableCollection<WorkflowInput>();
        public WorkflowInput PositiveInput { get => positiveInput; set { positiveInput = value; OnPropertyChanged(); MappingChanged(); } }
        public WorkflowInput NegativeInput { get => negativeInput; set { negativeInput = value; OnPropertyChanged(); MappingChanged(); } }
        public WorkflowInput SeedInput { get => seedInput; set { seedInput = value; OnPropertyChanged(); MappingChanged(); } }
        public bool IsChecking { get => isChecking; private set { isChecking = value; OnPropertyChanged(); CommandManager.InvalidateRequerySuggested(); } }
        public string ConnectionMessage { get => connectionMessage; private set { connectionMessage = value; OnPropertyChanged(); } }
        public string WorkflowMessage { get => workflowMessage; private set { workflowMessage = value; OnPropertyChanged(); } }
        public string Message { get => message; private set { message = value; OnPropertyChanged(); } }
        public ICommand CheckConnection { get; }
        public ICommand PickWorkflow { get; }
        public ICommand ValidateWorkflow { get; }
        public ICommand SaveSettings { get; }

        public ComfySetupModel(string path, HttpClient httpClient = null)
        {
            storagePath = StudioStorage.ResolveDataFile(path);
            client = httpClient ?? defaultClient;
            CheckConnection = new RelayCommand(async () => await CheckConnectionAsync(), () => !IsChecking);
            PickWorkflow = new RelayCommand(() =>
            {
                var dialog = new OpenFileDialog { Title = "ComfyUIのAPI形式ワークフローを選択", Filter = "JSON (*.json)|*.json", CheckFileExists = true };
                if (dialog.ShowDialog() == true) LoadWorkflow(dialog.FileName);
            });
            ValidateWorkflow = new RelayCommand(() => Validate());
            SaveSettings = new RelayCommand(() => TrySave(), () => !loadFailed);
            try
            {
                if (!File.Exists(storagePath)) return;
                var settings = JsonSerializer.Deserialize<SetupData>(File.ReadAllText(storagePath))
                    ?? throw new InvalidDataException("接続設定が空です。");
                serverUrl = settings.ServerUrl ?? "http://127.0.0.1:8188";
                if (!string.IsNullOrWhiteSpace(settings.WorkflowPath))
                {
                    if (LoadWorkflow(settings.WorkflowPath))
                    {
                        PositiveInput = Find(TextInputs, settings.PositiveNode, settings.PositiveName);
                        NegativeInput = Find(TextInputs, settings.NegativeNode, settings.NegativeName);
                        SeedInput = Find(IntegerInputs, settings.SeedNode, settings.SeedName);
                        Validate();
                    }
                }
                Message = "接続・ワークフロー設定を読み込みました。";
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                loadFailed = true;
                Message = "接続設定を読み込めません。保存データを確認して再起動してください：" + ex.Message;
            }
        }

        private void MappingChanged() => WorkflowMessage = "入力先を変更しました。「入力先を検査」で確認してください。";

        private static WorkflowInput Find(IEnumerable<WorkflowInput> inputs, string node, string name) =>
            inputs.FirstOrDefault(input => input.NodeId == node && input.InputName == name);

        private static bool IsFileError(Exception ex) => ex is IOException || ex is UnauthorizedAccessException
            || ex is JsonException || ex is InvalidDataException || ex is ArgumentException || ex is InvalidOperationException
            || ex is NotSupportedException;

        private Uri ServerAddress()
        {
            if (!Uri.TryCreate(ServerUrl?.Trim(), UriKind.Absolute, out var uri)
                || (uri.Scheme != "http" && uri.Scheme != "https")
                || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
                throw new InvalidDataException("接続先にはhttpまたはhttpsのURLを指定してください。");
            return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
        }

        public async Task CheckConnectionAsync()
        {
            if (IsChecking) return;
            IsChecking = true;
            nodeCatalog = null;
            checkedUrl = null;
            var requestedUrl = ServerUrl;
            ConnectionMessage = "ComfyUIへ接続中…";
            try
            {
                var address = ServerAddress();
                using var statsResponse = await client.GetAsync(new Uri(address, "system_stats"));
                statsResponse.EnsureSuccessStatusCode();
                using var stats = JsonDocument.Parse(await statsResponse.Content.ReadAsStringAsync());
                if (stats.RootElement.ValueKind != JsonValueKind.Object
                    || !stats.RootElement.TryGetProperty("system", out var system) || system.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("ComfyUIのシステム情報を確認できません。");
                using var response = await client.GetAsync(new Uri(address, "object_info"));
                response.EnsureSuccessStatusCode();
                using var nodes = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                if (nodes.RootElement.ValueKind != JsonValueKind.Object || !nodes.RootElement.EnumerateObject().Any())
                    throw new InvalidDataException("ComfyUIのノード情報を確認できません。");
                if (requestedUrl != ServerUrl) return;
                nodeCatalog = nodes.RootElement.Clone();
                checkedUrl = ServerUrl;
                ConnectionMessage = "ComfyUIへ接続できました。利用可能なノード：" + nodes.RootElement.EnumerateObject().Count();
            }
            catch (Exception ex) when (ex is HttpRequestException || ex is TaskCanceledException || ex is JsonException
                || ex is InvalidDataException || ex is InvalidOperationException || ex is ArgumentException)
            {
                if (requestedUrl == ServerUrl) ConnectionMessage = "接続確認に失敗しました：" + ex.Message;
            }
            finally { IsChecking = false; }
        }

        public bool LoadWorkflow(string path)
        {
            TextInputs.Clear();
            IntegerInputs.Clear();
            PositiveInput = null;
            NegativeInput = null;
            SeedInput = null;
            WorkflowPath = path;
            try
            {
                WorkflowPath = StudioStorage.ResolveDataFile(path);
                var workflow = ApiWorkflow.Read(WorkflowPath);
                foreach (var input in workflow.TextInputs) TextInputs.Add(input);
                foreach (var input in workflow.IntegerInputs) IntegerInputs.Add(input);
                WorkflowMessage = "API形式を読み込みました。ポジティブ・ネガティブ・seedの入力先を選択してください。";
                return true;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                WorkflowMessage = "ワークフローを読み込めません：" + ex.Message;
                return false;
            }
        }

        public bool Validate()
        {
            try
            {
                var workflow = ApiWorkflow.Read(StudioStorage.ResolveDataFile(WorkflowPath));
                if (PositiveInput == null || NegativeInput == null || SeedInput == null)
                    throw new InvalidDataException("ポジティブ・ネガティブ・seedの入力先をすべて選んでください。");
                var positive = Find(workflow.TextInputs, PositiveInput.NodeId, PositiveInput.InputName);
                var negative = Find(workflow.TextInputs, NegativeInput.NodeId, NegativeInput.InputName);
                var seed = Find(workflow.IntegerInputs, SeedInput.NodeId, SeedInput.InputName);
                if (positive == null || negative == null || seed == null)
                    throw new InvalidDataException("入力先が存在しないか、文字列／非負整数の型が一致しません。ファイルを選び直してください。");
                if (PositiveInput.NodeId == NegativeInput.NodeId && PositiveInput.InputName == NegativeInput.InputName)
                    throw new InvalidDataException("ポジティブとネガティブには別の入力先を選んでください。");
                if (nodeCatalog.HasValue && checkedUrl == ServerUrl)
                {
                    var missing = workflow.NodeTypes.Distinct().Where(type => !nodeCatalog.Value.TryGetProperty(type, out _)).ToArray();
                    if (missing.Length > 0)
                        throw new InvalidDataException("接続先に必要なノードがありません：" + string.Join(", ", missing));
                    CheckInputType(positive, "STRING");
                    CheckInputType(negative, "STRING");
                    CheckInputType(seed, "INT");
                    WorkflowMessage = "入力先の型と接続先のノードを確認しました。";
                }
                else WorkflowMessage = "入力先の形式を確認しました。接続先のノード確認には「接続確認」を実行してください。";
                return true;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                WorkflowMessage = "入力先の検査に失敗しました：" + ex.Message;
                return false;
            }
        }

        private void CheckInputType(WorkflowInput selected, string expectedType)
        {
            var node = nodeCatalog.Value.GetProperty(selected.ClassType);
            if (node.ValueKind == JsonValueKind.Object && node.TryGetProperty("input", out var inputs)
                && inputs.ValueKind == JsonValueKind.Object)
            {
                foreach (var group in new[] { "required", "optional" })
                {
                    if (!inputs.TryGetProperty(group, out var fields) || fields.ValueKind != JsonValueKind.Object
                        || !fields.TryGetProperty(selected.InputName, out var definition)) continue;
                    if (definition.ValueKind == JsonValueKind.Array && definition.GetArrayLength() > 0
                        && definition[0].ValueKind == JsonValueKind.String && definition[0].GetString() == expectedType)
                        return;
                    break;
                }
            }
            throw new InvalidDataException("接続先の入力型が " + expectedType + " ではありません：" + selected.Label);
        }

        public bool TrySave()
        {
            if (loadFailed) return false;
            try
            {
                ServerAddress();
                if (!string.IsNullOrWhiteSpace(WorkflowPath) && !Validate())
                {
                    Message = "ワークフローの検査結果を確認してください。";
                    return false;
                }
                var settings = new SetupData
                {
                    ServerUrl = ServerUrl.Trim(), WorkflowPath = WorkflowPath,
                    PositiveNode = PositiveInput?.NodeId, PositiveName = PositiveInput?.InputName,
                    NegativeNode = NegativeInput?.NodeId, NegativeName = NegativeInput?.InputName,
                    SeedNode = SeedInput?.NodeId, SeedName = SeedInput?.InputName
                };
                Directory.CreateDirectory(Path.GetDirectoryName(storagePath));
                var temporaryPath = storagePath + ".tmp";
                File.WriteAllText(temporaryPath, JsonSerializer.Serialize(settings, new JsonSerializerOptions { WriteIndented = true }));
                File.Move(temporaryPath, storagePath, true);
                Message = "接続・ワークフロー設定を保存しました。";
                return true;
            }
            catch (Exception ex) when (IsFileError(ex))
            {
                Message = "接続設定を保存できません：" + ex.Message;
                return false;
            }
        }

        public class SetupData
        {
            public string ServerUrl { get; set; } = "http://127.0.0.1:8188";
            public string WorkflowPath { get; set; } = "";
            public string PositiveNode { get; set; }
            public string PositiveName { get; set; }
            public string NegativeNode { get; set; }
            public string NegativeName { get; set; }
            public string SeedNode { get; set; }
            public string SeedName { get; set; }
        }
    }
}
