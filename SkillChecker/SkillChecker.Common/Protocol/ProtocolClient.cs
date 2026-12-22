using System.Net.Security;
using System.Net.Sockets;
using System.Threading.Channels;

namespace SkillChecker.Common.Protocol
{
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
        private ChannelReader<ProtocolMessage>? _responses;
        private bool _monitoring;
        private volatile StudentProgress? _progress;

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
            timeout.CancelAfter(TimeSpan.FromSeconds(15));
            await _gate.WaitAsync(timeout.Token).ConfigureAwait(false);
            try
            {
                if (_responses?.Completion.IsCompleted == true) Disconnect();
                if (_stream == null)
                {
                    _socket = new TcpClient();
                    await _socket.ConnectAsync(_host, _port, timeout.Token).ConfigureAwait(false);
                    _stream = await SecureChannel.ConnectAsync(_socket.GetStream(), _host, _fingerprint, timeout.Token).ConfigureAwait(false);
                    if (_code != null)
                    {
                        var hello = ProtocolMessage.Request(ProtocolMessage.Hello, LessonHandshake.Mode);
                        await hello.SendAsync(_stream, timeout.Token).ConfigureAwait(false);
                        var challenge = await ProtocolMessage.ReadAsync(_stream, timeout.Token).ConfigureAwait(false);
                        if (challenge.Response<string>(hello, "JOIN") != LessonHandshake.Mode)
                            throw new ProtocolException("Сервер не поддерживает вход по коду.");
                        await LessonHandshake.VerifyAsync(_stream, hello, _code, _fingerprint, false, timeout.Token).ConfigureAwait(false);
                        var accepted = await ProtocolMessage.ReadAsync(_stream, timeout.Token).ConfigureAwait(false);
                        if (!accepted.Response<bool>(hello, ProtocolMessage.Hello))
                            throw new ProtocolException("Вход не подтверждён.");
                    }
                    var responses = Channel.CreateBounded<ProtocolMessage>(1);
                    _responses = responses.Reader;
                    _ = ReceiveAsync(_stream, responses.Writer);
                    if (_code == null)
                        await ExchangeAsync<bool>(ProtocolMessage.Hello, true, ProtocolMessage.Hello, timeout.Token).ConfigureAwait(false);
                    if (type != ProtocolMessage.Ping && _progress is StudentProgress current)
                        await ExchangeAsync<bool>(ProtocolMessage.Ping, current, ProtocolMessage.Ping, timeout.Token).ConfigureAwait(false);
                    if (!_monitoring)
                    {
                        _monitoring = true;
                        _ = MonitorAsync();
                    }
                }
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

        private async Task ReceiveAsync(SslStream stream, ChannelWriter<ProtocolMessage> responses)
        {
            try
            {
                while (!_stop.IsCancellationRequested)
                {
                    var message = await ProtocolMessage.ReadAsync(stream, _stop.Token).ConfigureAwait(false);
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
            await request.SendAsync(_stream!, token).ConfigureAwait(false);
            ProtocolMessage reply;
            try
            {
                reply = await _responses!.ReadAsync(token).ConfigureAwait(false);
            }
            catch (ChannelClosedException ex)
            {
                throw new IOException("Сервер закрыл соединение.", ex);
            }
            return reply.Response<T>(request, expected);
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
