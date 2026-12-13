using PromptMatrixStudio.Models;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PromptMatrixStudio.Services
{
    internal sealed class LocalTextClient
    {
        private static readonly HttpClient Client = new HttpClient(
            new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
            { Timeout = TimeSpan.FromMinutes(2) };

        public static Uri ResolveEndpoint(string server) => ResolveEndpoint(server, "chat/completions");

        private static Uri ResolveEndpoint(string server, string route)
        {
            if (!Uri.TryCreate(server?.Trim(), UriKind.Absolute, out var address)
                || !address.IsLoopback || (address.Scheme != "http" && address.Scheme != "https")
                || address.UserInfo.Length != 0 || address.Query.Length != 0 || address.Fragment.Length != 0)
                throw new ArgumentException("接続先にはローカルのAPI URLを入力してください。");
            return new Uri(address.AbsoluteUri.TrimEnd('/') + "/" + route);
        }

        public async Task<string[]> ListModelsAsync(string server)
        {
            var endpoint = ResolveEndpoint(server, "models");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(5));
            using var response = await Client.GetAsync(endpoint, timeout.Token);
            response.EnsureSuccessStatusCode();
            using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (document.RootElement.ValueKind != JsonValueKind.Object
                || !document.RootElement.TryGetProperty("data", out var models) || models.ValueKind != JsonValueKind.Array)
                throw new InvalidDataException("モデル一覧の形式が不正です。");

            return models.EnumerateArray()
                .Where(item => item.ValueKind == JsonValueKind.Object && item.TryGetProperty("id", out var id)
                    && id.ValueKind == JsonValueKind.String)
                .Select(item => item.GetProperty("id").GetString())
                .Where(id => !string.IsNullOrWhiteSpace(id))
                .Distinct(StringComparer.Ordinal)
                .ToArray();
        }

        public async Task<SceneTextDraft> GenerateAsync(Uri endpoint, string model, string scene, SceneTextDraft[] existing, CancellationToken cancellationToken)
        {
            var existingText = existing.Select(item => item.EmployeeDialogue.Trim()).ToArray();
            var text = await RequestAsync(endpoint, model, scene, existingText, "従業員", "EmployeeDialogue", cancellationToken);
            var dialogue = text?.EmployeeDialogue?.Trim();
            if (string.IsNullOrWhiteSpace(dialogue))
                throw new InvalidDataException("LLM応答に従業員のセリフがありません。");
            if (existingText.Contains(dialogue))
                throw new InvalidDataException("既存の案と同じ従業員のセリフが返りました。");
            return new SceneTextDraft { EmployeeDialogue = dialogue };
        }

        public async Task<string> GeneratePartnerAsync(Uri endpoint, string model, string scene, string[] existing,
            string role, CancellationToken cancellationToken)
        {
            var text = await RequestAsync(endpoint, model, scene, existing, role, "PartnerDialogue", cancellationToken);
            var dialogue = text?.PartnerDialogue?.Trim();
            if (string.IsNullOrWhiteSpace(dialogue))
                throw new InvalidDataException("LLM応答に相手のセリフがありません。");
            return dialogue;
        }

        private static async Task<TextResponse> RequestAsync(Uri endpoint, string model, string scene,
            string[] existingText, string speaker, string key, CancellationToken cancellationToken)
        {
            var payload = new
            {
                model,
                stream = false,
                messages = new[]
                {
                    new { role = "system", content = $"日本語で{speaker}のセリフだけを1案作成してください。"
                        + "指定された口調と場面に合わせ、既存のセリフとは異なる表現にしてください。"
                        + "他の話者の発言、話者名、地の文、描写、解説、Markdownは含めないでください。"
                        + $"{key} だけをキーとし、値を空でない文字列とするJSONオブジェクトを返してください。" },
                    new { role = "user", content = scene + "\n既存の候補：" + JsonSerializer.Serialize(existingText) }
                }
            };
            using var response = await Client.PostAsJsonAsync(endpoint, payload, cancellationToken);
            response.EnsureSuccessStatusCode();
            using var envelope = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            if (envelope.RootElement.ValueKind != JsonValueKind.Object
                || !envelope.RootElement.TryGetProperty("choices", out var choices)
                || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0
                || choices[0].ValueKind != JsonValueKind.Object
                || !choices[0].TryGetProperty("message", out var message)
                || message.ValueKind != JsonValueKind.Object
                || !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String)
                throw new InvalidDataException("LLM応答に文章がありません。");

            return JsonSerializer.Deserialize<TextResponse>(content.GetString(),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }

        private sealed class TextResponse
        {
            public string EmployeeDialogue { get; set; }
            public string PartnerDialogue { get; set; }
        }
    }
}
