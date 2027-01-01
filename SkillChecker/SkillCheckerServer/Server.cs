using SkillChecker.Data;
using System.Net;
using System.Net.Security;
using System.Net.Sockets;
using System.Threading.Channels;
using System.Security.Cryptography.X509Certificates;
using System.Text.Json;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using System.Diagnostics;

namespace SkillCheckerServer
{
    public partial class Server
    {
        public LiveMonitor Monitor { get; } = new();
        public LessonAccess Lesson { get; } = new();
        private event Action? SettingsChanged;
        private readonly TcpListener _listener;
        private CancellationTokenSource? _shutdown;
        private readonly SemaphoreSlim _connections = new SemaphoreSlim(128);
        public string CertificateFingerprint { get; private set; } = "";
        public int Port => ((IPEndPoint)_listener.LocalEndpoint).Port;
        public SqliteLibrary Library { get; }
        public WorkStore Works { get; }
        public RunStore Runs { get; }
        public string DbPath { get; }
        private readonly System.Collections.Concurrent.ConcurrentDictionary<long, Guid> _incoming = new();

        private readonly SemaphoreSlim _deliveries = new(4, 4);
        private readonly object _stateLock = new object();

        public event Action<TestResult, Guid>? ResultSubmitted;

        public Server(int port, string? storageRoot = null, IPAddress? address = null)
        {
            _listener = new TcpListener(address ?? IPAddress.Any, port);

            string root = storageRoot ?? AppDomain.CurrentDomain.BaseDirectory;
            DbPath = Path.Combine(root, "Data", StorageBootstrap.FileName);
            Library = new SqliteLibrary(DbPath);
            Works = new WorkStore(DbPath);
            Runs = new RunStore(DbPath);
        }

        public void InitializeStorage() => StorageBootstrap.Initialize(DbPath);

        public void Start()
        {
            Start(TeacherCertificate.Load());
        }

        public void Start(X509Certificate2 certificate)
        {
            if (_shutdown != null) throw new InvalidOperationException("Сервер уже запущен.");
            try
            {
                _listener.Start();
                _shutdown = new CancellationTokenSource();
                CertificateFingerprint = SecureChannel.Fingerprint(certificate);
                _ = AcceptClientsAsync(certificate, _shutdown.Token);
                _ = CleanupAttemptsAsync(_shutdown.Token);
                Log("Сервер запущен на порту " + Port);
            }
            catch
            {
                certificate.Dispose();
                throw;
            }
        }

        private sealed class Delivery(SemaphoreSlim queue) : IDisposable
        {
            public void Dispose() => queue.Release();
        }

        private async Task<Delivery> ReserveDeliveryAsync(CancellationToken token)
        {
            if (!await _deliveries.WaitAsync(TimeSpan.FromSeconds(8), token).ConfigureAwait(false))
                throw new TimeoutException("Очередь выдачи занята.");
            return new Delivery(_deliveries);
        }

        public void Stop()
        {
            _shutdown?.Cancel();
            _listener.Stop();
            _shutdown = null;
        }

        private async Task AcceptClientsAsync(X509Certificate2 certificate, CancellationToken token)
        {
            var active = new List<Task>();
            try
            {
                while (!token.IsCancellationRequested)
                {
                    TcpClient client = await _listener.AcceptTcpClientAsync(token).ConfigureAwait(false);
                    if (!_connections.Wait(0))
                    {
                        client.Dispose();
                        continue;
                    }
                    active.RemoveAll(task => task.IsCompleted);
                    active.Add(HandleClientAsync(client, certificate, token));
                }
            }
            catch (Exception ex) when (ex is SocketException || ex is OperationCanceledException || ex is ObjectDisposedException)
            {
                if (!token.IsCancellationRequested) Log("Ошибка приёма соединений: " + ex.Message);
            }
            finally
            {
                await Task.WhenAll(active).ConfigureAwait(false);
                certificate.Dispose();
            }
        }

