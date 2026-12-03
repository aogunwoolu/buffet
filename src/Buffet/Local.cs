using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;

namespace Buffet;

/// <summary>What's on this PC for one app.</summary>
public sealed record LocalState(string? Path, Version? Version, bool Running, bool NeedsRestart, bool StartsWithWindows)
{
    public static readonly LocalState None = new(null, null, false, false, false);
}

/// <summary>Finds, starts and stops the apps on this PC.</summary>
public static class Local
{
    public static string DefaultPath(AppInfo app) => Path.Combine(Settings.ProgramsFolder, app.Name, app.ExeName);

    public static LocalState Probe(AppInfo app, Settings settings)
    {
        var running = IsRunning(app);
        var startup = StartupEntry.Read(app.Name);

        // Where to look, most certain first: the copy that's running, the one Buffet put there,
        // the one that starts with Windows, then the usual place.
        var (processPath, started) = running ? FindProcess(app) : (null, DateTime.MinValue);
        var path = new[] { processPath, settings.Paths.GetValueOrDefault(app.Id), startup, DefaultPath(app) }
            .FirstOrDefault(p => p is not null && File.Exists(p));

        Version? version = null;
        var needsRestart = false;
        if (path is not null)
        {
            version = FileVersion(path);
            // A running copy that started before its exe was last replaced is still the old version.
            needsRestart = started != DateTime.MinValue && File.GetLastWriteTime(path) > started.AddSeconds(5);
        }
        return new LocalState(path, version, running, needsRestart, startup is not null);
    }

    public static Version? FileVersion(string path)
    {
        try
        {
            var info = FileVersionInfo.GetVersionInfo(path);
            return new Version(info.FileMajorPart, info.FileMinorPart, info.FileBuildPart);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>Each app holds a named mutex while it runs. Checking it is much cheaper than listing processes.</summary>
    public static bool IsRunning(AppInfo app)
    {
        if (!Mutex.TryOpenExisting(app.MutexName, out var mutex)) return false;
        mutex.Dispose();
        return true;
    }

    private static (string? Path, DateTime Started) FindProcess(AppInfo app)
    {
        var processes = Process.GetProcessesByName(app.Name);
        try
        {
            foreach (var p in processes)
            {
                try
                {
                    if (p.MainModule?.FileName is { } file) return (file, p.StartTime);
                }
                catch
                {
                    // Running as another user or elevated: we can't see its path.
                }
            }
            return (null, DateTime.MinValue);
        }
        finally
        {
            foreach (var p in processes) p.Dispose();
        }
    }

    public static bool Launch(string path, string args)
    {
        try
        {
            Process.Start(new ProcessStartInfo(path, args)
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(path)!,
            })?.Dispose();
            return true;
        }
        catch (Exception e)
        {
            Log.Write($"Couldn't start {path}: {e.Message}");
            return false;
        }
    }

    /// <summary>
    /// Asks an app to quit, and ends it if it doesn't. Apps that listen for Local\Name.Quit get to
    /// tidy up first (Chowder hands the lid back to Windows, Toastie saves a recording in progress), so they get
    /// up to 30 s. Builds from before the Quit event are ended straight away.
    /// </summary>
    public static async Task QuitAsync(AppInfo app)
    {
        if (!IsRunning(app)) return;
        try
        {
            if (EventWaitHandle.TryOpenExisting($@"Local\{app.Name}.Quit", out var quit))
            {
                using (quit) quit.Set();
                for (var i = 0; i < 300 && IsRunning(app); i++) await Task.Delay(100);
                if (!IsRunning(app)) return;
            }
        }
        catch
        {
            // Fall through to ending it.
        }

        Log.Write($"{app.Name} didn't quit when asked, so Buffet ended it.");
        foreach (var p in Process.GetProcessesByName(app.Name))
        {
            using (p)
            {
                try { p.Kill(); p.WaitForExit(3000); } catch { }
            }
        }
    }
}
