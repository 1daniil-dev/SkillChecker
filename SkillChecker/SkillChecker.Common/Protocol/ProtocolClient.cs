using System.Net.Security;
using System.Net.Sockets;

namespace SkillChecker.Common.Protocol
{
    public sealed class ProtocolClient : IDisposable
    {
        private readonly string _host;
        private readonly int _port;
        private readonly string _fingerprint;
        private readonly SemaphoreSlim _gate = new SemaphoreSlim(1, 1);
        private readonly CancellationTokenSource _stop = new CancellationTokenSource();
        private TcpClient? _socket;
        private SslStream? _stream;
        private bool _monitoring;
        private string _status = "";

        public event Action<string>? StatusChanged;

        public ProtocolClient(string host, int port, string fingerprint)
        {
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
                if (_stream == null)
                {
                    _socket = new TcpClient();
                    await _socket.ConnectAsync(_host, _port, timeout.Token).ConfigureAwait(false);
                    _stream = await SecureChannel.ConnectAsync(_socket.GetStream(), _host, _fingerprint, timeout.Token).ConfigureAwait(false);
                    await ExchangeAsync<bool>(ProtocolMessage.Hello, true, ProtocolMessage.Hello, timeout.Token).ConfigureAwait(false);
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
            catch (ServerReplyException) when (type != ProtocolMessage.Hello && _monitoring)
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

        private async Task<T> ExchangeAsync<T>(string type, object payload, string expected, CancellationToken token)
        {
            ProtocolMessage request = ProtocolMessage.Request(type, payload);
            await request.SendAsync(_stream!, token).ConfigureAwait(false);
            ProtocolMessage reply = await ProtocolMessage.ReadAsync(_stream!, token).ConfigureAwait(false);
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
                    await Task.Delay(TimeSpan.FromSeconds(5), _stop.Token).ConfigureAwait(false);
                    await RequestAsync<bool>(ProtocolMessage.Ping, true, ProtocolMessage.Ping).ConfigureAwait(false);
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
            _stream?.Dispose();
            _socket?.Dispose();
            _stream = null;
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
