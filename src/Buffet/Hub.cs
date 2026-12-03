using System;
using System.Collections.ObjectModel;
using System.ComponentModel;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Threading;
using System.Threading.Tasks;
using System.Windows.Media;

namespace Buffet;

/// <summary>One app as Buffet sees it: what it is, what's installed, and what's published.</summary>
public sealed class AppState : INotifyPropertyChanged
{
    public AppState(AppInfo info) => Info = info;

    public AppInfo Info { get; set; }
    public LocalState Local { get; set; } = LocalState.None;
    public Release? Release { get; set; }
    public LookupResult? Lookup { get; set; }

    public bool Busy { get; set; }
    public double Progress { get; set; } = -1;
    public string ProgressText { get; set; } = "";
    public string? Error { get; set; }

    public bool Installed => Local.Path is not null;
    public bool UpdateAvailable => Installed && Release is not null && Local.Version is not null && Release.Version > Local.Version;

    // Bound in the lists

    public string Name => Info.Name;
    public string Summary => Info.Summary;
    public ImageSource? Icon => IconStore.AppIcon(Info);
    public ImageSource? Screenshot => IconStore.Screenshot(Info);

    // Bound on the app's page

    public string KeysTitle => Info.KeysTitle ?? "Shortcuts";

    /// <summary>The catalogue's news, one entry per version, marked when it's newer than the copy on this PC.</summary>
    public System.Collections.Generic.IReadOnlyList<NewsGroup> News =>
        Info.News.GroupBy(n => n.Version).Select(g =>
        {
            // Only promised when Buffet has seen a release that includes it.
            var ahead = UpdateAvailable && System.Version.TryParse(g.Key, out var v) &&
                        Releases.Normalise(v) > Local.Version! && Releases.Normalise(v) <= Release!.Version;
            return new NewsGroup(g.Key, ahead ? "In the update" : "", g.Select(n => n.Text).ToList());
        }).ToList();

    /// <summary>The short value at the right of a list row.</summary>
    public string Value =>
        Busy ? "Installing" :
        UpdateAvailable ? "Update" :
        Local.NeedsRestart ? "Restart" :
        Installed ? Local.Version?.ToString() ?? "Installed" :
        "Not installed";

    /// <summary>The note at the right of the app's row in the tray menu.</summary>
    public string TrayNote =>
        Busy ? "Installing" :
        UpdateAvailable ? $"{Release!.Version} ready" :
        Local.NeedsRestart ? "Restart to update" :
        !Installed ? "Not installed" :
        Local.Running ? "Running" : "";

    /// <summary>A sentence about where things stand.</summary>
    public string Status
    {
        get
        {
            if (Busy) return ProgressText;
            if (Error is not null) return Error;
            if (!Installed)
            {
                return Lookup switch
                {
                    LookupResult.NoReleases => $"{Name} hasn't been released yet.",
                    _ when Release?.Pick() is { } a => $"Version {Release.Version}, {Megabytes(a.Size)} download.",
                    _ => "Not installed.",
                };
            }
            if (Local.NeedsRestart) return $"Version {Local.Version} is installed. Restart {Name} to use it.";
            if (UpdateAvailable) return $"Version {Local.Version} is installed. {Release!.Version} is out.";
            var running = Local.Running ? "Running." : "Not running.";
            var login = Local.StartsWithWindows ? " Starts with Windows." : "";
            return $"Version {Local.Version}. {running}{login}";
        }
    }

    public static string Megabytes(long bytes) => $"{bytes / 1048576.0:0.0} MB";

    public event PropertyChangedEventHandler? PropertyChanged;
    public void Changed() => PropertyChanged?.Invoke(this, new PropertyChangedEventArgs(null));
}

/// <summary>What changed in one version of an app.</summary>
public sealed record NewsGroup(string Version, string Note, System.Collections.Generic.IReadOnlyList<string> Items)
{
    public bool HasNote => Note.Length > 0;
}

