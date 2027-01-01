using System.Threading.Channels;

namespace SkillChecker.Common.Protocol
{
    // Клиент постоянно читает уведомления. Сервер читает следующий запрос после ответа.
    public sealed class ProtocolChannel(Stream stream, bool server)
    {
        private readonly SemaphoreSlim _writer = new(1, 1);
        private readonly Channel<TransferFrame> _acks = Channel.CreateBounded<TransferFrame>(1);
        private volatile TransferFrame? _expected;
        public Func<bool>? CanSubmit { get; init; }
        public Action? OnActivity { get; init; }
        public Action? OnSubmission { get; init; }
        public DateTimeOffset ReceivedAt { get; private set; }

        public async Task SendAsync(ProtocolMessage message, CancellationToken token)
        {
            using var timeout = new TransferTimeout(token);
            bool large = MessageLimits.Limit(message.Type) > MessageLimits.ControlBytes;
            using var reservation = large ? await TransferBudget.Shared.PrepareAsync(timeout.Token).ConfigureAwait(false) : null;
            byte[] raw = message.ToUtf8();
            var body = MessageBody.Prepare(message, raw);
            var first = MessageTransfer.Describe(message, raw, body);
            if (first.Kind == FrameKind.Data)
            {
                await WriteAsync(first, timeout.Token).ConfigureAwait(false);
                return;
            }

            try
            {
                _expected = Control(FrameKind.Ready, first);
                await WriteAsync(first, timeout.Token).ConfigureAwait(false);
                await ExpectAsync(timeout.Token).ConfigureAwait(false);
                timeout.Progress();
                _expected = null;
                foreach (var part in MessageTransfer.Split(first, body.Bytes))
                {
                    if (part.Number == MessageLimits.Parts(body.Bytes.Length))
                        _expected = Control(FrameKind.Received, first);
                    await WriteAsync(part, timeout.Token).ConfigureAwait(false);
                    // Движение потока поддерживает статус связи. Получение подтверждает только RECEIVED.
                    if (server) OnActivity?.Invoke();
                    timeout.Progress();
                }
                await ExpectAsync(timeout.Token).ConfigureAwait(false);
            }
            finally
            {
                _expected = null;
            }
        }

        private static TransferFrame Control(FrameKind kind, TransferFrame frame) =>
            new(kind, frame.Request, frame.Transfer);

        private async Task ExpectAsync(CancellationToken token)
        {
            // На клиенте квитанции уже читает фоновый цикл. Два читателя TLS недопустимы.
            TransferFrame frame;
            try
            {
                frame = server ? await ReadFrameAsync(token).ConfigureAwait(false)
                    : await _acks.Reader.ReadAsync(token).ConfigureAwait(false);
            }
            catch (ChannelClosedException ex)
            {
                throw new IOException("Подтверждение передачи не получено.", ex);
            }
            if (frame != _expected)
                throw new ProtocolException("Неверное подтверждение передачи.");
        }

        private async Task WriteAsync(TransferFrame frame, CancellationToken token)
        {
            await _writer.WaitAsync(token).ConfigureAwait(false);
            try
            {
                await ProtocolFramer.WriteBytesAsync(stream, frame.Encode(), token).ConfigureAwait(false);
            }
            finally
            {
                _writer.Release();
            }
        }

        private async Task<TransferFrame> ReadFrameAsync(CancellationToken token)
        {
            var bytes = await ProtocolFramer.ReadBytesAsync(stream, token).ConfigureAwait(false);
            ReceivedAt = DateTimeOffset.UtcNow;
            var frame = TransferFrame.Decode(bytes);
            OnActivity?.Invoke();
            return frame;
        }

        public async Task<ProtocolMessage> ReadAsync(CancellationToken token)
        {
            try
            {
                while (true)
                {
                    var first = await ReadFrameAsync(token).ConfigureAwait(false);
                    if (first.Kind is FrameKind.Ready or FrameKind.Received)
                    {
                        if (server || first != _expected || !_acks.Writer.TryWrite(first))
                            throw new ProtocolException("Неожиданная квитанция.");
                        continue;
                    }
                    if (first.Kind is not (FrameKind.Data or FrameKind.Begin))
                        throw new ProtocolException("Ожидалось сообщение или начало передачи.");
                    return await ReceiveAsync(first, token).ConfigureAwait(false);
                }
            }
            catch (Exception ex)
            {
                _acks.Writer.TryComplete(ex);
                throw;
            }
        }

        private async Task<ProtocolMessage> ReceiveAsync(TransferFrame first, CancellationToken token)
        {
            using var timeout = new TransferTimeout(token);
            bool submission = first.Command == Commands.SubmitOnce;
            if (server && (first.Command is Commands.TestData or Commands.TestsList or Commands.Review or Commands.Result ||
                submission && CanSubmit?.Invoke() == false && first.Kind == FrameKind.Begin) || !server && submission)
                throw new ProtocolException("Команда недоступна на этом соединении.");
            if (first.Kind == FrameKind.Data && submission)
                OnSubmission?.Invoke();
            using var reservation = first.Number > MessageLimits.ControlBytes
                ? await TransferBudget.Shared.ReceiveAsync(timeout.Token).ConfigureAwait(false) : null;
            if (first.Kind == FrameKind.Data)
            {
                var raw = new MessageBody(first.Content!, first.Number).Decode(first.Command);
                return MessageTransfer.Parse(first, raw);
            }

            var transfer = new MessageTransfer(first);
            await WriteAsync(Control(FrameKind.Ready, first), timeout.Token).ConfigureAwait(false);
            do
            {
                timeout.Progress();
            } while (!transfer.Append(await ReadFrameAsync(timeout.Token).ConfigureAwait(false)));

            if (first.Command == Commands.SubmitOnce) OnSubmission?.Invoke();
            var message = transfer.Finish();
            try
            {
                await WriteAsync(Control(FrameKind.Received, first), timeout.Token).ConfigureAwait(false);
            }
            catch (Exception ex) when (server && message.Type == Commands.SubmitOnce &&
                ex is IOException or OperationCanceledException or ObjectDisposedException)
            {
                // Проверенную работу передаём обработчику и при потере обратного канала.
            }
            return message;
        }
    }
}
