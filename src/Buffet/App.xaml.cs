using System;
using System.IO;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Threading;
using Microsoft.Win32;
using Forms = System.Windows.Forms;

namespace Buffet;

public partial class App : Application
{
#if DEBUG
    // Development aid: BUFFET_INSTANCE=<name> runs a second copy beside your normal one, for screenshots.
    private static readonly string Instance = Environment.GetEnvironmentVariable("BUFFET_INSTANCE") is { Length: > 0 } i ? "." + i : "";
#else
    private const string Instance = "";
#endif
    private static readonly string InstanceMutexName = @"Local\Buffet.SingleInstance" + Instance;
    private static readonly string ShowEventName = @"Local\Buffet.Show" + Instance;
    private static readonly string QuitEventName = @"Local\Buffet.Quit" + Instance;

    private Mutex? _instanceMutex;
    private bool _ownsMutex;
    private Forms.NotifyIcon? _tray;
    private MainWindow? _window;
    private TrayFlyout? _flyout;
    private DateTime _flyoutClosedAt;
    private DispatcherTimer? _probe;

    public Settings Settings { get; private set; } = new();
    public Hub Hub { get; private set; } = null!;
    public bool IsQuitting { get; private set; }

    public static new App Current => (App)Application.Current;

    protected override void OnStartup(StartupEventArgs e)
    {
        base.OnStartup(e);

        if (e.Args.Contains("--uninstall"))
        {
            // Runs beside the copy in the tray, which it asks to quit if you go ahead.
            Palette.Apply(Resources);
            Settings = Settings.Load();
            Hub = new Hub(Settings);
            var window = new UninstallWindow(Hub);
            window.Closed += (_, _) => Shutdown();
            window.Show();
            return;
        }

        _instanceMutex = new Mutex(true, InstanceMutexName, out _ownsMutex);
        if (!_ownsMutex && e.Args.Contains("--handover"))
        {
            // Started by an older copy that's on its way out (after an update or the first-run move). Wait for it.
            try { _ownsMutex = _instanceMutex.WaitOne(TimeSpan.FromSeconds(15)); }
            catch (AbandonedMutexException) { _ownsMutex = true; }
        }
        if (!_ownsMutex)
        {
            // Already running: ask that copy to show its window, then leave.
            try { EventWaitHandle.OpenExisting(ShowEventName).Set(); } catch { }
            Shutdown();
            return;
        }

#if !DEBUG
        if (MoveIntoPlace(e.Args)) { Shutdown(); return; }
#endif

        Listen(ShowEventName, ShowWindow);
        Listen(QuitEventName, Quit);

        Settings = Settings.Load();
        ApplyStartup();
        Registration.RegisterSelf();
        if (Environment.ProcessPath is { } exe) Installer.CleanUp(Path.GetDirectoryName(exe)!, Path.GetFileName(exe));

        Hub = new Hub(Settings);
        Hub.Changed += UpdateTray;
        Hub.Notify += text => _tray?.ShowBalloonTip(8000, "Buffet", text, Forms.ToolTipIcon.None);
        ScheduleChecks();

        Palette.Apply(Resources);
        CreateTray();
        SystemEvents.UserPreferenceChanged += (_, _) => Dispatcher.BeginInvoke(() =>
        {
            Palette.Apply(Resources);
            UpdateTray();
        });

        _probe = new DispatcherTimer { Interval = TimeSpan.FromSeconds(3) };
        _probe.Tick += (_, _) => Hub.RefreshLocal();

#if DEBUG
        // Development aid: BUFFET_PREVIEW_FLYOUT=1 opens the tray menu near the bottom-right corner on launch.
        if (Environment.GetEnvironmentVariable("BUFFET_PREVIEW_FLYOUT") == "1")
        {
            var area = Forms.Screen.PrimaryScreen!.WorkingArea;
            ToggleFlyout(new System.Drawing.Point(area.Right - 120, area.Bottom));
            return;
        }
#endif
        if (!e.Args.Contains("--background")) ShowWindow();
        else ScheduleTrim();
    }

