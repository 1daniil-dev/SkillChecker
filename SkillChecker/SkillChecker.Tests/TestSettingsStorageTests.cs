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
            Directory.CreateDirectory(_server.TestsFolderPath);
        }

        private string SettingsPath => Path.Combine(_server.TestsFolderPath, "test_settings.json");

        private Server Reopen() => new Server(0, _root, IPAddress.Loopback);

        [Theory]
        [InlineData(-1)]
        [InlineData(1441)]
        [InlineData(int.MaxValue)]
        public void InvalidDurationPreservesPreviousSettings(int minutes)
        {
            _server.SaveTestSettings(Name, _start, 45, false);
            byte[] original = File.ReadAllBytes(SettingsPath);
            Assert.Throws<ArgumentOutOfRangeException>(() => _server.SaveTestSettings(Name, null, minutes, true));
            Assert.Equal(original, File.ReadAllBytes(SettingsPath));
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
        public void RemovingSettingsIsIdempotentAndPreservesQuestionFile()
        {
            var path = Path.Combine(_server.TestsFolderPath, Name + ".json");
            File.WriteAllText(path, "[]");
            _server.SaveTestSettings(Name, _start, 20, true);
            _server.SaveTestSettings("История", null, 30, false);
            _server.RemoveTestSettings(Name);
            _server.RemoveTestSettings(Name);

            var remaining = Assert.Single(Reopen().GetTestSettings());
            Assert.Equal("История", remaining.Key);
            Assert.False(remaining.Value.Visible);
            Assert.Equal("[]", File.ReadAllText(path));
        }

        [Fact]
        public void LegacyScheduleSurvivesSavingAnotherTest()
        {
            File.WriteAllText(SettingsPath, """{"Сети и протоколы":"2030-10-25T14:35:00"}""");
            var original = _server.GetTestSettings()[Name];
            Assert.Equal(_start, original.StartTime);
            Assert.Equal(0, original.TimeMinutes);
            Assert.True(original.Visible);

            _server.SaveTestSettings("История", null, 10, true);
            Assert.Equal(_start, Reopen().GetTestSettings()[Name].StartTime);
        }

        [Fact]
        public void InvalidJsonDoesNotDiscardLastLoadedSettings()
        {
            _server.SaveTestSettings(Name, _start, 20, false);
            File.WriteAllText(SettingsPath, "{");
            var previous = _server.GetTestSettings()[Name];
            Assert.Equal(20, previous.TimeMinutes);
            Assert.False(previous.Visible);
            Assert.Equal("{", File.ReadAllText(SettingsPath));

            File.WriteAllText(SettingsPath, """{"Сети и протоколы":{"TimeMinutes":10}}""");
            var corrected = _server.GetTestSettings()[Name];
            Assert.Equal(10, corrected.TimeMinutes);
            Assert.True(corrected.Visible);
            Assert.Null(corrected.StartTime);
        }

        public void Dispose() => Directory.Delete(_root, true);
    }
}
