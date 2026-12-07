using System.Threading;
using System.Windows;
using NotchBot.App.Windows;

namespace NotchBot.App;

public partial class App : Application
{
    private Mutex? _singleInstanceMutex;
    private NotchWindow? _notchWindow;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        _singleInstanceMutex = new Mutex(true, "Global\\NotchBot_SingleInstance_Mutex", out bool isNew);
        if (!isNew)
        {
            Shutdown();
            return;
        }

        _notchWindow = new NotchWindow();
        MainWindow = _notchWindow;
        _notchWindow.Show();
    }

    protected override void OnExit(ExitEventArgs e)
    {
        try { _notchWindow?.CleanupOnExit(); } catch { }
        try { _singleInstanceMutex?.ReleaseMutex(); _singleInstanceMutex?.Dispose(); } catch { }
        base.OnExit(e);
    }
}
