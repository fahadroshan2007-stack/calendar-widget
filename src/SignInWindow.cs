using System.Windows;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.Wpf;

namespace CalendarWidget;

/// <summary>Google's own sign-in page in an ordinary window. The widget never sees the password.</summary>
class SignInWindow : Window
{
    readonly WebView2 _web = new();

    public SignInWindow(CoreWebView2Environment env)
    {
        Title = "Sign in to Google - Calendar Widget";
        Width = 900; Height = 700; WindowStartupLocation = WindowStartupLocation.CenterScreen;
        Content = _web;
        Loaded += async (_, _) =>
        {
            try
            {
                await _web.EnsureCoreWebView2Async(env);
                _web.CoreWebView2.SourceChanged += (_, _) => { if (Address.IsCalendar(_web.CoreWebView2.Source)) Dispatcher.BeginInvoke(Close); };
                _web.CoreWebView2.Navigate(Address.SignIn);
            }
            catch (Exception e) when (e is System.Runtime.InteropServices.COMException or InvalidOperationException or ObjectDisposedException) { Close(); }
        };
        Closed += (_, _) => _web.Dispose();
    }
}
