# Calendar Widget

Puts your Google Calendar on the Windows desktop, behind your other windows, as if it were part of the wallpaper.

It shows Google's real calendar page with the toolbar and sidebar hidden. You can look but not edit: clicks on events do nothing, so you can't move or delete something by accident. Click ↖ to open the same view in your browser when you want to make changes.

## Install

You need 64-bit Windows 10 or 11.

1. Download `CalendarWidget-win-x64.zip` from the [latest release](../../releases/latest).
2. Unzip it somewhere permanent that you can write to, such as a folder in Documents. Don't use Program Files, because the widget saves its settings next to the exe.
3. Run `CalendarWidget.exe` and click **Sign in**.
4. To have it start with Windows, click ⚙ and tick **Start at sign-in**.

Windows will probably show a "Windows protected your PC" warning the first time, because the app isn't signed with a paid certificate. Choose **More info**, then **Run anyway**. If you'd rather not trust the download, build it yourself with the steps below.

If the widget says its browser part could not start, install Microsoft's [WebView2 Runtime](https://developer.microsoft.com/microsoft-edge/webview2/). Windows 11 already includes it.

## Use

| To do this | Do that |
|---|---|
| Move it | Drag the top bar |
| Resize it | Drag any edge or corner |
| Change day, week or month | ‹ and ›, or **Today** |
| Switch between Day, Week, Month and Schedule | The menu at the top right |
| Fade it, lock it in place, change account or quit | ⚙ |

It uses roughly 600 MB of memory, since it runs a full browser page.

## Privacy

You sign in on Google's own page and the widget never sees your password. Your sign-in stays on your PC, in the `data` folder next to the exe. Anyone who can use your Windows account can open it, as with a normal browser, so don't share that folder. The widget itself sends nothing anywhere.

## Uninstall

Untick **Start at sign-in**, click **Quit**, then delete the folder.

## Known limits

- It needs an internet connection.
- It shows one Google account at a time.
- ↖ uses whichever account your browser is signed in to.
- If Google redesigns its page, the toolbar may reappear until the widget is updated.
- Work and school accounts may be blocked by their administrator.

## Build it yourself

Install the [.NET 11 SDK](https://dotnet.microsoft.com/download), then run this in PowerShell from the project folder:

```powershell
powershell -ExecutionPolicy Bypass -File build.ps1
```

The finished app appears in `out/release/CalendarWidget`. To run the tests:

```powershell
dotnet run --project tests
```

Pushing a tag such as `v1.0.1` builds and publishes a new release automatically.

This is an independent project and isn't affiliated with Google.

## Licence

[MIT](LICENSE)
