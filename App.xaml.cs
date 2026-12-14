using System.Windows;

namespace Clipper98;

public partial class App : System.Windows.Application
{
    protected override async void OnStartup(StartupEventArgs e)
    {
        if (CliProgram.IsCliMode(e.Args))
        {
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            var exitCode = await CliProgram.RunAsync(e.Args);
            Environment.ExitCode = exitCode;
            Shutdown(exitCode);
            return;
        }

        CliProgram.DetachConsole();
        base.OnStartup(e);
        var window = new MainWindow();
        MainWindow = window;
        window.Show();
    }
}
