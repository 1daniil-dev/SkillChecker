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
        private Dictionary<string, List<Question>> _tests;
        private Dictionary<string, TestSettings> _testSettings;
        private string _testsFolder;
        private string _settingsFile;
        private string _dbPath;
        private readonly object _stateLock = new object();

        public event Action<TestResult, string>? ResultSubmitted;

        public string TestsFolderPath { get => _testsFolder; }
        public string ResultsFolderPath { get => Path.Combine(Path.GetDirectoryName(_testsFolder) ?? "", "Results"); }
        public string DbPath { get => _dbPath; }

        public Server(int port, string? storageRoot = null, IPAddress? address = null)
        {
            _listener = new TcpListener(address ?? IPAddress.Any, port);

            _tests = new Dictionary<string, List<Question>>();
            _testSettings = new Dictionary<string, TestSettings>();
            if (storageRoot != null)
            {
                _testsFolder = Path.Combine(storageRoot, "Tests");
                _settingsFile = Path.Combine(_testsFolder, "test_settings.json");
                _dbPath = Path.Combine(storageRoot, "Data", "skillchecker.db");
                return;
            }
            _testsFolder = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Tests");
            string solutionDir = Path.GetFullPath(Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "..", "..", "..", ".."));
            string sourceTestsFolder = Path.Combine(solutionDir, "SkillCheckerServer", "Tests");
            if (Directory.Exists(sourceTestsFolder))
            {
                _testsFolder = sourceTestsFolder;
            }
            _settingsFile = Path.Combine(_testsFolder, "test_settings.json");
            _dbPath = Path.Combine(AppDomain.CurrentDomain.BaseDirectory, "Data", "skillchecker.db");
            if (Directory.Exists(sourceTestsFolder))
            {
                _dbPath = Path.Combine(solutionDir, "SkillCheckerServer", "Data", "skillchecker.db");
            }
        }

        public void InitializeStorage()
        {
            Directory.CreateDirectory(_testsFolder);
            LoadAllTests();
            LoadSettings();
            InitializeDatabase();
        }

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
                Task<bool> changed = changes.Reader.WaitToReadAsync(token).AsTask();
                while (!token.IsCancellationRequested)
                {
                    timeout.CancelAfter(TimeSpan.FromSeconds(ready ? 35 : 10));
                    Task<ProtocolMessage> read = ProtocolMessage.ReadAsync(tls, timeout.Token);
                    while (ready && await Task.WhenAny(read, changed).ConfigureAwait(false) == changed)
                    {
                        await changed.ConfigureAwait(false);
                        changes.Reader.TryRead(out _);
                        await ProtocolMessage.Request(ProtocolMessage.SettingsChanged, true).SendAsync(tls, timeout.Token).ConfigureAwait(false);
                        changed = changes.Reader.WaitToReadAsync(token).AsTask();
                    }
                    var request = await read.ConfigureAwait(false);
                    timeout.CancelAfter(TimeSpan.FromSeconds(15));
                    if (request.Version != ProtocolMessage.CurrentVersion || (!ready && request.Type != ProtocolMessage.Hello))
                    {
                        await request.Error("Обновите клиент SkillChecker до протокола v2.").SendAsync(tls, timeout.Token).ConfigureAwait(false);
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
                                await request.Error("Некорректные данные мониторинга.").SendAsync(tls, timeout.Token).ConfigureAwait(false);
                                return;
                            }
                            session = progress.SessionId;
                            response = request.Reply(ProtocolMessage.Ping, true) with { Ticket = issued };
                        }
                        else
                            response = ProcessCommand(request, connection, session);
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
                    await response.SendAsync(tls, timeout.Token).ConfigureAwait(false);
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
