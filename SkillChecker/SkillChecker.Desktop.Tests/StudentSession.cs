using Microsoft.EntityFrameworkCore;
using System.IO;
using System.Net;
using System.Net.Sockets;
using System.Security.Cryptography.X509Certificates;
using System.Runtime.CompilerServices;
using System.Text.Json;
using Microsoft.Data.Sqlite;
using SkillChecker.Common.Models;
using SkillChecker.Common.Protocol;
using SkillChecker.Services;
using SkillChecker.ViewModels;
using SkillCheckerServer;

namespace SkillChecker.Desktop.Tests
{
    internal sealed class StudentSession : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("SkillChecker-Student-").FullName;
        public const string TestName = "Проверка";
        private readonly X509Certificate2 _certificate = SecureChannel.CreateCertificate();
        public Server Server { get; private set; }
        public MainViewModel Student { get; }

        public StudentSession(MainViewModel? student = null)
        {
            Student = student ?? new MainViewModel();
            Student.StudentName = "Анна";
            Student.StudentGroup = "ИС";
            Server = new Server(0, _root, IPAddress.Loopback);
            try
            {

                var questions = new[]
                {
                    new Question { Text = "Один", Options = new() { "А", "Б" }, CorrectAnswerIndex = 1 },
                    new Question { Text = "Несколько", Type = QuestionTypes.Multiple,
                        Options = new() { "А", "Б", "В" }, CorrectAnswerIndices = new() { 0, 2 } },
                    new Question { Text = "Столица Италии", Type = QuestionTypes.Text,
                        AcceptableAnswers = new() { "Рим", "Roma" } }
                };
                Server.InitializeStorage();
                Server.Library.Save(TestName, questions.ToList());
                Server.Start(new X509Certificate2(_certificate));
            }
            catch
            {
                Dispose();
                throw;
            }
        }

        // Задаём сертификат локального сервера без записи в профиль пользователя.
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_clientService")]
        private static extern ref ClientService Service(MainViewModel student);

        [UnsafeAccessor(UnsafeAccessorKind.Method, Name = "OpenAsync")]
        private static extern Task<List<TestListing>> OpenAsync(ClientService service,
            string host, int port, string fingerprint, string? code);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_client")]
        private static extern ref ProtocolClient? Client(ClientService service);

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_socket")]
        private static extern ref TcpClient? Socket(ProtocolClient client);

        // Имитируем уже запущенный поиск, чтобы перезапуск не отправлял UDP в локальную сеть.
        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_search")]
        private static extern ref CancellationTokenSource? Search(MainViewModel student);

        public void WithoutDiscovery(Action action)
        {
            using var search = new CancellationTokenSource();
            Search(Student) = search;
            try { action(); }
            finally { Search(Student) = null; }
        }

        public async Task RestartWithoutDiscoveryAsync()
        {
            using var search = new CancellationTokenSource();
            Search(Student) = search;
            try
            {
                ExitDialog.Check(() => Student.RestartCommand.Execute(null), true, "Начать заново");
                await UntilAsync(() => !Student.Busy && Student.AppState == AppState.Auth);
            }
            finally { Search(Student) = null; }
        }

        public void BreakConnection() => Socket(Client(Service(Student))!)!.Dispose();

        public void RotateLessonCode()
        {
            string? previous = Server.Lesson.Code;
            Server.Lesson.SetRequired(false);
            do
            {
                Server.Lesson.SetRequired(true);
            } while (Server.Lesson.Code == previous);
        }

        [UnsafeAccessor(UnsafeAccessorKind.Field, Name = "_port")]
        private static extern ref int Port(ProtocolClient client);

        public void ResumeListener()
        {
            // ОС может назначить новый порт. Сервер и начатая попытка остаются прежними.
            Server.Start(new X509Certificate2(_certificate));
            Port(Client(Service(Student))!) = Server.Port;
        }

        public void RestartWithoutCode(int port)
        {
            Server = new Server(port, _root, IPAddress.Loopback);
            Server.InitializeStorage();
            Server.Lesson.SetRequired(false);
            Server.Start(new X509Certificate2(_certificate));
        }

        public async Task ConnectAsync()
        {
            var service = Service(Student);
            await OpenAsync(service, "127.0.0.1", Server.Port, Server.CertificateFingerprint, Server.Lesson.Code);
            await service.RegisterAsync(new StudentProgress(Guid.NewGuid(), Student.StudentName, Student.StudentGroup));
            Student.IsConnected = true;
            Student.RefreshCommand.Execute(null);
            await UntilAsync(() => !Student.Busy);
            Assert.Empty(Student.StatusMessage);
        }

        public async Task StartAsync()
        {
            await ConnectAsync();
            var card = Assert.Single(Student.TestCards);
            Student.SelectTestCardCommand.Execute(card.Name);
            await UntilAsync(() => !Student.Busy);
            Assert.Equal(AppState.Testing, Student.AppState);
        }

        public async Task UntilAsync(Func<bool> condition)
        {
            using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            while (!condition())
            {
                if (timeout.IsCancellationRequested)
                    throw new TimeoutException($"Состояние {Student.AppState}. {Student.StatusMessage} {Student.ConnectionNotice}");
                await Task.Delay(20);
            }
        }

        public void BlockWrites(bool blocked)
        {
            using var db = new SkillChecker.Data.StorageContext(Server.DbPath);
            if (blocked) db.Database.ExecuteSqlRaw("CREATE TRIGGER fail BEFORE INSERT ON Results BEGIN SELECT RAISE(ABORT, 'fail'); END");
            else db.Database.ExecuteSqlRaw("DROP TRIGGER fail");
        }

        public void Dispose()
        {
            Student.Close();
            Server.Stop();
            _certificate.Dispose();
            SkillChecker.Data.StorageBootstrap.Release(Server.DbPath);
            Directory.Delete(_root, true);
        }
    }
}
