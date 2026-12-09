using PromptMatrixStudio.Models;
using System;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;

namespace PromptMatrixStudio.Services
{
    public class GenerationFailedException : Exception
    {
        public GenerationFailedException(string message) : base(message) { }
    }

    public class GeneratedImage
    {
        public byte[] Bytes { get; set; }
        public string NodeId { get; set; }
        public string Filename { get; set; }
        public string Subfolder { get; set; }
        public string Type { get; set; }
    }

    public class ComfyGenerationClient
    {
        private static readonly HttpClient defaultClient = new HttpClient { Timeout = TimeSpan.FromSeconds(30) };
        private readonly HttpClient client;

        public ComfyGenerationClient(HttpClient httpClient = null) { client = httpClient ?? defaultClient; }

        public static Uri Address(string url)
        {
            if (!Uri.TryCreate(url, UriKind.Absolute, out var uri)
                || (uri.Scheme != "http" && uri.Scheme != "https")
                || uri.UserInfo.Length > 0 || uri.Query.Length > 0 || uri.Fragment.Length > 0)
                throw new InvalidDataException("ComfyUIの接続先URLが不正です。");
            return new Uri(uri.AbsoluteUri.TrimEnd('/') + "/");
        }

        public async Task<string> SubmitAsync(GenerationCandidate candidate, CancellationToken token)
        {
            using var graph = JsonDocument.Parse(candidate.WorkflowJson);
            var body = JsonSerializer.Serialize(new { prompt = graph.RootElement, client_id = candidate.Id });
            using var content = new StringContent(body, Encoding.UTF8, "application/json");
            using var response = await client.PostAsync(new Uri(Address(candidate.ServerUrl), "prompt"), content, token);
            var json = await response.Content.ReadAsStringAsync();
            if ((int)response.StatusCode == 400)
                throw new GenerationFailedException("ComfyUIがワークフローを受け付けませんでした：" + json);
            response.EnsureSuccessStatusCode();
            using var result = JsonDocument.Parse(json);
            if (result.RootElement.ValueKind != JsonValueKind.Object
                || !result.RootElement.TryGetProperty("prompt_id", out var id) || id.ValueKind != JsonValueKind.String
                || string.IsNullOrWhiteSpace(id.GetString()))
                throw new InvalidDataException("ComfyUIから実行IDを取得できません。");
            return id.GetString();
        }

        public async Task<GeneratedImage> CollectAsync(GenerationCandidate candidate, IProgress<string> progress,
            CancellationToken token)
        {
            var address = Address(candidate.ServerUrl);
            var deadline = DateTimeOffset.UtcNow.AddMinutes(10);
            var attempt = 0;
            while (DateTimeOffset.UtcNow < deadline)
            {
                token.ThrowIfCancellationRequested();
                using var response = await client.GetAsync(new Uri(address, "history/" + Uri.EscapeDataString(candidate.PromptId)), token);
                response.EnsureSuccessStatusCode();
                using var document = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
                if (document.RootElement.ValueKind != JsonValueKind.Object)
                    throw new InvalidDataException("ComfyUIの実行履歴が不正です。");
                if (document.RootElement.TryGetProperty(candidate.PromptId, out var entry))
                {
                    if (entry.ValueKind != JsonValueKind.Object) throw new InvalidDataException("生成結果が不正です。");
                    if (entry.TryGetProperty("status", out var status) && status.ValueKind == JsonValueKind.Object
                        && status.TryGetProperty("status_str", out var state) && state.GetString() == "error")
                        throw new GenerationFailedException("ComfyUIで生成に失敗しました：" + status.GetRawText());
                    if (entry.TryGetProperty("outputs", out var outputs) && outputs.ValueKind == JsonValueKind.Object)
                    {
                        // Save one candidate from the first image output, independently of UI selection.
                        foreach (var output in outputs.EnumerateObject())
                        {
                            if (output.Value.ValueKind != JsonValueKind.Object
                                || !output.Value.TryGetProperty("images", out var images)
                                || images.ValueKind != JsonValueKind.Array || images.GetArrayLength() == 0) continue;
                            var image = images[0];
                            if (image.ValueKind != JsonValueKind.Object
                                || !image.TryGetProperty("filename", out var filename) || filename.ValueKind != JsonValueKind.String
                                || string.IsNullOrWhiteSpace(filename.GetString()))
                                throw new InvalidDataException("生成画像のファイル情報が不正です。");
                            var name = filename.GetString();
                            var subfolder = image.TryGetProperty("subfolder", out var sub) ? sub.GetString() ?? "" : "";
                            var type = image.TryGetProperty("type", out var kind) ? kind.GetString() ?? "output" : "output";
                            var url = "view?filename=" + Uri.EscapeDataString(name) + "&subfolder="
                                + Uri.EscapeDataString(subfolder) + "&type=" + Uri.EscapeDataString(type);
                            progress?.Report("生成画像を取得しています…");
                            using var imageResponse = await client.GetAsync(new Uri(address, url), token);
                            imageResponse.EnsureSuccessStatusCode();
                            return new GeneratedImage
                            {
                                Bytes = await imageResponse.Content.ReadAsByteArrayAsync(),
                                NodeId = output.Name, Filename = name, Subfolder = subfolder, Type = type
                            };
                        }
                    }
                    throw new GenerationFailedException("生成履歴に画像がありません。画像を出力するノードを確認してください。");
                }
                progress?.Report("ComfyUIの生成結果を待っています…（確認 " + ++attempt + " 回）");
                await Task.Delay(1500, token);
            }
            throw new TimeoutException("結果待ちが10分を超えました。「結果を再取得」で続けられます。");
        }
    }
}
