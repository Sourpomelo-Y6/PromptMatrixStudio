using System;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading;

namespace PromptMatrixStudio.Models
{
    // Publish only after the caller has checked duplicates and filled the actual slot.
    public sealed class ResponseRecord : IDisposable
    {
        private Action<ResponseRecord> publish;
        private CancellationToken token;
        [JsonIgnore]
        public Guid SessionId { get; } = Guid.NewGuid();
        public DateTimeOffset Started { get; init; } = DateTimeOffset.UtcNow;
        [JsonIgnore]
        public string LocalTime => Started.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss");
        public string Model { get; init; }
        public string Kind { get; init; }
        public string Person { get; init; }
        public string Scene { get; init; }
        public bool Batch { get; init; }
        [JsonIgnore]
        public string Mode => Batch ? "一括" : "単一";
        public string PersonId { get; init; }
        public string InteractionId { get; init; }
        public string ActionId { get; init; }
        public string ReactionId { get; init; }

        [JsonInclude]
        public string Source { get; private set; } = "応答なし";
        [JsonInclude]
        public string Raw { get; private set; } = "";
        [JsonInclude]
        public string Result { get; private set; }
        [JsonInclude]
        public string Reason { get; private set; } = "";
        [JsonInclude]
        public bool Failed { get; private set; }

        public ResponseRecord() { }

        internal ResponseRecord(string model, string kind, string person, string scene, bool batch,
            string personId, string interactionId, string actionId, string reactionId,
            CancellationToken token, Action<ResponseRecord> publish)
        {
            Batch = batch;
            PersonId = personId;
            InteractionId = interactionId;
            ActionId = actionId;
            ReactionId = reactionId;
            Model = model;
            Kind = kind;
            Person = person;
            Scene = scene;
            this.token = token;
            this.publish = publish;
        }

        internal void Capture(string source, string raw)
        {
            Source = source;
            Raw = raw;
        }

        internal void Reject(Exception error, string category = "取り込み失敗")
        {
            Failed = true;
            Result = error is JsonException ? "JSON解析失敗" : category;
            Reason = error is JsonException json
                ? $"{Source}のJSON形式が不正です（行 {json.LineNumber + 1}、バイト位置 {json.BytePositionInLine}）。"
                : error.Message;
        }

        internal void SaveFailed(Exception error)
        {
            Failed = true;
            Result = "候補保存失敗";
            Reason = error.Message;
        }

        internal void Added() => Result = "候補追加成功";

        public void Dispose()
        {
            if (Result == null)
            {
                if (token.IsCancellationRequested)
                    Result = "中断";
                else
                {
                    Failed = true;
                    Result = "通信失敗";
                    Reason = "LLMへの接続または応答に失敗しました。接続先とモデルを確認してください。";
                }
            }
            token = default;
            var complete = publish;
            publish = null;
            complete?.Invoke(this);
        }
    }
}
