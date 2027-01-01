using System.Windows;

namespace AeroBeta;
public partial class App : Application
{
    internal static string DataDirectory => Environment.GetEnvironmentVariable("AERO_HOME") ?? Path.Combine(AppContext.BaseDirectory,"data");
    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        if(e.Args.Length>=2 && e.Args[0]=="--self-test") {
            int code=SelfTest.Run(e.Args[1]); GpuBridge.Shutdown(); Shutdown(code); return;
        }
        ShutdownMode=ShutdownMode.OnExplicitShutdown;
        var window=new MainWindow();
        MainWindow=window;
        window.Show();
    }
    protected override void OnExit(ExitEventArgs e) { GpuBridge.Shutdown(); base.OnExit(e); }
}