/// <summary>Keeps the list of apps, checks GitHub, and installs, updates, opens and removes them.</summary>
public sealed class Hub : IDisposable
{
    private readonly Settings _settings;
    private readonly HttpClient _http;

    public ObservableCollection<AppState> Apps { get; } = new();

    /// <summary>Buffet itself, so it can update the same way.</summary>
    public AppState Self { get; }

    public bool Checking { get; private set; }
    public DateTime LastChecked => _settings.LastCheck;

    /// <summary>Raised on the UI thread whenever anything shown might have changed.</summary>
    public event Action? Changed;

    /// <summary>Raised when an update was installed without being asked, for a tray notification.</summary>
    public event Action<string>? Notify;

    public Hub(Settings settings)
    {
        _settings = settings;
        _http = new HttpClient { Timeout = TimeSpan.FromMinutes(10) };
        _http.DefaultRequestHeaders.UserAgent.ParseAdd($"Buffet/{Current}");

        Self = new AppState(new AppInfo
        {
            Id = "buffet", Name = "Buffet", Repo = "aogunwoolu/buffet",
            Summary = "Installs and updates the other apps",
        });

        foreach (var app in Catalogue.Load()) Apps.Add(new AppState(app));
        LoadReleases();
        RefreshLocal();
        SyncRegistration();
    }

    /// <summary>
    /// Keeps Installed apps and the apps' "Buffet keeps me updated" marker in step with what's on the PC.
    /// Only copies Buffet installed or was pointed at get an Installed apps entry.
    /// </summary>
    public void SyncRegistration()
    {
        foreach (var app in Apps)
        {
            var managed = app.Local.Path is { } path && _settings.Paths.TryGetValue(app.Info.Id, out var mine) &&
                string.Equals(Path.GetFullPath(path), Path.GetFullPath(mine), StringComparison.OrdinalIgnoreCase);
            if (managed) Registration.RegisterApp(app.Info, app.Local.Path!, app.Local.Version);
            else Registration.UnregisterApp(app.Info);
            Registration.SetKeepsUpdated(app.Info, _settings.CheckForUpdates && app.Installed);
        }
    }

    // What the last check found, kept on disk so a restart doesn't forget it until tomorrow's check.

    private sealed record CachedRelease(string Id, LookupResult Lookup, Release? Release);
    private static string ReleaseCachePath => Path.Combine(Settings.CacheFolder, "releases.json");

    private void LoadReleases()
    {
        try
        {
            if (!File.Exists(ReleaseCachePath)) return;
            var cached = System.Text.Json.JsonSerializer.Deserialize<CachedRelease[]>(File.ReadAllText(ReleaseCachePath)) ?? [];
            foreach (var app in Apps.Append(Self))
            {
                if (cached.FirstOrDefault(c => c.Id == app.Info.Id) is not { } c) continue;
                app.Lookup = c.Lookup;
                app.Release = c.Release;
            }
        }
        catch
        {
            // Unreadable cache: the next check fills it again.
        }
    }

    private void SaveReleases()
    {
        try
        {
            var cached = Apps.Append(Self).Where(a => a.Lookup is not null)
                .Select(a => new CachedRelease(a.Info.Id, a.Lookup!.Value, a.Release)).ToArray();
            Directory.CreateDirectory(Settings.CacheFolder);
            File.WriteAllText(ReleaseCachePath, System.Text.Json.JsonSerializer.Serialize(cached));
        }
        catch (Exception e)
        {
            Log.Write($"Couldn't save the release list: {e.Message}");
        }
    }

    public static Version Current { get; } =
        Releases.Normalise(typeof(Hub).Assembly.GetName().Version ?? new Version(0, 1, 0));

    public int UpdateCount => Apps.Count(a => a.UpdateAvailable);

    /// <summary>False until the first check has succeeded, so a new install looks straight away.</summary>
    public bool KnowsReleases => Apps.Any(a => a.Lookup is not null);

