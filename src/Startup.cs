using System.Diagnostics;
using System.IO;
using System.Security;
using System.Security.Principal;
using System.Text;

namespace CalendarWidget;

/// <summary>Starts the widget at sign-in through Task Scheduler. Windows holds back apps in the Startup folder; this does not.</summary>
static class Startup
{
    const string Name = "Calendar Widget";

    public static bool IsOn() => Run("/Query", "/TN", Name);

    public static bool Set(bool on)
    {
        if (!on) return Run("/Delete", "/TN", Name, "/F");
        var file = Path.GetTempFileName();
        try
        {
            File.WriteAllText(file, Xml(WindowsIdentity.GetCurrent().Name, Environment.ProcessPath!), Encoding.Unicode);
            return Run("/Create", "/TN", Name, "/XML", file, "/F");
        }
        finally { File.Delete(file); }
    }

    internal static string Xml(string user, string exe)
    {
        user = SecurityElement.Escape(user);
        var dir = SecurityElement.Escape(Path.GetDirectoryName(exe));
        exe = SecurityElement.Escape(exe);
        return $"""
            <?xml version="1.0" encoding="UTF-16"?>
            <Task version="1.2" xmlns="http://schemas.microsoft.com/windows/2004/02/mit/task">
              <RegistrationInfo><Description>Shows the calendar on the desktop at sign-in</Description></RegistrationInfo>
              <Triggers><LogonTrigger><Enabled>true</Enabled><UserId>{user}</UserId></LogonTrigger></Triggers>
              <Principals><Principal id="Author"><UserId>{user}</UserId><LogonType>InteractiveToken</LogonType><RunLevel>LeastPrivilege</RunLevel></Principal></Principals>
              <Settings>
                <MultipleInstancesPolicy>IgnoreNew</MultipleInstancesPolicy>
                <DisallowStartIfOnBatteries>false</DisallowStartIfOnBatteries>
                <StopIfGoingOnBatteries>false</StopIfGoingOnBatteries>
                <ExecutionTimeLimit>PT0S</ExecutionTimeLimit>
                <Priority>5</Priority>
              </Settings>
              <Actions Context="Author"><Exec><Command>{exe}</Command><WorkingDirectory>{dir}</WorkingDirectory></Exec></Actions>
            </Task>
            """;
    }

    static bool Run(params string[] args)
    {
        try
        {
            var i = new ProcessStartInfo(Path.Combine(Environment.SystemDirectory, "schtasks.exe")) { UseShellExecute = false, CreateNoWindow = true };
            foreach (var a in args) i.ArgumentList.Add(a);
            using var p = Process.Start(i)!;
            return p.WaitForExit(10000) && p.ExitCode == 0;
        }
        catch (System.ComponentModel.Win32Exception) { return false; }
    }
}
