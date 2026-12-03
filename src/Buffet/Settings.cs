using System;
using System.Collections.Generic;
using System.IO;
using System.Text.Json;
using Microsoft.Win32;

namespace Buffet;

public sealed class Settings
{
    public bool CheckForUpdates { get; set; } = true;
    public bool InstallUpdates { get; set; } = true;
    public bool StartWithWindows { get; set; } = true;
    public DateTime LastCheck { get; set; }

    /// <summary>Where each app lives, by app id, for copies Buffet installed or was pointed at.</summary>
    public Dictionary<string, string> Paths { get; set; } = new();

    public static string Folder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "Buffet");
    private static string FilePath => Path.Combine(Folder, "settings.json");

    /// <summary>Downloads, the fetched catalogue and pictures. Safe to delete.</summary>
    public static string CacheFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Buffet");

    /// <summary>Per-user programs folder, the one Windows itself suggests for apps that install without admin rights.</summary>
    public static string ProgramsFolder => Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "Programs");

    public static Settings Load()
    {
        try
        {
            if (File.Exists(FilePath))
                return JsonSerializer.Deserialize<Settings>(File.ReadAllText(FilePath)) ?? new Settings();
        }
        catch
        {
            // A broken settings file shouldn't stop the app. Fall back to defaults.
        }
        return new Settings();
    }

    public void Save()
    {
        Directory.CreateDirectory(Folder);
        File.WriteAllText(FilePath, JsonSerializer.Serialize(this, new JsonSerializerOptions { WriteIndented = true }));
    }
}

/// <summary>
/// The HKCU Run key. Each app in the family writes its own value here, named after itself,
/// so Buffet can read it to find an app and to say whether it starts with Windows.
/// </summary>
public static class StartupEntry
{
    private const string RunKey = @"Software\Microsoft\Windows\CurrentVersion\Run";

    public static void Set(string name, string? exe)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey, writable: true);
        if (key is null) return;
        if (exe is not null) key.SetValue(name, $"\"{exe}\" --background");
        else key.DeleteValue(name, throwOnMissingValue: false);
    }

    /// <summary>The exe path in an app's Run value, or null if it doesn't start with Windows.</summary>
    public static string? Read(string name)
    {
        using var key = Registry.CurrentUser.OpenSubKey(RunKey);
        if (key?.GetValue(name) is not string value) return null;
        value = value.Trim();
        if (value.StartsWith('"'))
        {
            var end = value.IndexOf('"', 1);
            return end > 1 ? value[1..end] : null;
        }
        var space = value.IndexOf(' ');
        return space > 0 ? value[..space] : value;
    }
}

/// <summary>A plain text log at %APPDATA%\Buffet\buffet.log, trimmed when it gets long.</summary>
public static class Log
{
    public static string FilePath => Path.Combine(Settings.Folder, "buffet.log");
    private static readonly object Gate = new();

    public static void Write(string text)
    {
        lock (Gate)
        {
            try
            {
                Directory.CreateDirectory(Settings.Folder);
                var info = new FileInfo(FilePath);
                if (info.Exists && info.Length > 512 * 1024)
                {
                    var lines = File.ReadAllLines(FilePath);
                    File.WriteAllLines(FilePath, lines[(lines.Length / 2)..]);
                }
                File.AppendAllText(FilePath, $"{DateTime.Now:yyyy-MM-dd HH:mm:ss}  {text}{Environment.NewLine}");
            }
            catch
            {
                // Logging must never take the app down.
            }
        }
    }
}
