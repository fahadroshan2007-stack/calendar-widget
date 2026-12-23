using System.IO;
using System.Text.Json;
using System.Windows;
using System.Windows.Threading;
using CalendarWidget;
using Microsoft.Web.WebView2.Core;

// No arguments: offline checks.
// live <data folder with a signed-in browser profile> <output folder>: checks on the real page.
static class Program
{
    static int _failed;
    static void Check(string name, bool ok, string detail = "") { if (!ok) _failed++; Console.WriteLine($"{(ok ? "PASS" : "FAIL")} {name} {detail}"); }

    [STAThread]
    static int Main(string[] a)
    {
        if (a.Length == 0) { Offline(); return _failed == 0 ? 0 : 1; }
        var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
        app.Startup += async (_, _) => { try { await Live(a[1], a[2]); } catch (Exception e) { Check("live run", false, e.ToString()); } app.Shutdown(); };
        app.Run();
        return _failed == 0 ? 0 : 1;
    }

    static void Offline()
    {
        var d = new DateTime(2027, 3, 7); var today = new DateTime(2026, 12, 23);
        foreach (var (key, _) in Address.Views)
        {
            var url = Address.For(key, d);
            Check($"address {key}", url == $"https://calendar.google.com/calendar/u/0/r/{key}/2027/3/7");
            Check($"address {key} reads back", Address.TryRead(url, today, out var v, out var r) && v == key && r == d);
        }
        Check("address without date means today", Address.TryRead("https://calendar.google.com/calendar/u/0/r/week?x=1", today, out _, out var t) && t == today);
        Check("other site ignored", !Address.TryRead("https://accounts.google.com/calendar/u/0/r/week", today, out _, out _) && !Address.IsCalendar("https://calendar.google.com.evil.test/"));
        Check("nonsense date ignored", !Address.TryRead("https://calendar.google.com/calendar/u/0/r/week/2027/13/40", today, out _, out _));
        Check("month step from the 31st", Address.Move("month", new(2027, 1, 31), 1) == new DateTime(2027, 2, 28));

        var dir = Path.Combine(Path.GetTempPath(), "cw-test-" + Guid.NewGuid().ToString("N"));
        var s = new Store(dir); string main = Path.Combine(dir, "settings.json");
        try
        {
            Check("defaults when nothing saved", s.Load().View == "week");
            Check("save", s.Save(new State { View = "month", Transparency = 40, Left = 12, Top = 34, Width = 600, Height = 400, Locked = true }));
            var l = s.Load();
            Check("reload", l is { View: "month", Transparency: 40, Left: 12, Top: 34, Width: 600, Height: 400, Locked: true });
            s.Save(new State { View = "day" });
            File.WriteAllText(main, "{broken");
            Check("damaged file: backup used, original kept", s.Load().View == "month" && Directory.GetFiles(dir, "unreadable*").Length == 1);
            s.Save(new State { View = "day" }); s.Save(new State { View = "agenda" });
            using (new FileStream(main, FileMode.Open, FileAccess.ReadWrite, FileShare.None))
            {
                Check("locked file: no crash, backup used", s.Load().View == "day");
                Check("locked file: save reports failure", !s.Save(new State()));
            }
            Check("locked file: untouched afterwards", s.Load().View == "agenda");
            File.WriteAllText(main, """{"View":"nope","Transparency":100,"Width":1,"Height":-5}""");
            var x = s.Load();
            Check("silly values corrected", x is { View: "week", Transparency: 90, Width: State.MinWidth, Height: State.MinHeight });
        }
        finally { Directory.Delete(dir, true); }

        Check("opaque at 0%", new State { Transparency = 0 }.Alpha == 255);
        Check("still visible at the limit", new State { Transparency = 90 }.Alpha is 25 or 26 && new State { Transparency = 500 }.Alpha is 25 or 26);
        Check("off-screen right pulled back", State.Fit(9000, 760, 0, 1280) == 520);
        Check("off-screen left pulled back", State.Fit(-900, 760, 0, 1280) == 0);
        Check("wider than the screen starts at its edge", State.Fit(50, 2000, 0, 1280) == 0);
        var xml = System.Xml.Linq.XDocument.Parse(Startup.Xml(@"PC\A&B", @"D:\Tom & Co\CalendarWidget.exe"));
        Check("startup entry copes with & in names", xml.Descendants().Any(n => n.Name.LocalName == "Command" && n.Value == @"D:\Tom & Co\CalendarWidget.exe"));
        var box = new Native.RECT { Left = 100, Top = 100, Right = 900, Bottom = 700 };
        var small = MainWindow.Resize(box, 13, 5000, 5000, 400, 300);
        Check("resize stops at the minimum, far corner fixed", small is { Left: 500, Top: 400, Right: 900, Bottom: 700 });
        Check("resize right edge only", MainWindow.Resize(box, 11, 50, 50, 400, 300) is { Left: 100, Top: 100, Right: 950, Bottom: 700 });
        Check("resize edges", MainWindow.Edge(300, 200, 700, 500) == 0 && MainWindow.Edge(699, 499, 700, 500) == 17 && MainWindow.Edge(1, 250, 700, 500) == 10 && MainWindow.Edge(350, 1, 700, 500) == 12);
    }

