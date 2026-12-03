using System;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using System.Windows;

namespace Buffet;

/// <summary>
/// Removes Buffet. Opened by "Buffet.exe --uninstall", which is what Windows runs from Installed apps,
/// and by the Remove Buffet link in Buffet's window. The apps stay unless you ask for them to go too.
/// </summary>
public partial class UninstallWindow : Window
{
    private readonly Hub _hub;

    public UninstallWindow(Hub hub)
    {
        _hub = hub;
        InitializeComponent();
        Palette.MatchTitleBar(this);

        var installed = hub.Apps.Where(a => a.Installed).Select(a => a.Name).ToList();
        var list = installed.Count switch
        {
            0 => "",
            1 => installed[0],
            _ => string.Join(", ", installed.Take(installed.Count - 1)) + " and " + installed[^1],
        };
        if (installed.Count == 0)
        {
            Detail.Text = "Buffet's shortcut, its entry in Installed apps and the files it downloaded are deleted.";
            AppsGroup.Visibility = Visibility.Collapsed;
        }
        else
        {
            Detail.Text = installed.Count == 1
                ? $"{list} keeps working without it, but Buffet won't install its updates any more."
                : $"{list} keep working without it, but Buffet won't install their updates any more.";
            AppsHint.Text = $"Closes and deletes {list}. Settings and data stay on this PC.";
        }
        Loaded += (_, _) => KeepButton.Focus();
    }

    private void Keep_Click(object sender, RoutedEventArgs e) => Close();

    private async void Remove_Click(object sender, RoutedEventArgs e)
    {
        RemoveButton.IsEnabled = KeepButton.IsEnabled = AppsSwitch.IsEnabled = false;
        Status.Visibility = Visibility.Visible;

        Status.Text = "Closing Buffet";
        await CloseRunningBuffet();

        if (AppsSwitch.IsChecked == true)
        {
            foreach (var app in _hub.Apps.Where(a => a.Installed).ToList())
            {
                Status.Text = $"Removing {app.Name}";
                await _hub.RemoveAsync(app);
                Registration.UnregisterApp(app.Info);
            }
        }

        Status.Text = "Removing Buffet";
        Registration.UnregisterSelf();
        try { Directory.Delete(Settings.CacheFolder, recursive: true); } catch { }
        Log.Write("Removed Buffet.");
        DeleteSelfAfterExit();
        Close();
    }

    /// <summary>The copy in the tray holds files open and would put its entries back, so it quits first.</summary>
    private static async Task CloseRunningBuffet()
    {
        if (!EventWaitHandle.TryOpenExisting(@"Local\Buffet.Quit", out var quit)) return;
        using (quit) quit.Set();
        for (var i = 0; i < 50 && Mutex.TryOpenExisting(@"Local\Buffet.SingleInstance", out var m); i++)
        {
            m.Dispose();
            await Task.Delay(100);
        }
    }

    /// <summary>
    /// A running exe can't delete itself, so a hidden command prompt waits a moment and does it.
    /// The whole folder goes only when it's Buffet's own folder under Programs.
    /// </summary>
    private static void DeleteSelfAfterExit()
    {
#if !DEBUG
        if (Environment.ProcessPath is not { } exe) return;
        var folder = Path.GetDirectoryName(exe)!;
        var own = Path.Combine(Settings.ProgramsFolder, "Buffet");
        var target = string.Equals(Path.GetFullPath(folder), Path.GetFullPath(own), StringComparison.OrdinalIgnoreCase)
            ? $"rmdir /s /q \"{folder}\""
            : $"del /f /q \"{exe}\"";
        Process.Start(new ProcessStartInfo("cmd.exe", $"/c ping 127.0.0.1 -n 3 > nul & {target}")
        {
            CreateNoWindow = true,
            UseShellExecute = false,
            WorkingDirectory = Path.GetTempPath(),
        })?.Dispose();
#endif
    }
}