    private void Listen(string name, Action action)
    {
        var handle = new EventWaitHandle(false, EventResetMode.AutoReset, name);
        new Thread(() =>
        {
            while (handle.WaitOne()) Dispatcher.BeginInvoke(action);
        }) { IsBackground = true }.Start();
    }

    /// <summary>
    /// Run from somewhere like Downloads, Buffet copies itself to its own folder under Programs, adds itself to
    /// the Start menu and hands over to that copy, so the file you downloaded can be deleted.
    /// </summary>
    private bool MoveIntoPlace(string[] args)
    {
        if (Environment.ProcessPath is not { } exe) return false;
        // A copy that winget, Scoop or Chocolatey put in place stays where it is: the package manager owns it.
        if (PackageManaged.Is(exe)) return false;
        var target = Path.Combine(Settings.ProgramsFolder, "Buffet", "Buffet.exe");
        if (string.Equals(Path.GetFullPath(exe), Path.GetFullPath(target), StringComparison.OrdinalIgnoreCase)) return false;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(target)!);
            if (!File.Exists(target) || (Local.FileVersion(target) ?? new Version()) < Hub.Current)
                File.Copy(exe, target, overwrite: true);
            ShellLink.Create("Buffet", target, "Installs and updates Toastie, Brisket, Chowder and the rest");
            Log.Write($"Moved from {exe} to {target}.");
        }
        catch (Exception e)
        {
            // Can't copy (a locked or read-only folder): run from where we are instead.
            Log.Write($"Couldn't move to {target}: {e.Message}. Running from {exe}.");
            return false;
        }
        ReleaseInstance();
        return Local.Launch(target, string.Join(' ', args.Append("--handover")));
    }

    // Update checks

    private void ScheduleChecks()
    {
        // Soon after start, then every few hours. GitHub is only asked once a day unless you press Check now.
        var first = Hub.KnowsReleases ? TimeSpan.FromSeconds(30) : TimeSpan.FromSeconds(2);
        var timer = new DispatcherTimer { Interval = first };
        timer.Tick += async (_, _) =>
        {
            timer.Interval = TimeSpan.FromHours(6);
            // Once a day, or at every 6-hour tick while an app has no release yet, so a new app shows up the day it ships.
            var waiting = Hub.Apps.Any(a => a.Lookup == LookupResult.NoReleases);
            if (!Settings.CheckForUpdates || (Hub.KnowsReleases && !waiting && DateTime.Now - Settings.LastCheck < TimeSpan.FromHours(20))) return;
            await Hub.CheckAsync(automatic: true);
            // Buffet updated itself: restart into the new version while nobody's looking at it.
            if (Hub.Self.Local.NeedsRestart && _window is null && _flyout is null) RestartSelf();
        };
        timer.Start();
    }

    public void SaveSettings()
    {
        Settings.Save();
        ApplyStartup();
        Hub.RefreshLocal();
        Hub.SyncRegistration();
    }

    private void ApplyStartup()
    {
#if !DEBUG
        // Debug builds leave the Run key alone, so testing never makes a bin folder start at login.
        StartupEntry.Set("Buffet", Settings.StartWithWindows ? Environment.ProcessPath : null);
#endif
    }

    public void RestartSelf()
    {
        if (Environment.ProcessPath is not { } exe) return;
        Log.Write("Restarting into the new version.");
        ReleaseInstance();
        if (Local.Launch(exe, _window is null ? "--background --handover" : "--handover")) Quit();
    }

    public void OpenUrl(string url) =>
        System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(url) { UseShellExecute = true });

    // Tray

    private void CreateTray()
    {
        _tray = new Forms.NotifyIcon { Visible = true };
        // Left or right click opens Buffet's own menu; double-click opens the window.
        _tray.MouseUp += (_, args) =>
        {
            if (args.Button is Forms.MouseButtons.Left or Forms.MouseButtons.Right)
                ToggleFlyout(Forms.Cursor.Position);
        };
        _tray.MouseDoubleClick += (_, _) => { _flyout?.Close(); ShowWindow(); };
        _tray.BalloonTipClicked += (_, _) => ShowWindow();
        UpdateTray();
    }

    private void UpdateTray()
    {
        if (_tray is null) return;
        var updates = Hub.UpdateCount;
        // Only touch the tray when something changed; every update makes the shell redraw the icon.
        var icon = IconStore.Tray(updates > 0);
        if (!ReferenceEquals(_tray.Icon, icon)) _tray.Icon = icon;
        var text = "Buffet: " + Summary.Short(Hub);
        if (text.Length > 127) text = text[..126] + "…";
        if (_tray.Text != text) _tray.Text = text;
    }

    private void ToggleFlyout(System.Drawing.Point at)
    {
        if (_flyout is not null) { _flyout.Close(); return; }
        // Clicking the tray icon while the menu is open first closes it (it loses focus); don't reopen it straight away.
        if ((DateTime.UtcNow - _flyoutClosedAt).TotalMilliseconds < 300) return;

        _flyout = new TrayFlyout(at);
        _flyout.Closed += (_, _) =>
        {
            _flyout = null;
            _flyoutClosedAt = DateTime.UtcNow;
            UpdateProbe();
            if (_window is null && !IsQuitting) ScheduleTrim();
        };
        _flyout.Show();
        UpdateProbe();
    }

    public void OpenMainWindow(AppState? select = null)
    {
        ShowWindow();
        if (select is not null) _window?.Select(select);
    }

    private void ShowWindow()
    {
        if (_window is null)
        {
            _window = new MainWindow();
            _window.Closed += (_, _) =>
            {
                _window = null;
                UpdateProbe();
                if (!IsQuitting) ScheduleTrim();
            };
        }
        if (!_window.IsVisible) _window.Show();
        if (_window.WindowState == WindowState.Minimized) _window.WindowState = WindowState.Normal;
        _window.Activate();
        UpdateProbe();
    }

    /// <summary>Watch for apps starting and stopping only while there's a window to show it in.</summary>
    private void UpdateProbe()
    {
        if (_probe is null) return;
        var want = _window is not null || _flyout is not null;
        if (want && !_probe.IsEnabled) { Hub.RefreshLocal(); _probe.Start(); }
        else if (!want) _probe.Stop();
    }

    public void Quit()
    {
        if (IsQuitting) return;
        IsQuitting = true;
        _flyout?.Close();
        _window?.Close();
        Shutdown();
    }

    private void ReleaseInstance()
    {
        if (!_ownsMutex) return;
        _ownsMutex = false;
        try { _instanceMutex?.ReleaseMutex(); } catch { }
    }

    protected override void OnExit(ExitEventArgs e)
    {
        if (_tray is not null) { _tray.Visible = false; _tray.Dispose(); }
        Hub?.Dispose();
        ReleaseInstance();
        _instanceMutex?.Dispose();
        base.OnExit(e);
    }

    /// <summary>Once nothing is on screen, hand unused memory back to Windows so the tray app stays small.</summary>
    private void ScheduleTrim() =>
        Dispatcher.BeginInvoke(() =>
        {
            var settle = new DispatcherTimer { Interval = TimeSpan.FromSeconds(5) };
            settle.Tick += (_, _) =>
            {
                settle.Stop();
                if (_window is not null || _flyout is not null) return;
                GC.Collect();
                GC.WaitForPendingFinalizers();
                GC.Collect();
                using var self = System.Diagnostics.Process.GetCurrentProcess();
                SetProcessWorkingSetSize(self.Handle, -1, -1);
            };
            settle.Start();
        }, DispatcherPriority.ApplicationIdle);

    [System.Runtime.InteropServices.DllImport("kernel32.dll")]
    private static extern bool SetProcessWorkingSetSize(IntPtr process, nint min, nint max);
}