    /// <summary>Looks at what's installed and running. Cheap enough to call every few seconds while a window is open.</summary>
    public void RefreshLocal()
    {
        var any = false;
        foreach (var app in Apps)
        {
            var now = Local.Probe(app.Info, _settings);
            if (now != app.Local)
            {
                app.Local = now;
                app.Changed();
                any = true;
            }
        }

        var self = Environment.ProcessPath is { } exe
            ? new LocalState(exe, Current, true, Local.FileVersion(exe) is { } onDisk && onDisk > Current, _settings.StartWithWindows)
            : LocalState.None;
        if (self != Self.Local) { Self.Local = self; Self.Changed(); any = true; }

        if (any)
        {
            SyncRegistration();
            Changed?.Invoke();
        }
    }

    /// <summary>Fetches the catalogue and the latest release of every app, then installs updates if that's switched on.</summary>
    public async Task CheckAsync(bool automatic)
    {
        if (Checking) return;
        Checking = true;
        Changed?.Invoke();
        try
        {
            if (await Catalogue.FetchAsync(_http) is { } fresh) Merge(fresh);

            foreach (var app in Apps.Append(Self).ToList())
            {
                var (result, release) = await Releases.LatestAsync(_http, app.Info);
                if (result != LookupResult.Failed || app.Lookup is null)
                {
                    app.Lookup = result;
                    app.Release = release;
                }
                await IconStore.FetchMissingAsync(_http, app.Info);
                app.Changed();
            }

            _settings.LastCheck = DateTime.Now;
            _settings.Save();
            SaveReleases();
            RefreshLocal();

            if (automatic && _settings.InstallUpdates)
            {
                foreach (var app in Apps.Where(a => a.UpdateAvailable && !a.Busy).ToList())
                {
                    if (await InstallAsync(app))
                        Notify?.Invoke(app.Local.Running
                            ? $"{app.Name} {app.Release!.Version} is installed. Restart {app.Name} to use it."
                            : $"{app.Name} is now on version {app.Local.Version}.");
                }
                if (SelfUpdateAvailable) await InstallAsync(Self);
            }
        }
        finally
        {
            Checking = false;
            Changed?.Invoke();
        }
    }

#if DEBUG
    // A Debug build never replaces itself with a release.
    public bool SelfUpdateAvailable => false;
#else
    public bool SelfUpdateAvailable => Self.Release is { } r && r.Version > Current && !Self.Local.NeedsRestart;
#endif

    /// <summary>Adds apps that are new in the catalogue and updates the details of known ones. Apps never disappear while running.</summary>
    private void Merge(System.Collections.Generic.IReadOnlyList<AppInfo> fresh)
    {
        foreach (var info in fresh)
        {
            var existing = Apps.FirstOrDefault(a => a.Info.Id == info.Id);
            if (existing is null) Apps.Add(new AppState(info));
            // Compared as JSON: the record's own equality would see the lists inside it as always different.
            else if (System.Text.Json.JsonSerializer.Serialize(existing.Info) != System.Text.Json.JsonSerializer.Serialize(info))
            {
                existing.Info = info;
                existing.Changed();
            }
        }
    }

