using System;
using System.IO;
using System.Text;
using Microsoft.Win32;

namespace Buffet;

/// <summary>
/// What Buffet writes to the registry so Windows and the apps know about it:
/// an entry in Settings > Apps > Installed apps for Buffet and for each app it installed, and
/// HKCU\Software\Buffet\Updates, which tells the apps Buffet is keeping them up to date.
/// Debug builds write nothing, so a bin folder never ends up in Installed apps.
/// </summary>
public static class Registration
{
    private const string UninstallRoot = @"Software\Microsoft\Windows\CurrentVersion\Uninstall";
    private const string UpdatesKey = @"Software\Buffet\Updates";
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";
    private const string Publisher = "Abi Ogunwoolu";

#if DEBUG
    private static readonly bool Enabled = Environment.GetEnvironmentVariable("BUFFET_REGISTER") == "1";
#else
    private static readonly bool Enabled = true;
#endif

    private static string KeyName(string id) => "Buffet." + id;

    // Apps

    /// <summary>
    /// Adds an app to Installed apps. Its uninstall command is a short PowerShell script rather than a call to
    /// Buffet, so it still works after Buffet itself has been removed.
    /// </summary>
    public static void RegisterApp(AppInfo app, string exe, Version? version)
    {
        if (!Enabled) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"{UninstallRoot}\{KeyName(app.Id)}");
            var script = RemoveScript(app, exe);
            var command = "powershell.exe -NoProfile -NonInteractive -WindowStyle Hidden -EncodedCommand " +
                Convert.ToBase64String(Encoding.Unicode.GetBytes(script));
            key.SetValue("DisplayName", app.Name);
            key.SetValue("DisplayVersion", version?.ToString() ?? "");
            key.SetValue("Publisher", Publisher);
            key.SetValue("DisplayIcon", $"\"{exe}\",0");
            key.SetValue("InstallLocation", Path.GetDirectoryName(exe)!);
            key.SetValue("UninstallString", command);
            key.SetValue("QuietUninstallString", command);
            key.SetValue("URLInfoAbout", app.Homepage);
            key.SetValue("Comments", app.Summary);
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
            if (key.GetValue("InstallDate") is null) key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        }
        catch (Exception e)
        {
            Log.Write($"Couldn't add {app.Name} to Installed apps: {e.Message}");
        }
    }

    public static void UnregisterApp(AppInfo app)
    {
        if (!Enabled) return;
        try { Registry.CurrentUser.DeleteSubKeyTree($@"{UninstallRoot}\{KeyName(app.Id)}", throwOnMissingSubKey: false); } catch { }
    }

    /// <summary>Asks the app to quit (waiting for it to tidy up), then deletes the exe, its shortcut, its Run value and this entry.</summary>
    private static string RemoveScript(AppInfo app, string exe)
    {
        static string Q(string s) => "'" + s.Replace("'", "''") + "'";
        var name = app.Name;
        var folder = Path.GetDirectoryName(exe)!;
        var ownFolder = folder.StartsWith(Settings.ProgramsFolder, StringComparison.OrdinalIgnoreCase);
        return $$"""
            $ErrorActionPreference = 'SilentlyContinue'
            try {
                $quit = [Threading.EventWaitHandle]::OpenExisting({{Q($@"Local\{name}.Quit")}})
                [void]$quit.Set()
                for ($i = 0; $i -lt 300 -and (Get-Process -Name {{Q(name)}}); $i++) { Start-Sleep -Milliseconds 100 }
            } catch {}
            Get-Process -Name {{Q(name)}} | Where-Object { $_.Path -eq {{Q(exe)}} } | Stop-Process -Force
            Start-Sleep -Milliseconds 500
            Remove-Item -LiteralPath {{Q(exe)}} -Force
            Get-ChildItem -LiteralPath {{Q(folder)}} -Filter {{Q(app.ExeName + "*.old")}} | Remove-Item -Force
            Remove-Item -LiteralPath {{Q(ShellLink.StartMenuPath(name))}} -Force
            $run = (Get-ItemProperty -LiteralPath {{Q(@"HKCU:\" + RunKey)}}).{{name}}
            if ($run -and $run.Contains({{Q(exe)}})) { Remove-ItemProperty -LiteralPath {{Q(@"HKCU:\" + RunKey)}} -Name {{Q(name)}} }
            {{(ownFolder ? $"if (-not (Get-ChildItem -LiteralPath {Q(folder)} -Force)) {{ Remove-Item -LiteralPath {Q(folder)} }}" : "")}}
            Remove-ItemProperty -LiteralPath {{Q(@"HKCU:\" + UpdatesKey)}} -Name {{Q(name)}}
            Remove-Item -LiteralPath {{Q($@"HKCU:\{UninstallRoot}\{KeyName(app.Id)}")}} -Recurse
            """;
    }

    /// <summary>Tells the app Buffet is checking for its updates, so it doesn't show its own update note too.</summary>
    public static void SetKeepsUpdated(AppInfo app, bool keeps)
    {
        if (!Enabled) return;
        try
        {
            if (keeps && Environment.ProcessPath is { } buffet)
            {
                using var key = Registry.CurrentUser.CreateSubKey(UpdatesKey);
                if (key.GetValue(app.Name) as string != buffet) key.SetValue(app.Name, buffet);
            }
            else
            {
                using var key = Registry.CurrentUser.OpenSubKey(UpdatesKey, writable: true);
                key?.DeleteValue(app.Name, throwOnMissingValue: false);
            }
        }
        catch
        {
            // Not critical: the app shows its own update note as before.
        }
    }

    // Buffet itself

    public static void RegisterSelf()
    {
        // winget and Chocolatey add their own Installed apps entry; a second one would uninstall behind their back.
        if (Environment.ProcessPath is { } self && PackageManaged.Is(self)) return;
        if (!Enabled || Environment.ProcessPath is not { } exe) return;
        try
        {
            using var key = Registry.CurrentUser.CreateSubKey($@"{UninstallRoot}\Buffet");
            key.SetValue("DisplayName", "Buffet");
            key.SetValue("DisplayVersion", Hub.Current.ToString());
            key.SetValue("Publisher", Publisher);
            key.SetValue("DisplayIcon", $"\"{exe}\",0");
            key.SetValue("InstallLocation", Path.GetDirectoryName(exe)!);
            key.SetValue("UninstallString", $"\"{exe}\" --uninstall");
            key.SetValue("URLInfoAbout", "https://github.com/aogunwoolu/buffet");
            key.SetValue("Comments", "Installs and updates Toastie, Brisket, Chowder and the rest");
            key.SetValue("NoModify", 1, RegistryValueKind.DWord);
            key.SetValue("NoRepair", 1, RegistryValueKind.DWord);
            key.SetValue("EstimatedSize", (int)Math.Max(1, new FileInfo(exe).Length / 1024), RegistryValueKind.DWord);
            if (key.GetValue("InstallDate") is null) key.SetValue("InstallDate", DateTime.Now.ToString("yyyyMMdd"));
        }
        catch (Exception e)
        {
            Log.Write($"Couldn't add Buffet to Installed apps: {e.Message}");
        }
    }

    /// <summary>Removes everything Buffet wrote about itself. App entries stay: they don't need Buffet.</summary>
    public static void UnregisterSelf()
    {
        if (!Enabled) return;
        try { Registry.CurrentUser.DeleteSubKeyTree($@"{UninstallRoot}\Buffet", throwOnMissingSubKey: false); } catch { }
        try { Registry.CurrentUser.DeleteSubKeyTree(@"Software\Buffet", throwOnMissingSubKey: false); } catch { }
        StartupEntry.Set("Buffet", null);
        ShellLink.Delete("Buffet");
    }
}
