using System.Text.Encodings.Web;
using System.Text.Json;
using System.Text.Unicode;
using System.Text.Json.Serialization;
using SkillChecker.Common.Models;

namespace SkillChecker.Common.Protocol
{
    public sealed class ServerReplyException : Exception
    {
        public ServerReplyException(string message) : base(message) { }
    }

    public sealed record ProtocolMessage(int Version, Guid RequestId, string Type, JsonElement Payload)
    {
        public const int CurrentVersion = 2;
        public const string Hello = "HELLO";
        public const string Resumed = "RESUMED";
        public const string SettingsChanged = "SETTINGS_CHANGED";
        public const string Ping = "PING";
        private static readonly JsonSerializerOptions Options = new(JsonSerializerDefaults.Web)
        {
            Encoder = JavaScriptEncoder.Create(UnicodeRanges.BasicLatin, UnicodeRanges.Cyrillic)
        };

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public SessionTicket? Ticket { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool TrackAttempt { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingDefault)]
        public bool ResumeOnly { get; init; }

        public static ProtocolMessage Request(string type, object payload)
        {
            // Старый сервер ожидает название теста строкой и игнорирует новое поле.
            if (type == Commands.GetTest && payload is IndependentTest test)
                return Request(type, test.Name) with { TrackAttempt = true, ResumeOnly = test.ResumeOnly };
            return new ProtocolMessage(CurrentVersion, Guid.NewGuid(), type, JsonSerializer.SerializeToElement(payload, Options));
        }

        public ProtocolMessage Reply(string type, object payload)
        {
            return new ProtocolMessage(CurrentVersion, RequestId, type, JsonSerializer.SerializeToElement(payload, Options));
        }

        public ProtocolMessage Error(string message) => Reply(Commands.Error, message);

        public T Body<T>()
        {
            return Payload.Deserialize<T>(Options) ?? throw new ProtocolException("Нет данных сообщения.");
        }

        public T Response<T>(ProtocolMessage request, string expected)
        {
            if (Version != CurrentVersion)
                throw new ProtocolException("Версии протокола различаются. Обновите оба приложения.");
            if (RequestId != request.RequestId)
                throw new ProtocolException("Ответ не соответствует запросу.");
            if (Type == Commands.Error)
                throw new ServerReplyException(Body<string>());
            if (Type != expected)
                throw new ProtocolException("Неожиданный тип ответа.");
            return Body<T>();
        }

        public static int TextBytes(string value)
        {
            // Кавычки пустой строки уже учтены в заготовке работы.
            int bytes = 0;
            ReadOnlySpan<char> rest = value;
            while (!rest.IsEmpty)
            {
                int count = Math.Min(8192, rest.Length);
                if (count < rest.Length && char.IsHighSurrogate(rest[count - 1])) count--;
                bytes += JsonEncodedText.Encode(rest[..count], Options.Encoder).EncodedUtf8Bytes.Length;
                if (bytes > MessageLimits.MaxMessageBytes) break;
                rest = rest[count..];
            }
            return bytes;
        }

        public byte[] ToUtf8() => JsonSerializer.SerializeToUtf8Bytes(this, Options);

        public static ProtocolMessage FromUtf8(ReadOnlySpan<byte> json)
        {
            var message = JsonSerializer.Deserialize<ProtocolMessage>(json, Options);
            if (message == null || message.RequestId == Guid.Empty || string.IsNullOrWhiteSpace(message.Type) ||
                message.Payload.ValueKind == JsonValueKind.Undefined)
                throw new ProtocolException("Неверный формат сообщения.");
            return message;
        }

        public Task SendAsync(Stream stream, CancellationToken token)
        {
            return ProtocolFramer.WriteBytesAsync(stream, ToUtf8(), token);
        }

        public static async Task<ProtocolMessage> ReadAsync(Stream stream, CancellationToken token)
        {
            var json = await ProtocolFramer.ReadBytesAsync(stream, token).ConfigureAwait(false);
            return FromUtf8(json);
        }
    }

    public sealed record SessionTicket(Guid SessionId, byte[] Token);
    public sealed record TestListing(string Name, DateTime? StartTime, int TimeMinutes);
    public sealed record IndependentTest(string Name, bool ResumeOnly = false);
    public sealed record TestContent(List<QuestionView> Questions, DateTime? WaitUntil, int TimeMinutes,
        bool SupportsSubmissionRecovery = false)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? AttemptId { get; init; }

        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public int? SecondsLeft { get; init; }
    }

    public sealed record Submission(string StudentName, string Group, string TestName, List<List<int>> Answers, List<string> TextAnswers, Guid? RunId = null)
    {
        [JsonIgnore(Condition = JsonIgnoreCondition.WhenWritingNull)]
        public Guid? AttemptId { get; init; }
    }
    public sealed record SubmissionAttempt(Guid Id, Submission Work);
    public sealed record GradedAnswer(bool IsCorrect, List<int> CorrectIndices, List<string> AcceptableAnswers);
    public sealed record Grade(double Score, int CorrectAnswers, List<GradedAnswer> Answers);
}
