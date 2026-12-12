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
            var existingText = existing.Select(draft => new
            {
                draft.CustomerDialogue,
                draft.PlayerDialogue,
                draft.PreDialogueNarration,
                draft.EmployeeDialogue,
                draft.Narration
            });
            var payload = new
            {
                model,
                stream = false,
                messages = new[]
                {
                    new { role = "system", content = "日本語のゲーム場面の文章を1案作成してください。"
                        + "客とプレイヤーは同じ相手役の代替で、同時に話しません。従業員の口調を守り、図示された仕草の指定があれば維持してください。"
                        + "地の文は従業員の発言直前、描写文は発言直後の描写です。既存の候補と異なる表現にしてください。"
                        + "Markdownや解説なしで、CustomerDialogue, PlayerDialogue, PreDialogueNarration, EmployeeDialogue, Narration を"
                        + "キーとするJSONオブジェクトだけを返してください。5項目を空欄のない文字列にしてください。" },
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

            var text = JsonSerializer.Deserialize<TextResponse>(content.GetString(),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
            var draft = new SceneTextDraft
            {
                CustomerDialogue = text?.CustomerDialogue,
                PlayerDialogue = text?.PlayerDialogue,
                PreDialogueNarration = text?.PreDialogueNarration,
                EmployeeDialogue = text?.EmployeeDialogue,
                Narration = text?.Narration
            };
            if (!draft.IsComplete)
                throw new InvalidDataException("LLM応答には5項目すべての文章が必要です。");
            if (existing.Any(item => item.CustomerDialogue.Trim() == draft.CustomerDialogue.Trim()
                && item.PlayerDialogue.Trim() == draft.PlayerDialogue.Trim()
                && item.PreDialogueNarration.Trim() == draft.PreDialogueNarration.Trim()
                && item.EmployeeDialogue.Trim() == draft.EmployeeDialogue.Trim()
                && item.Narration.Trim() == draft.Narration.Trim()))
                throw new InvalidDataException("既存の案と同じ文章が返りました。");
            return draft;
        }

        private sealed class TextResponse
        {
            public string CustomerDialogue { get; set; }
            public string PlayerDialogue { get; set; }
            public string PreDialogueNarration { get; set; }
            public string EmployeeDialogue { get; set; }
            public string Narration { get; set; }
        }
    }
}
