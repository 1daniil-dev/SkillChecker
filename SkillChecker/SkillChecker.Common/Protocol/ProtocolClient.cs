using System.Net.Security;
using System.Net.Sockets;
using System.Threading.Channels;

namespace SkillChecker.Common.Protocol
{
    internal sealed class IncompatibleProtocolException()
        : ProtocolException("Версии протокола различаются. Обновите оба приложения.");

    public sealed class ProtocolClient : IDisposable
    {
        private readonly string? _code;
        private readonly string _host;
        private readonly int _port;
        private readonly string _fingerprint;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private TcpClient? _socket;
        private SslStream? _stream;
        private ProtocolChannel? _channel;
        private ChannelReader<ProtocolMessage>? _responses;
        private bool _monitoring;
        private volatile StudentProgress? _progress;
        private SessionTicket? _ticket;

        public void SetProgress(StudentProgress progress) => _progress = progress;
        private string _status = "";

        public event Action<string>? StatusChanged;
        public event Action? SettingsChanged;

        public ProtocolClient(string host, int port, string fingerprint, string? code = null)
        {
            _code = code;
            _host = host;
            _port = port;
            _fingerprint = fingerprint;
        }

        public async Task<T> RequestAsync<T>(string type, object payload, string expected, CancellationToken token = default)
        {
            using var timeout = CancellationTokenSource.CreateLinkedTokenSource(_stop.Token, token);
            await _gate.WaitAsync(timeout.Token).ConfigureAwait(false);
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            try
            {
                if (_responses?.Completion.IsCompleted == true) Disconnect();
                if (_stream == null)
                {
                    _socket = new TcpClient();
                    await _socket.ConnectAsync(_host, _port, timeout.Token).ConfigureAwait(false);
                    _stream = await SecureChannel.ConnectAsync(_socket.GetStream(), _host, _fingerprint, timeout.Token).ConfigureAwait(false);
                    await AuthenticateAsync(_stream, timeout.Token).ConfigureAwait(false);
                    var responses = Channel.CreateBounded<ProtocolMessage>(1);
                    _responses = responses.Reader;
                    _channel = new ProtocolChannel(_stream, false);
                    _ = ReceiveAsync(_stream, _channel, responses.Writer);
                    if (type != ProtocolMessage.Ping && _progress is StudentProgress current)
                        await ExchangeAsync<bool>(ProtocolMessage.Ping, current, ProtocolMessage.Ping, timeout.Token).ConfigureAwait(false);
                    if (!_monitoring)
                    {
                        _monitoring = true;
                        _ = MonitorAsync();
                    }
                }
                if (type != ProtocolMessage.Ping)
                    timeout.CancelAfter(TransferBudget.RequestTimeout);
                T result = await ExchangeAsync<T>(type, payload, expected, timeout.Token).ConfigureAwait(false);
                SetStatus("");
                return result;
            }
            catch (ServerReplyException) when (type != ProtocolMessage.Hello && _monitoring && _responses != null)
            {
                throw;
            }
            catch
            {
                Disconnect();
                if (_monitoring) SetStatus("Связь прервана. Повторное подключение…");
                throw;
            }
            finally
            {
                if (_stop.IsCancellationRequested) Disconnect();
                _gate.Release();
            }
        }

        private async Task AuthenticateAsync(SslStream stream, CancellationToken token)
        {
            var hello = ProtocolMessage.Request(ProtocolMessage.Hello, _code == null ? true : LessonHandshake.Mode)
                with { Ticket = _ticket };
            await hello.SendAsync(stream, token).ConfigureAwait(false);
            var reply = await ProtocolMessage.ReadAsync(stream, token).ConfigureAwait(false);
            if (reply.Version != ProtocolMessage.CurrentVersion)
                throw new IncompatibleProtocolException();
            if (_ticket != null && reply.Type == ProtocolMessage.Resumed)
            {
                if (!reply.Response<bool>(hello, ProtocolMessage.Resumed))
                    throw new ProtocolException("Не удалось восстановить сеанс.");
                return;
            }

            if (_code != null)
            {
                if (reply.Response<string>(hello, "JOIN") != LessonHandshake.Mode)
                    throw new ProtocolException("Сервер не поддерживает вход по коду.");
                await LessonHandshake.VerifyAsync(stream, hello, _code, _fingerprint, false, token).ConfigureAwait(false);
                reply = await ProtocolMessage.ReadAsync(stream, token).ConfigureAwait(false);
            }
            if (!reply.Response<bool>(hello, ProtocolMessage.Hello))
                throw new ProtocolException("Вход не подтверждён.");
            _ticket = null;
        }

        private async Task ReceiveAsync(SslStream stream, ProtocolChannel channel, ChannelWriter<ProtocolMessage> responses)
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var message = await channel.ReadAsync(_stop.Token).ConfigureAwait(false);
                    if (message.Type == ProtocolMessage.SettingsChanged && message.Version == ProtocolMessage.CurrentVersion)
                    {
                        if (stream == _stream) SettingsChanged?.Invoke();
                        continue;
                    }
                    if (!responses.TryWrite(message))
                        throw new ProtocolException("Получен лишний ответ сервера.");
                }
            }
            catch (Exception ex)
            {
                responses.TryComplete(ex);
                if (stream == _stream) SetStatus("Связь прервана. Повторное подключение…");
            }
        }

        private async Task<T> ExchangeAsync<T>(string type, object payload, string expected, CancellationToken token)
        {
            ProtocolMessage request = ProtocolMessage.Request(type, payload);
            await _channel!.SendAsync(request, token).ConfigureAwait(false);
            ProtocolMessage reply;
            try
            {
                reply = await _responses!.ReadAsync(token).ConfigureAwait(false);
            }
            catch (ChannelClosedException ex)
            {
                throw new IOException("Сервер закрыл соединение.", ex);
            }
            var result = reply.Response<T>(request, expected);
            if (type == ProtocolMessage.Ping && payload is StudentProgress progress &&
                reply.Ticket is { } ticket && ticket.SessionId == progress.SessionId)
                _ticket = ticket;
            return result;
        }

        private void SetStatus(string status)
        {
            if (_status == status || _stop.IsCancellationRequested) return;
            _status = status;
            StatusChanged?.Invoke(status);
        }

        private async Task MonitorAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                try
                {
                    await Task.Delay(TimeSpan.FromSeconds(2), _stop.Token).ConfigureAwait(false);
                    await RequestAsync<bool>(ProtocolMessage.Ping, (object?)_progress ?? true, ProtocolMessage.Ping).ConfigureAwait(false);
                }
                catch (Exception) when (_stop.IsCancellationRequested)
                {
                    return;
                }
                catch (IncompatibleProtocolException ex)
                {
                    SetStatus(ex.Message);
                    return;
                }
                catch (CertificateMismatchException)
                {
                    SetStatus("Сертификат изменился. Подключение заблокировано.");
                    return;
                }
                catch (Exception)
                {
                    SetStatus("Связь прервана. Повторное подключение…");
                }
            }
        }

        private void Disconnect()
        {
            var stream = _stream;
            _stream = null;
            _channel = null;
            _responses = null;
            stream?.Dispose();
            _socket?.Dispose();
            _socket = null;
        }

        public void Dispose()
        {
            _stop.Cancel();
            if (_gate.Wait(0))
            {
                try { Disconnect(); }
                finally { _gate.Release(); }
            }
        }
    }
}
