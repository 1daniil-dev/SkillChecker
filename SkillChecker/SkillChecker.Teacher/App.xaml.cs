using System.Windows;

namespace SkillChecker.Teacher
{
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            Desktop.Theme.Restore();
            base.OnStartup(e);
        }
    }
}
