using PromptMatrixStudio.Models;
using System;
using System.Diagnostics;
using System.IO;
using System.Net.Sockets;
using System.Linq;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PromptMatrixStudio.Services
{
    internal sealed class TextGenerationException : Exception
    {
        public string Category { get; }
        public TextGenerationException(string category, string message) : base(message) => Category = category;
    }

    internal sealed class LocalTextClient
    {
        private static readonly HttpClient Client = new HttpClient(
            new HttpClientHandler { AllowAutoRedirect = false, UseProxy = false })
            { Timeout = Timeout.InfiniteTimeSpan };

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

        public async Task<SceneTextDraft> GenerateAsync(Uri endpoint, string model, string scene, SceneTextDraft[] existing, CancellationToken cancellationToken, ResponseRecord record,
            bool includeExistingInPrompt = true)
        {
            var existingText = existing.Select(item => item.EmployeeDialogue.Trim()).ToArray();
            var text = await RequestAsync(endpoint, model, scene, includeExistingInPrompt ? existingText : Array.Empty<string>(),
                DialogueInstruction("従業員"), "EmployeeDialogue", cancellationToken, record);
            var dialogue = text?.EmployeeDialogue?.Trim();
            if (dialogue == null)
                throw new TextGenerationException("必要項目なし", "応答に EmployeeDialogue の文字列がありません。");
            if (dialogue.Length == 0)
                throw new TextGenerationException("空欄", "従業員のセリフが空です。");
            if (existingText.Contains(dialogue))
                throw new TextGenerationException("重複", "既存の候補と同じセリフです。");
            return new SceneTextDraft { EmployeeDialogue = dialogue };
        }

        public async Task<string> GeneratePartnerAsync(Uri endpoint, string model, string scene, string[] existing,
            string role, CancellationToken cancellationToken, ResponseRecord record)
        {
            var text = await RequestAsync(endpoint, model, scene, existing, DialogueInstruction(role), "PartnerDialogue", cancellationToken, record);
            var dialogue = text?.PartnerDialogue?.Trim();
            if (dialogue == null) throw new TextGenerationException("必要項目なし", "応答に PartnerDialogue の文字列がありません。");
            if (dialogue.Length == 0) throw new TextGenerationException("空欄", "相手のセリフが空です。");
            return dialogue;
        }

        private static string DialogueInstruction(string speaker) =>
            $"日本語で{speaker}のセリフだけを1案作成してください。"
            + "指定された口調と場面に合わせ、既存のセリフとは異なる表現にしてください。"
            + "他の話者の発言、話者名、地の文、描写、解説、Markdownは含めないでください。";

        public async Task<string> GenerateNarrationAsync(Uri endpoint, string model, string scene, string[] existing,
            bool beforeSpeech, CancellationToken cancellationToken, ResponseRecord record)
        {
            var instruction = (beforeSpeech
                ? "従業員の発言直前の仕草・表情・状況を地の文で描いてください。発言後の展開は書かないでください。"
                : "従業員の発言直後の動作・場面の変化を描写してください。発言前の状況は繰り返さないでください。")
                + "従業員の性格と場面に合わせ、既存の候補と異なる日本語の短い文章を1案だけ作成してください。"
                + "相手が交代しても成立するように、相手の名前・属性・特定の発言に依存しないでください。"
                + "セリフ、引用、話者名、解説、Markdownは含めないでください。";
            var response = await RequestAsync(endpoint, model, scene, existing, instruction, "Narration", cancellationToken, record);
            var line = response?.Narration?.Trim();
            if (line == null) throw new TextGenerationException("必要項目なし", "応答に Narration の文字列がありません。");
            if (line.Length == 0) throw new TextGenerationException("空欄", "語りの本文が空です。");
            if (line.IndexOfAny(new[] { '「', '」', '『', '』', '“', '”', '"' }) >= 0)
                throw new TextGenerationException("引用符による除外", "引用符を含む応答を除外しました。");
            return line;
        }

        private static async Task<string> SendAsync<T>(Uri endpoint, T payload, CancellationToken user, ResponseRecord record)
        {
            var seconds = record.TimeoutSeconds ?? 120;
            record.Endpoint = endpoint.GetLeftPart(UriPartial.Authority)
                + (endpoint.AbsolutePath is "/v1/chat/completions" or "/chat/completions"
                    ? endpoint.AbsolutePath : "/…/chat/completions");
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(seconds));
            using var linked = CancellationTokenSource.CreateLinkedTokenSource(user, timeout.Token);
            var timer = Stopwatch.StartNew();
            try
            {
                using var request = new HttpRequestMessage(HttpMethod.Post, endpoint) { Content = JsonContent.Create(payload) };
                using var response = await Client.SendAsync(request, HttpCompletionOption.ResponseHeadersRead, linked.Token);
                record.HttpStatus = (int)response.StatusCode;
                var raw = await response.Content.ReadAsStringAsync(linked.Token);
                record.Capture("API応答本文", raw);
                if (!response.IsSuccessStatusCode)
                {
                    // Never include a server-supplied reason phrase in copied diagnostics.
                    var error = new HttpRequestException($"HTTP {record.HttpStatus} ({response.StatusCode})", null, response.StatusCode);
                    var hint = record.HttpStatus switch
                    {
                        400 => "要求内容を確認してください。",
                        404 => "APIのパスとモデル指定を確認してください。",
                        500 => "サーバーログを確認してください。",
                        503 => "一時的な利用停止や負荷を確認してください。",
                        _ => "サーバーの応答を確認してください。"
                    };
                    record.CommunicationFailed(error, $"HTTP {record.HttpStatus}　{hint}", error.Message);
                    throw error;
                }
                return raw;
            }
            catch (Exception ex) when (!user.IsCancellationRequested && !record.Failed
                && ex is HttpRequestException or IOException or OperationCanceledException)
            {
                if (timeout.IsCancellationRequested)
                    record.CommunicationFailed(ex, $"タイムアウト（上限{seconds}秒）", "応答待ちの制限時間を超えました。");
                else if (ex.GetBaseException() is SocketException socket)
                    record.CommunicationFailed(socket, socket.SocketErrorCode == SocketError.ConnectionRefused
                        ? "接続拒否。サーバーの起動と待ち受けポートを確認してください。" : "ソケット通信に失敗しました。",
                        new SocketException(socket.ErrorCode).Message);
                else
                    record.CommunicationFailed(ex, "通信に失敗しました。", ex.Message.Contains(endpoint.Host)
                        || ex.Message.Contains('/') || ex.Message.Contains(':') ? $"エラーコード 0x{ex.HResult:X8}" : ex.Message);
                throw;
            }
            finally
            {
                record.ElapsedMilliseconds = timer.ElapsedMilliseconds;
            }
        }

        private static async Task<TextResponse> RequestAsync(Uri endpoint, string model, string scene,
            string[] existingText, string instruction, string key, CancellationToken cancellationToken, ResponseRecord record)
        {
            var payload = new
            {
                model,
                stream = false,
                messages = new[]
                {
                    new { role = "system", content = instruction
                        + $"{key} だけをキーとし、値を空でない文字列とするJSONオブジェクトを返してください。" },
                    new { role = "user", content = scene + "\n既存の候補：" + JsonSerializer.Serialize(existingText) }
                }
            };
            var raw = await SendAsync(endpoint, payload, cancellationToken, record);
            using var envelope = JsonDocument.Parse(raw);
            if (envelope.RootElement.ValueKind != JsonValueKind.Object
                || !envelope.RootElement.TryGetProperty("choices", out var choices)
                || choices.ValueKind != JsonValueKind.Array || choices.GetArrayLength() == 0
                || choices[0].ValueKind != JsonValueKind.Object
                || !choices[0].TryGetProperty("message", out var message)
                || message.ValueKind != JsonValueKind.Object
                || !message.TryGetProperty("content", out var content) || content.ValueKind != JsonValueKind.String)
                throw new TextGenerationException("必要項目なし", "LLM応答に文章がありません。");

            var body = content.GetString();
            record?.Capture("LLM応答原文", body);
            if (string.IsNullOrWhiteSpace(body))
                throw new TextGenerationException("空欄", "LLM応答の本文が空です。");
            return JsonSerializer.Deserialize<TextResponse>(UnwrapJsonBlock(body),
                new JsonSerializerOptions { PropertyNameCaseInsensitive = true });
        }

        private static string UnwrapJsonBlock(string body)
        {
            const string fence = "```";
            var text = body.Trim();
            if (text.Length < 2 * fence.Length || !text.StartsWith(fence, StringComparison.Ordinal)
                || !text.EndsWith(fence, StringComparison.Ordinal)) return body;

            // Keep the original line numbers in JSON errors. Never extract a fragment from prose.
            int start = body.Length - body.TrimStart().Length;
            int end = start + text.Length - fence.Length;
            int tagStart = start + fence.Length;
            while (tagStart < end && char.IsWhiteSpace(body[tagStart])) tagStart++;
            int prefixEnd = body.AsSpan(tagStart, end - tagStart).StartsWith("json", StringComparison.OrdinalIgnoreCase)
                ? tagStart + 4 : start + fence.Length;
            var chars = body.ToCharArray();
            for (int i = start; i < prefixEnd; i++)
                if (!char.IsWhiteSpace(chars[i])) chars[i] = ' ';
            return new string(chars, 0, end);
        }

        private sealed class TextResponse
        {
            public string EmployeeDialogue { get; set; }
            public string PartnerDialogue { get; set; }
            public string Narration { get; set; }
        }
    }
}
