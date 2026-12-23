using System.Diagnostics;
using System.IO;
using System.Net.NetworkInformation;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Threading;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;
using Microsoft.Win32;

namespace CalendarWidget;

public partial class MainWindow : Window
{
    readonly Store _store;
    readonly State _s;
    readonly nint _desktop;
    readonly DispatcherTimer _saveSoon = new() { Interval = TimeSpan.FromMilliseconds(400) };
    readonly DispatcherTimer _clock = new() { Interval = TimeSpan.FromSeconds(20) };
    readonly DispatcherTimer _reloadSoon = new() { Interval = TimeSpan.FromSeconds(4) };
    readonly DispatcherTimer _retry = new() { Interval = TimeSpan.FromSeconds(30) };
    CoreWebView2Environment? _env;
    SignInWindow? _signIn;
    Action _noticeAction = () => { };
    DateTime _date = DateTime.Today, _today = DateTime.Today;
    nint _handle;
    bool _closed;
    int _edge; // the edge being dragged, or 0
    Native.POINT _grab;
    Native.RECT _before;

    internal WebView2? Web { get; private set; }
    internal State Current => _s;
    internal DateTime Date => _date;

    internal MainWindow(nint desktop, Store store)
    {
        _store = store; _s = store.Load(); _desktop = desktop;
        InitializeComponent();
        // Owned by the desktop window: stays above the wallpaper and icons, and survives Win+D.
        if (desktop != 0) new WindowInteropHelper(this).Owner = desktop; else ShowInTaskbar = true;
        MinWidth = State.MinWidth; MinHeight = State.MinHeight;
        Width = _s.Width; Height = _s.Height;
        Place();
        Lock.IsChecked = _s.Locked;
        Trans.Value = _s.Transparency;
        ApplyTransparency(); ApplyLock(); ShowHeading();

        _saveSoon.Tick += (_, _) => { if (_store.Save(_s)) _saveSoon.Stop(); }; // keeps trying while the file is locked
        _clock.Tick += (_, _) => CheckDay(DateTime.Today);
        _reloadSoon.Tick += (_, _) => { _reloadSoon.Stop(); Go(); };
        _retry.Tick += (_, _) => { _retry.Stop(); Go(); };
        _clock.Start();
        SystemEvents.DisplaySettingsChanged += Display_Changed;
        SystemEvents.PowerModeChanged += Power_Changed;
        NetworkChange.NetworkAvailabilityChanged += Network_Changed;
        Loaded += async (_, _) => await StartBrowser();
        Closed += (_, _) =>
        {
            _closed = true;
            SystemEvents.DisplaySettingsChanged -= Display_Changed;
            SystemEvents.PowerModeChanged -= Power_Changed;
            NetworkChange.NetworkAvailabilityChanged -= Network_Changed;
            foreach (var t in new[] { _saveSoon, _clock, _reloadSoon, _retry }) t.Stop();
            _store.Save(_s);
            _signIn?.Close();
            Web?.Dispose();
        };
    }