        private async Task HandleClientAsync(TcpClient client, X509Certificate2 certificate, CancellationToken token)
        {
            long connection = Monitor.NewConnection();
            Guid session = Guid.Empty;
            var changes = Channel.CreateBounded<bool>(1);
            void Notify() => changes.Writer.TryWrite(true);
            try
            {
                using var tls = new SslStream(client.GetStream());
                using var timeout = CancellationTokenSource.CreateLinkedTokenSource(token);
                timeout.CancelAfter(TimeSpan.FromSeconds(10));
                await tls.AuthenticateAsServerAsync(new SslServerAuthenticationOptions
                {
                    ServerCertificate = certificate,
                    AllowTlsResume = false
                }, timeout.Token).ConfigureAwait(false);
                bool ready = false;
                var channel = new ProtocolChannel(tls, true)
                {
                    CanSubmit = () => Monitor.Find(connection, session) != null,
                    OnActivity = () => Monitor.Touch(connection, session),
                    OnSubmission = () => _incoming[connection] = session
                };

                Task Send(ProtocolMessage message) => ready
                    ? channel.SendAsync(message, timeout.Token) : message.SendAsync(tls, timeout.Token);
                Task<bool> changed = changes.Reader.WaitToReadAsync(token).AsTask();
                while (!token.IsCancellationRequested)
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(ready ? 90 : 10));
                    var read = ready ? channel.ReadAsync(timeout.Token)
                        : ProtocolMessage.ReadAsync(tls, timeout.Token);
                    while (ready && await Task.WhenAny(read, changed).ConfigureAwait(false) == changed)
                    {
                        await changed.ConfigureAwait(false);
                        changes.Reader.TryRead(out _);
                        await Send(ProtocolMessage.Request(ProtocolMessage.SettingsChanged, true)).ConfigureAwait(false);
                        changed = changes.Reader.WaitToReadAsync(token).AsTask();
                    }
                    var request = await read.ConfigureAwait(false);
                    timeout.CancelAfter(TimeSpan.FromSeconds(ready ? 90 : 15));
                    if (request.Version != ProtocolMessage.CurrentVersion || (!ready && request.Type != ProtocolMessage.Hello))
                    {
                        await request.Error("Обновите клиент SkillChecker до протокола v3.").SendAsync(tls, timeout.Token).ConfigureAwait(false);
                        return;
                    }
                    if (!ready)
                    {
                        if (request.Ticket is { } ticket && Monitor.TryResume(connection, ticket))
                            session = ticket.SessionId;
                        else if (!await Lesson.AcceptAsync(tls, request,
                            ((IPEndPoint)client.Client.RemoteEndPoint!).Address, CertificateFingerprint, timeout.Token).ConfigureAwait(false))
                            return;
                    }
                    // Ограничиваем и подготовку JSON до записи в сеть, не задерживая приём работ.
                    using var delivery = request.Type is Commands.GetTest or Commands.GetReview or Commands.GetTests
                        ? await ReserveDeliveryAsync(timeout.Token).ConfigureAwait(false) : null;
                    ProtocolMessage response;
                    try
                    {
                        if (!ready && session != Guid.Empty)
                            response = request.Reply(ProtocolMessage.Resumed, true);
                        else if (request.Type == ProtocolMessage.Ping && request.Payload.ValueKind == JsonValueKind.Object)
                        {
                            var progress = request.Body<StudentProgress>();
                            // Новый вход не должен возобновлять работу уже истёкшего сеанса.
                            if (session == Guid.Empty)
                                RemoveExpiredAttempts(DateTimeOffset.UtcNow, Environment.TickCount64);
                            if ((session != Guid.Empty && session != progress.SessionId) ||
                                !Monitor.Update(connection, progress, out var issued))
                            {
                                await Send(request.Error("Некорректные данные мониторинга.")).ConfigureAwait(false);
                                return;
                            }
                            session = progress.SessionId;
                            response = request.Reply(ProtocolMessage.Ping, true) with { Ticket = issued };
                        }
                        else
                            response = ProcessCommand(request, connection, session, channel.ReceivedAt);
                    }
                    catch (JsonException)
                    {
                        response = request.Error("Некорректные данные запроса.");
                    }
                    catch (Exception ex)
                    {
                        Log("Ошибка обработки запроса: " + ex.Message);
                        response = request.Error("Сервер не смог обработать запрос.");
                    }
                    finally
                    {
                        _incoming.TryRemove(connection, out _);
                    }
                    await Send(response).ConfigureAwait(false);
                    if (!ready) SettingsChanged += Notify;
                    ready = true;
                }
            }
            catch (Exception ex)
            {
                if (!token.IsCancellationRequested && ex is not EndOfStreamException)
                    Log("Соединение закрыто: " + ex.Message);
            }
            finally
            {
                _incoming.TryRemove(connection, out _);
                if (session != Guid.Empty) Monitor.Disconnect(connection, session);
                SettingsChanged -= Notify;
                changes.Writer.TryComplete();
                client.Dispose();
                _connections.Release();
            }
        }

        private void Log(string message)
        {
            Trace.WriteLine("[" + DateTime.Now.ToString("HH:mm:ss") + "] " + message);
        }
    }
}
