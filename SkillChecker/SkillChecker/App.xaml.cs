using System.Windows;

namespace SkillChecker
{
    /// <summary>
    /// Interaction logic for App.xaml
    /// </summary>
    public partial class App : Application
    {
        protected override void OnStartup(StartupEventArgs e)
        {
            Desktop.Theme.Restore();
            base.OnStartup(e);
        }
    }
}
