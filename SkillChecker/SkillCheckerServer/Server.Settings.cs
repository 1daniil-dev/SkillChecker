using SkillChecker.Common.Models;

namespace SkillCheckerServer
{
    public partial class Server
    {
        public Dictionary<string, TestSettings> GetTestSettings() => Library.Settings();

        public void SaveTestSettings(string testName, DateTime? startTime, int timeMinutes, bool visible)
        {
            Library.UpdateSettings(testName, new TestSettings
            {
                StartTime = startTime,
                TimeMinutes = timeMinutes,
                Visible = visible
            });
            SettingsChanged?.Invoke();
        }

        public void RemoveTestSettings(string testName) => SaveTestSettings(testName, null, 0, true);

        public void ArchiveTest(string name)
        {
            lock (_stateLock)
            {
                Library.Remove(name);
                _access?.Remove(name);
            }
            SettingsChanged?.Invoke();
        }
    }
}
