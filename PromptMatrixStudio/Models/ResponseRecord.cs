using System;
using System.Text.Json;
using System.Threading;

namespace PromptMatrixStudio.Models
{
    // Publish only after the caller has checked duplicates and filled the actual slot.
    public sealed class ResponseRecord : IDisposable
    {
        private readonly Action<ResponseRecord> publish;
        private readonly CancellationToken token;
        public DateTimeOffset Started { get; } = DateTimeOffset.UtcNow;
        public string LocalTime => Started.ToLocalTime().ToString("yyyy/MM/dd HH:mm:ss");
        public string Model { get; }
        public string Kind { get; }
        public string Person { get; }
        public string Scene { get; }
        public string Source { get; private set; } = "応答なし";
        public string Raw { get; private set; } = "";
        public string Result { get; private set; }
        public string Reason { get; private set; } = "";
        public bool Failed { get; private set; }

        internal ResponseRecord(string model, string kind, string person, string scene,
            CancellationToken token, Action<ResponseRecord> publish)
        {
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

        internal void Reject(Exception error)
        {
            Failed = true;
            Result = error is JsonException ? "JSON解析失敗" : "取り込み失敗";
            Reason = error is JsonException json
                ? $"{Source}のJSON形式が不正です（行 {json.LineNumber + 1}、バイト位置 {json.BytePositionInLine}）。"
                : error.Message;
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
            publish(this);
        }
    }
}