    static async Task Live(string data, string shots)
    {
        var w = new MainWindow(0, new Store(data)) { Title = "Calendar Widget test" };
        w.Show();
        var c = await Ready(w);
        await Go(w, "week");
        async Task<string> Js(string s) => await c.ExecuteScriptAsync(s);
        async Task Cdp(string m, object p) => await c.CallDevToolsProtocolMethodAsync(m, JsonSerializer.Serialize(p));
        Task Mouse(string type, double x, double y, int n = 1, string b = "left", double dy = 0) =>
            Cdp("Input.dispatchMouseEvent", type == "mouseWheel" ? new { type, x, y, deltaX = 0, deltaY = dy } : new { type, x, y, button = b, clickCount = n });

        foreach (var v in new[] { "day", "month", "agenda", "week" })
        {
            await Go(w, v);
            Check($"{v}: page is on the right view and date", Address.TryRead(c.Source, DateTime.Today, out var got, out var on) && got == v && on == new DateTime(2027, 3, 17), await Js("document.title"));
            Check($"{v}: calendar fills the widget", await Js("(()=>{let r=document.querySelector('[role=main]').getBoundingClientRect();return r.x==0&&r.y==0&&r.width>=innerWidth-1&&r.height>=innerHeight-1})()") == "true");
            Check($"{v}: Google's toolbar hidden", await Js("document.querySelector('#gb')?.getBoundingClientRect().height??0") == "0");
            using var f = File.Create(Path.Combine(shots, v + ".png")); await c.CapturePreviewAsync(CoreWebView2CapturePreviewImageFormat.Png, f);
        }

        // Clicks and keys, on empty slots only.
        await Js("window.__seen=0;for(const t of ['click','dblclick','mousedown','pointerdown','keydown','contextmenu'])document.addEventListener(t,()=>window.__seen++,true)");
        const string Dialogs = "document.querySelectorAll('[role=dialog],[role=menu],[role=alertdialog]').length";
        var before = await Js(Dialogs); var url = c.Source;
        var spots = JsonSerializer.Deserialize<double[][]>(await Js("(()=>{let o=[];for(let x=.25;x<.95;x+=.1)for(let y=.5;y<.95;y+=.1){let p=[innerWidth*x,innerHeight*y];if(!document.elementFromPoint(...p)?.closest('[data-eventid],[data-eventchip],[role=button]'))o.push(p)}return o})()"))!;
        Check("found empty slots", spots.Length > 3, spots.Length.ToString());
        if (spots.Length > 3)
        {
            var (x, y) = (spots[0][0], spots[0][1]);
            foreach (var p in spots.Take(3)) { await Mouse("mousePressed", p[0], p[1]); await Mouse("mouseReleased", p[0], p[1]); await Task.Delay(300); }
            await Mouse("mousePressed", x, y); await Mouse("mouseReleased", x, y); await Mouse("mousePressed", x, y, 2); await Mouse("mouseReleased", x, y, 2);
            await Mouse("mousePressed", x, y); for (int i = 1; i < 6; i++) await Mouse("mouseMoved", x, y + i * 12); await Mouse("mouseReleased", x, y + 60);
            await Mouse("mousePressed", x, y, 1, "right"); await Mouse("mouseReleased", x, y, 1, "right");
            foreach (var (key, code) in new[] { ("c", 67), ("e", 69), ("Delete", 46), ("Tab", 9), ("Enter", 13) })
            { await Cdp("Input.dispatchKeyEvent", new { type = "keyDown", key, windowsVirtualKeyCode = code, text = key.Length == 1 ? key : "" }); await Cdp("Input.dispatchKeyEvent", new { type = "keyUp", key, windowsVirtualKeyCode = code }); }
            await Task.Delay(1500);
            Check("input reached the page and was blocked", int.Parse(await Js("window.__widgetBlocked")) >= 25, await Js("window.__widgetBlocked"));
            Check("Google's page saw none of it", await Js("window.__seen") == "0", await Js("window.__seen"));
            Check("nothing opened", await Js(Dialogs) == before && c.Source == url, $"{before} -> {await Js(Dialogs)}");
        }

        const string Top = "Math.max(...[...document.querySelectorAll('[role=main] *')].map(e=>e.scrollTop))";
        var was = double.Parse(await Js(Top));
        await Mouse("mouseWheel", 300, 300, dy: was > 200 ? -200 : 200); await Task.Delay(800);
        var now = double.Parse(await Js(Top));
        Check("wheel scrolls Week", now != was, $"{was} -> {now}");

        await Go(w, "month");
        await Mouse("mouseWheel", 300, 200, dy: 200); await Task.Delay(1500);
        Check("wheel in Month: widget follows the page", w.Date.Month != 3 || w.Date.Year != 2027, $"{w.Date:d}");

        w.CheckDay(DateTime.Today.AddDays(1));
        Check("midnight moves to the new day", w.Date == DateTime.Today.AddDays(1));
        await Loaded(w);
        w.Close();
        Check("last view remembered", new Store(data).Load().View == "month");
    }

    static async Task<CoreWebView2> Ready(MainWindow w)
    {
        for (int i = 0; i < 150; i++) { if (w.Web?.CoreWebView2 is { } c && Address.IsCalendar(c.Source)) return c; await Task.Delay(100); }
        throw new Exception("calendar did not open; source host: " + (w.Web?.CoreWebView2 is { } x ? new Uri(x.Source).Host : "none"));
    }

    static async Task Go(MainWindow w, string view)
    {
        w.Current.View = view;
        w.GoTo(new DateTime(2027, 3, 17));
        await Loaded(w);
    }

    static async Task Loaded(MainWindow w)
    {
        await Task.Delay(500);
        for (int i = 0; i < 100; i++)
        {
            if (await w.Web!.CoreWebView2.ExecuteScriptAsync("document.readyState=='complete'&&!!document.querySelector('[role=main] [role=grid],[role=main] [role=row],[role=main] h2')") == "true") break;
            await Task.Delay(100);
        }
        await Task.Delay(1500);
    }
}
