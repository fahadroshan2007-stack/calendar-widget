using System.IO;
using System.Windows;
using System.Windows.Threading;

namespace CalendarWidget;

public partial class App : Application
{
    Mutex? _single;
    bool _quitting, _windowed;
    readonly DispatcherTimer _retry = new() { Interval = TimeSpan.FromSeconds(1) };

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);
        _windowed = e.Args.Contains("--window"); // an ordinary window, for testing
        _single = new Mutex(true, "CalendarWidget.SingleInstance", out var first);
        if (!first) { Shutdown(); return; }
        // The widget belongs to the desktop window. At sign-in that may not exist yet, and if
        // Explorer restarts Windows destroys the widget with it, so keep trying until it is back.
        _retry.Tick += (_, _) => TryOpen();
        TryOpen();
    }

    void TryOpen()
    {
        var desktop = _windowed ? 0 : Native.GetShellWindow();
        if (desktop == 0 && !_windowed) { _retry.Start(); return; }
        _retry.Stop();
        var w = new MainWindow(desktop, new Store(Path.Combine(AppContext.BaseDirectory, "data")));
        w.Closed += (_, _) => { if (_windowed) Quit(); else if (!_quitting) _retry.Start(); };
        w.Show();
    }

    public void Quit() { _quitting = true; Shutdown(); }
}