    // ---- window
    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        _handle = new WindowInteropHelper(this).Handle;
        HwndSource.FromHwnd(_handle)!.AddHook(Hook);
        var style = Native.GetWindowLongPtr(_handle, Native.GWL_EXSTYLE) | Native.WS_EX_LAYERED;
        if (_desktop != 0) style |= Native.WS_EX_TOOLWINDOW;
        Native.SetWindowLongPtr(_handle, Native.GWL_EXSTYLE, style);
        int round = 2; Native.DwmSetWindowAttribute(_handle, 33, ref round, 4);
        ApplyTransparency();
    }

    nint Hook(nint h, int msg, nint w, nint l, ref bool handled)
    {
        switch (msg)
        {
            // WPF removes the layered style from its windows, which would stop the fading. Put it back.
            case Native.WM_STYLECHANGING when (int)w == Native.GWL_EXSTYLE:
                var st = Marshal.PtrToStructure<Native.STYLESTRUCT>(l);
                st.New |= Native.WS_EX_LAYERED;
                Marshal.StructureToPtr(st, l, false);
                handled = true;
                break;
            // Clicking a window normally raises it. Rewrite every such request to "bottom".
            case Native.WM_WINDOWPOSCHANGING when _desktop != 0:
                var p = Marshal.PtrToStructure<Native.WINDOWPOS>(l);
                if ((p.flags & Native.SWP_NOZORDER) == 0) { p.after = Native.HWND_BOTTOM; Marshal.StructureToPtr(p, l, false); }
                break;
            case Native.WM_NCHITTEST when !_s.Locked:
                var pt = PointFromScreen(new Point((short)(l & 0xFFFF), (short)((l >> 16) & 0xFFFF)));
                if (Edge(pt.X, pt.Y, ActualWidth, ActualHeight) is var hit and not 0) { handled = true; return hit; }
                break;
            // Windows ignores edge drags on a window without a standard frame, so do the resizing here.
            case Native.WM_NCLBUTTONDOWN when !_s.Locked && w is >= 10 and <= 17:
                Native.GetCursorPos(out _grab); Native.GetWindowRect(h, out _before);
                if (CaptureMouse()) _edge = (int)w;
                handled = true;
                break;
            case Native.WM_EXITSIZEMOVE:
                SavePlace();
                break;
        }
        return 0;
    }

    /// <summary>Windows' code for the edge or corner under the mouse, or 0 when inside.</summary>
    internal static int Edge(double x, double y, double w, double h)
    {
        const double edge = 6, corner = 14;
        if (x >= edge && y >= edge && x < w - edge && y < h - edge) return 0;
        bool l = x < corner, r = x >= w - corner, t = y < corner, b = y >= h - corner;
        return t && l ? 13 : t && r ? 14 : b && l ? 16 : b && r ? 17 : l ? 10 : r ? 11 : t ? 12 : 15;
    }

    protected override void OnMouseMove(MouseEventArgs e)
    {
        base.OnMouseMove(e);
        if (_edge == 0) return;
        Native.GetCursorPos(out var now);
        double scale = System.Windows.Media.VisualTreeHelper.GetDpi(this).DpiScaleX;
        var r = Resize(_before, _edge, now.X - _grab.X, now.Y - _grab.Y, (int)(MinWidth * scale), (int)(MinHeight * scale));
        Native.SetWindowPos(_handle, 0, r.Left, r.Top, r.Right - r.Left, r.Bottom - r.Top, Native.SWP_NOZORDER | Native.SWP_NOACTIVATE);
    }

    protected override void OnMouseLeftButtonUp(MouseButtonEventArgs e) { base.OnMouseLeftButtonUp(e); if (_edge != 0) ReleaseMouseCapture(); }

    protected override void OnLostMouseCapture(MouseEventArgs e)
    {
        base.OnLostMouseCapture(e);
        if (_edge == 0 || IsMouseCaptured) return;
        _edge = 0; SavePlace();
    }

    /// <summary>The opposite side stays put, also when the minimum size is reached.</summary>
    internal static Native.RECT Resize(Native.RECT r, int edge, int dx, int dy, int minW, int minH)
    {
        if (edge is 10 or 13 or 16) r.Left = Math.Min(r.Left + dx, r.Right - minW);
        if (edge is 11 or 14 or 17) r.Right = Math.Max(r.Right + dx, r.Left + minW);
        if (edge is 12 or 13 or 14) r.Top = Math.Min(r.Top + dy, r.Bottom - minH);
        if (edge is 15 or 16 or 17) r.Bottom = Math.Max(r.Bottom + dy, r.Top + minH);
        return r;
    }

    void SavePlace() { _s.Left = Left; _s.Top = Top; _s.Width = ActualWidth; _s.Height = ActualHeight; SaveSoon(); }

    void Display_Changed(object? o, EventArgs e) => Dispatcher.BeginInvoke(Place);

    void Place()
    {
        var a = SystemParameters.WorkArea;
        Left = State.Fit(_s.Left ?? a.Right - Width - 20, Width, SystemParameters.VirtualScreenLeft, SystemParameters.VirtualScreenWidth);
        Top = State.Fit(_s.Top ?? a.Top + 20, Height, SystemParameters.VirtualScreenTop, SystemParameters.VirtualScreenHeight);
    }

    void Header_Down(object o, MouseButtonEventArgs e) { if (!_s.Locked && e.ButtonState == MouseButtonState.Pressed) DragMove(); }

    void SaveSoon() { _saveSoon.Stop(); _saveSoon.Start(); }

    // ---- browser
    async Task StartBrowser()
    {
        try
        {
            _env ??= await CoreWebView2Environment.CreateAsync(null, Path.Combine(_store.Dir, "browser"));
            if (_closed) return;
            Web?.Dispose();
            WebHost.Children.Clear();
            var web = Web = new WebView2 { DefaultBackgroundColor = System.Drawing.Color.FromArgb(0x1B, 0x1B, 0x1B), AllowExternalDrop = false };
            WebHost.Children.Add(web);
            await web.EnsureCoreWebView2Async(_env);
            if (_closed) return;
            var c = web.CoreWebView2;
            c.Settings.AreDefaultContextMenusEnabled = false;
            c.Settings.AreBrowserAcceleratorKeysEnabled = false;
            c.Settings.AreDevToolsEnabled = false;
            c.Settings.IsZoomControlEnabled = false;
            c.Settings.IsStatusBarEnabled = false;
            c.Settings.AreDefaultScriptDialogsEnabled = false; // Google's reminder pop-ups would freeze the page
            c.PermissionRequested += (_, e) => e.State = CoreWebView2PermissionState.Deny;
            c.NewWindowRequested += (_, e) => e.Handled = true;
            c.DownloadStarting += (_, e) => e.Cancel = true;
            c.SourceChanged += (_, _) => Follow(c.Source);
            c.DocumentTitleChanged += (_, _) => ShowHeading();
            c.NavigationCompleted += Navigated;
            c.ProcessFailed += (_, e) => Dispatcher.BeginInvoke(() => Crashed(e.ProcessFailedKind));
            await c.AddScriptToExecuteOnDocumentCreatedAsync(PageScript());
            Go();
        }
        catch (Exception e) when (e is COMException or InvalidOperationException or ObjectDisposedException or IOException or UnauthorizedAccessException or WebView2RuntimeNotFoundException)
        {
            if (!_closed) Tell("The browser part of the widget could not start.\n" + e.Message, "Try again", async () => await StartBrowser());
        }
    }

    internal static string PageScript()
    {
        using var r = new StreamReader(typeof(MainWindow).Assembly.GetManifestResourceStream("page.js")!);
        return r.ReadToEnd();
    }

    void Go()
    {
        ShowHeading();
        if (_signIn == null && Web?.CoreWebView2 is { } c) c.Navigate(Address.For(_s.View, _date));
    }

    void Follow(string url)
    {
        if (!Address.TryRead(url, DateTime.Today, out var view, out var date)) return;
        _date = date;
        if (view != _s.View) { _s.View = view; SaveSoon(); }
        ShowHeading();
    }

    void Navigated(object? o, CoreWebView2NavigationCompletedEventArgs e)
    {
        if (_signIn != null || e.WebErrorStatus == CoreWebView2WebErrorStatus.OperationCanceled) return; // replaced by a newer request
        if (!e.IsSuccess && e.HttpStatusCode == 0)
        {
            Tell("Can't reach Google Calendar. Trying again every 30 seconds.", "Try now", Go);
            _retry.Start();
        }
        else if (!Address.IsCalendar(Web!.CoreWebView2.Source)) // signed out: Google sends us elsewhere
            Tell("Sign in to Google to see your calendar.", "Sign in", SignIn);
        else { _retry.Stop(); Notice.Visibility = Visibility.Collapsed; Web.Visibility = Visibility.Visible; ShowHeading(); }
    }

    void Tell(string text, string button, Action action)
    {
        // The page always draws over WPF content, so hide it while a message shows.
        if (Web != null) Web.Visibility = Visibility.Hidden;
        NoticeText.Text = text; NoticeBtn.Content = button; _noticeAction = action;
        Notice.Visibility = Visibility.Visible;
    }

    void Notice_Click(object o, RoutedEventArgs e) => _noticeAction();

    async void Crashed(CoreWebView2ProcessFailedKind kind)
    {
        if (_closed) return;
        if (kind == CoreWebView2ProcessFailedKind.BrowserProcessExited) { _env = null; await StartBrowser(); }
        else if (kind is CoreWebView2ProcessFailedKind.RenderProcessExited or CoreWebView2ProcessFailedKind.RenderProcessUnresponsive) ReloadSoon();
        // Other helper processes restart by themselves.
    }

    // ---- staying current
    void ReloadSoon() { _reloadSoon.Stop(); _reloadSoon.Start(); }
    void Power_Changed(object o, PowerModeChangedEventArgs e) { if (e.Mode == PowerModes.Resume) Dispatcher.BeginInvoke(ReloadSoon); }
    void Network_Changed(object? o, NetworkAvailabilityEventArgs e) { if (e.IsAvailable) Dispatcher.BeginInvoke(ReloadSoon); }

    internal void CheckDay(DateTime today)
    {
        if (today == _today) return;
        _today = _date = today;
        Go();
    }

    // ---- account
    void SignIn()
    {
        if (_signIn != null) { _signIn.Activate(); return; }
        if (_env == null) return;
        _signIn = new SignInWindow(_env);
        _signIn.Closed += (_, _) => { _signIn = null; if (!_closed) Go(); };
        Tell("Finish signing in in the other window.", "Show that window", SignIn);
        _signIn.Show();
    }

    async void Account_Click(object o, RoutedEventArgs e)
    {
        if ((string)AccountBtn.Content == "Change account") { AccountBtn.Content = "Sign out and switch?"; return; }
        AccountBtn.Content = "Change account"; Settings.Visibility = Visibility.Collapsed;
        if (Web?.CoreWebView2 is not { } c || _signIn != null) return;
        try { await c.Profile.ClearBrowsingDataAsync(); }
        catch (COMException ex) { Tell("Could not sign out: " + ex.Message, "Back to calendar", Go); return; }
        SignIn();
    }

    // ---- header and settings
    void ShowHeading()
    {
        ViewBtn.Content = Address.Views.First(v => v.Key == _s.View).Name + " ▾";
        Heading.Text = _s.View is "day" or "agenda" ? _date.ToString("ddd d MMMM yyyy") : _date.ToString("MMMM yyyy");
    }

    void Open_Click(object o, RoutedEventArgs e) => Process.Start(new ProcessStartInfo(Address.For(_s.View, _date)) { UseShellExecute = true });
    void Today_Click(object o, RoutedEventArgs e) { _date = DateTime.Today; Go(); }
    void Prev_Click(object o, RoutedEventArgs e) => Step(-1);
    void Next_Click(object o, RoutedEventArgs e) => Step(1);
    internal void GoTo(DateTime d) { _date = d; Go(); }
    internal void Step(int n) { _date = Address.Move(_s.View, _date, n); Go(); }
    internal void SetView(string v) { _s.View = v; SaveSoon(); Go(); }

    void View_Click(object o, RoutedEventArgs e)
    {
        var m = new ContextMenu { PlacementTarget = ViewBtn, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var (key, name) in Address.Views)
        {
            var i = new MenuItem { Header = name, IsChecked = key == _s.View };
            i.Click += (_, _) => SetView(key);
            m.Items.Add(i);
        }
        m.IsOpen = true;
    }

    void Gear_Click(object o, RoutedEventArgs e)
    {
        AccountBtn.Content = "Change account";
        if (!Settings.IsVisible) AutoStart.IsChecked = Startup.IsOn();
        Settings.Visibility = Settings.IsVisible ? Visibility.Collapsed : Visibility.Visible;
    }

    void Trans_Changed(object o, RoutedPropertyChangedEventArgs<double> e)
    {
        if (!IsLoaded) return;
        _s.Transparency = Math.Round(Trans.Value);
        ApplyTransparency(); SaveSoon();
    }

    void ApplyTransparency()
    {
        TransLabel.Text = $"{_s.Transparency:0}%";
        if (_handle != 0) Native.SetLayeredWindowAttributes(_handle, 0, _s.Alpha, Native.LWA_ALPHA);
    }

    void Lock_Changed(object o, RoutedEventArgs e) { if (!IsLoaded) return; _s.Locked = Lock.IsChecked == true; ApplyLock(); SaveSoon(); }
    void AutoStart_Changed(object o, RoutedEventArgs e)
    {
        if (AutoStart.IsChecked == Startup.IsOn()) return; // only showing the current state
        if (Startup.Set(AutoStart.IsChecked == true)) return;
        AutoStart.IsChecked = Startup.IsOn();
        MessageBox.Show("Windows did not allow this change.", Title);
    }

    void ApplyLock() => Header.Cursor = _s.Locked ? null : Cursors.SizeAll;

    void Quit_Click(object o, RoutedEventArgs e) { Close(); (Application.Current as App)?.Quit(); }
}
