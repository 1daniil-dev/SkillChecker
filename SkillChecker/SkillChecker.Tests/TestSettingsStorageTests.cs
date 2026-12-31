using System.Net;
using SkillCheckerServer;

namespace SkillChecker.Tests
{
    public sealed class TestSettingsStorageTests : IDisposable
    {
        private readonly string _root = Directory.CreateTempSubdirectory("SkillChecker-Settings-").FullName;
        private readonly Server _server;
        private readonly DateTime _start = new DateTime(2030, 10, 25, 14, 35, 0, DateTimeKind.Local);
        private const string Name = "Сети и протоколы";

        public TestSettingsStorageTests()
        {
            _server = new Server(0, _root, IPAddress.Loopback);
            _server.InitializeStorage();
            _server.Library.Save(Name, [new SkillChecker.Common.Models.Question { Text = "А", Options = ["1", "2"], CorrectAnswerIndex = 0 }]);
        }


        private Server Reopen() => new Server(0, _root, IPAddress.Loopback);

        [Theory]
        [InlineData(-1)]
        [InlineData(1441)]
        [InlineData(int.MaxValue)]
        public void InvalidDurationPreservesPreviousSettings(int minutes)
        {
            _server.SaveTestSettings(Name, _start, 45, false);
            Assert.Throws<ArgumentOutOfRangeException>(() => _server.SaveTestSettings(Name, null, minutes, true));
            Assert.Equal(45, _server.GetTestSettings()[Name].TimeMinutes);
            Assert.False(Reopen().GetTestSettings()[Name].Visible);
        }

        [Theory]
        [InlineData(true, 0)]
        [InlineData(true, 1)]
        [InlineData(true, 1440)]
        [InlineData(false, 45)]
        public void NewServerReadsSavedScheduleDurationAndVisibility(bool visible, int minutes)
        {
            _server.SaveTestSettings(Name, _start, minutes, visible);
            var settings = Reopen().GetTestSettings()[Name];
            Assert.Equal(_start, settings.StartTime);
            Assert.Equal(minutes, settings.TimeMinutes);
            Assert.Equal(visible, settings.Visible);
        }

        [Fact]
        public void ChangingOneTestDoesNotResetOtherSchedules()
        {
            _server.SaveTestSettings(Name, _start, 45, false);
            _server.Library.Copy(Name, "История");
            _server.SaveTestSettings("История", _start.AddHours(1), 15, true);
            _server.SaveTestSettings(Name, null, 0, true);

            var settings = Reopen().GetTestSettings();
            Assert.Equal(2, settings.Count);
            Assert.Null(settings[Name].StartTime);
            Assert.True(settings[Name].Visible);
            Assert.Equal(0, settings[Name].TimeMinutes);
            Assert.Equal(_start.AddHours(1), settings["История"].StartTime);
            Assert.Equal(15, settings["История"].TimeMinutes);
        }

        [Fact]
        public void ResettingSettingsIsIdempotentAndPreservesQuestions()
        {
            _server.SaveTestSettings(Name, _start, 20, false);
            _server.RemoveTestSettings(Name);
            _server.RemoveTestSettings(Name);
            var settings = Reopen().GetTestSettings()[Name];
            Assert.Equal(0, settings.TimeMinutes);
            Assert.True(settings.Visible);
            Assert.Null(settings.StartTime);
            Assert.Single(_server.Library.Read(Name));
        }

        [Theory]
        [InlineData("{")]
        [InlineData("""{"Сети и протоколы":"2030-10-25T14:35:00"}""")]
        public void LegacyFileDoesNotChangeStoredSettings(string json)
        {
            var folder = Directory.CreateDirectory(Path.Combine(_root, "Tests"));
            string settings = Path.Combine(folder.FullName, "test_settings.json");
            File.WriteAllText(settings, json);
            _server.SaveTestSettings(Name, _start, 20, false);
            var reopened = Reopen();
            reopened.InitializeStorage();
            Assert.Equal(20, reopened.GetTestSettings()[Name].TimeMinutes);
            Assert.Equal(json, File.ReadAllText(settings));
        }

        public void Dispose()
        {
            SkillChecker.Data.StorageBootstrap.Release(_server.DbPath);
            Directory.Delete(_root, true);
        }
    }
}
