using System.IO;
using System.Windows;

namespace Wukong.Desktop;

public partial class DesktopApp : Application
{
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        new Dashboard(Path.Combine(AppContext.BaseDirectory, "results")).Show();
    }
}