    public async Task<bool> InstallAsync(AppState app)
    {
        if (app.Busy) return false;
        if (app.Release is null)
        {
            var (result, release) = await Releases.LatestAsync(_http, app.Info);
            app.Lookup = result;
            app.Release = release;
            if (release is null)
            {
                app.Error = result == LookupResult.NoReleases
                    ? $"{app.Name} hasn't been released yet."
                    : "Couldn't reach GitHub. Check the connection and try again.";
                app.Changed(); Changed?.Invoke();
                return false;
            }
        }

        var latest = app.Release!;
        app.Busy = true;
        app.Error = null;
        app.Progress = 0;
        app.ProgressText = $"Downloading {app.Name} {latest.Version}";
        app.Changed(); Changed?.Invoke();

        var progress = new Progress<(long Done, long Total)>(p =>
        {
            app.Progress = p.Total > 0 ? (double)p.Done / p.Total : -1;
            app.ProgressText = $"Downloading {app.Name} {latest.Version}, {AppState.Megabytes(p.Done)} of {AppState.Megabytes(p.Total)}";
            app.Changed();
        });

        try
        {
            var wasInstalled = app.Installed;
            var path = await Installer.InstallAsync(_http, app.Info, latest, app.Local.Path, progress, CancellationToken.None);
            if (app != Self)
            {
                _settings.Paths[app.Info.Id] = path;
                _settings.Save();
                ShellLink.Create(app.Name, path, app.Info.Summary);
                // A fresh install starts straight away, the way it would if you'd run the download yourself.
                if (!wasInstalled) Local.Launch(path, "");
            }
            return true;
        }
        catch (Exception e)
        {
            app.Error = e is InstallException or HttpRequestException or IOException or UnauthorizedAccessException
                ? Explain(app, e)
                : $"Couldn't install {app.Name}: {e.Message}";
            Log.Write($"Installing {app.Name} failed: {e}");
            return false;
        }
        finally
        {
            app.Busy = false;
            app.Progress = -1;
            app.Changed();
            RefreshLocal();
            Changed?.Invoke();
        }
    }

    private static string Explain(AppState app, Exception e) => e switch
    {
        InstallException => e.Message,
        HttpRequestException => "Couldn't reach GitHub. Check the connection and try again.",
        UnauthorizedAccessException => $"Windows wouldn't let Buffet write to {Path.GetDirectoryName(app.Local.Path ?? Local.DefaultPath(app.Info))}.",
        _ => $"Couldn't replace {app.Info.ExeName}. {e.Message}",
    };

    public void Open(AppState app)
    {
        if (app.Local.Path is not { } path) return;
        // A running app takes a second start as "show yourself"; a stopped one starts with its window open.
        app.Error = Local.Launch(path, app.Info.OpenArgs) ? null : $"Couldn't start {app.Name}.";
        app.Changed();
        Delay(RefreshLocal, 1500);
    }

    public async Task RestartAsync(AppState app)
    {
        if (app.Local.Path is not { } path) return;
        app.Busy = true; app.ProgressText = $"Restarting {app.Name}"; app.Changed();
        await Local.QuitAsync(app.Info);
        Local.Launch(path, "--background");
        await Task.Delay(1500);
        app.Busy = false; app.Changed();
        RefreshLocal();
        Changed?.Invoke();
    }

    public async Task RemoveAsync(AppState app)
    {
        if (app.Local.Path is not { } path) return;
        app.Busy = true; app.ProgressText = $"Removing {app.Name}"; app.Changed();
        try
        {
            await Local.QuitAsync(app.Info);
            Installer.Remove(app.Info, path);
            _settings.Paths.Remove(app.Info.Id);
            _settings.Save();
            app.Error = null;
        }
        catch (Exception e)
        {
            app.Error = $"Couldn't remove {app.Name}. {e.Message}";
        }
        finally
        {
            app.Busy = false; app.Changed();
            RefreshLocal();
            Changed?.Invoke();
        }
    }

    /// <summary>Points Buffet at a copy that was already on this PC.</summary>
    public bool Adopt(AppState app, string path)
    {
        if (!Path.GetFileName(path).Equals(app.Info.ExeName, StringComparison.OrdinalIgnoreCase)) return false;
        _settings.Paths[app.Info.Id] = path;
        _settings.Save();
        RefreshLocal();
        return true;
    }

    private static void Delay(Action action, int ms)
    {
        var timer = new System.Windows.Threading.DispatcherTimer { Interval = TimeSpan.FromMilliseconds(ms) };
        timer.Tick += (_, _) => { timer.Stop(); action(); };
        timer.Start();
    }

    public void Dispose() => _http.Dispose();
}
