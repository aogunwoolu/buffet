using System;
using System.ComponentModel;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using Microsoft.Win32;

namespace Buffet;

public partial class MainWindow : Window
{
    private readonly App _app = App.Current;
    private AppState? _shown;

    public MainWindow()
    {
        InitializeComponent();
        Palette.MatchTitleBar(this);

        var s = _app.Settings;
        CheckSwitch.IsChecked = s.CheckForUpdates;
        InstallSwitch.IsChecked = s.InstallUpdates;
        StartupSwitch.IsChecked = s.StartWithWindows;
        VersionText.Text = $"Buffet {Hub.Current}.";

        AppList.ItemsSource = _app.Hub.Apps;
        AppList.SelectedItem = _app.Hub.Apps.FirstOrDefault(a => a.UpdateAvailable) ?? _app.Hub.Apps.FirstOrDefault();
#if DEBUG
        // Development aid: BUFFET_PREVIEW_APP=<id> opens the window on that app.
        if (_app.Hub.Apps.FirstOrDefault(a => a.Info.Id == Environment.GetEnvironmentVariable("BUFFET_PREVIEW_APP")) is { } preview)
            AppList.SelectedItem = preview;
        // BUFFET_PREVIEW_HEIGHT=<px> opens the window that tall, to see a whole app page at once.
        if (double.TryParse(Environment.GetEnvironmentVariable("BUFFET_PREVIEW_HEIGHT"), out var tall)) Height = tall;
        // BUFFET_PREVIEW_SCROLL=<px> scrolls the app page down that far once it's shown.
        if (double.TryParse(Environment.GetEnvironmentVariable("BUFFET_PREVIEW_SCROLL"), out var down))
            ContentRendered += (_, _) => DetailScroll.ScrollToVerticalOffset(down);
#endif

        _app.Hub.Changed += Refresh;
        Refresh();
    }

    public void Select(AppState app)
    {
        AppList.SelectedItem = app;
        AppList.ScrollIntoView(app);
    }

    private void Refresh()
    {
        var hub = _app.Hub;
        var (headline, detail) = Summary.Describe(hub);
        SetText(Headline, headline);
        SetText(Detail, detail);
        UpdateAllButton.Visibility = hub.UpdateCount > 1 ? Visibility.Visible : Visibility.Collapsed;
        UpdateAllButton.IsEnabled = hub.Apps.All(a => !a.Busy);
        InstallSwitch.IsEnabled = CheckSwitch.IsChecked == true;

        // Buffet's own version line: offer what comes next.
        if (hub.Self.Local.NeedsRestart) SelfLinkText.Text = "Restart to finish updating";
        else if (hub.SelfUpdateAvailable) SelfLinkText.Text = $"Update to {hub.Self.Release!.Version}";
        else if (hub.Self.Busy) SelfLinkText.Text = "Updating";
        else SelfLinkText.Text = hub.Checking ? "Checking" : "Check now";
        SelfLink.IsEnabled = !hub.Checking && !hub.Self.Busy;

        RefreshDetail();
    }

    private void AppList_SelectionChanged(object sender, SelectionChangedEventArgs e)
    {
        if (_shown is not null) _shown.PropertyChanged -= Shown_PropertyChanged;
        _shown = AppList.SelectedItem as AppState;
        if (_shown is not null) _shown.PropertyChanged += Shown_PropertyChanged;
        DetailPane.DataContext = _shown;
        ConfirmPanel.Visibility = Visibility.Collapsed;
        Actions.Visibility = Visibility.Visible;
        DetailScroll.ScrollToTop();
        RefreshDetail();
    }

    private void Shown_PropertyChanged(object? sender, PropertyChangedEventArgs e) => RefreshDetail();

    private void RefreshDetail()
    {
        if (_shown is not { } a)
        {
            DetailPane.Visibility = Visibility.Hidden;
            return;
        }
        DetailPane.Visibility = Visibility.Visible;

        string primary;
        var canPrimary = !a.Busy;
        if (!a.Installed)
        {
            primary = $"Install {a.Name}";
            canPrimary &= a.Lookup != LookupResult.NoReleases;
        }
        else if (a.UpdateAvailable) primary = $"Update to {a.Release!.Version}";
        else if (a.Local.NeedsRestart) primary = $"Restart {a.Name}";
        else primary = $"Open {a.Name}";

        PrimaryButton.Content = primary;
        PrimaryButton.IsEnabled = canPrimary;

        // Open sits beside the main button only when the main button does something else.
        OpenButton.Content = $"Open {a.Name}";
        OpenButton.Visibility = a.Installed && (a.UpdateAvailable || a.Local.NeedsRestart) ? Visibility.Visible : Visibility.Collapsed;
        OpenButton.IsEnabled = !a.Busy;
        NotesButton.Visibility = a.Release is not null ? Visibility.Visible : Visibility.Collapsed;
        FolderButton.Visibility = RemoveButton.Visibility = a.Installed ? Visibility.Visible : Visibility.Collapsed;
        RemoveButton.IsEnabled = !a.Busy;

        var showProgress = a.Busy && a.Progress >= 0;
        ProgressTrack.Visibility = showProgress ? Visibility.Visible : Visibility.Collapsed;
        if (showProgress) ProgressFill.Width = ProgressTrack.Width * Math.Clamp(a.Progress, 0, 1);

        FindLine.Visibility = !a.Installed && !a.Busy ? Visibility.Visible : Visibility.Collapsed;
        FindPrompt.Text = $"Already have {a.Name}? ";
        FindLinkText.Text = $"Find {a.Info.ExeName}";

        ShotFrame.Visibility = a.Screenshot is null ? Visibility.Collapsed : Visibility.Visible;
        WebsiteButton.Visibility = a.Info.Website is null ? Visibility.Collapsed : Visibility.Visible;
        NewsSection.Visibility = a.Info.News.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        FeaturesSection.Visibility = a.Info.Features.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
        KeysSection.Visibility = a.Info.Keys.Count > 0 ? Visibility.Visible : Visibility.Collapsed;
    }

    private static void SetText(TextBlock block, string text)
    {
        if (block.Text != text) block.Text = text;
    }

    // Actions

    private async void Primary_Click(object sender, RoutedEventArgs e)
    {
        if (_shown is not { } a) return;
        if (!a.Installed || a.UpdateAvailable) await _app.Hub.InstallAsync(a);
        else if (a.Local.NeedsRestart) await _app.Hub.RestartAsync(a);
        else _app.Hub.Open(a);
    }

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        if (_shown is { } a) _app.Hub.Open(a);
    }

    private void Notes_Click(object sender, RoutedEventArgs e)
    {
        if (_shown?.Release is { } r) _app.OpenUrl(r.Page);
    }

    private void Website_Click(object sender, RoutedEventArgs e)
    {
        // The catalogue comes from GitHub, so only ever hand the shell a web address.
        if (_shown?.Info.Website is { } url && Uri.TryCreate(url, UriKind.Absolute, out var uri) && uri.Scheme == Uri.UriSchemeHttps)
            _app.OpenUrl(uri.AbsoluteUri);
    }

    private void Folder_Click(object sender, RoutedEventArgs e)
    {
        if (_shown?.Local.Path is { } path)
            Process.Start(new ProcessStartInfo("explorer.exe", $"/select,\"{path}\"") { UseShellExecute = true });
    }

    private void Remove_Click(object sender, RoutedEventArgs e)
    {
        if (_shown is not { } a) return;
        ConfirmText.Text = a.Local.Running
            ? $"Remove {a.Name}? It's running, so it'll be closed first. Its settings and data stay on this PC."
            : $"Remove {a.Name}? Its settings and data stay on this PC.";
        ConfirmRemoveButton.Content = $"Remove {a.Name}";
        Actions.Visibility = Visibility.Collapsed;
        ConfirmPanel.Visibility = Visibility.Visible;
        ConfirmRemoveButton.Focus();
    }

    private async void ConfirmRemove_Click(object sender, RoutedEventArgs e)
    {
        ConfirmPanel.Visibility = Visibility.Collapsed;
        Actions.Visibility = Visibility.Visible;
        if (_shown is { } a) await _app.Hub.RemoveAsync(a);
    }

    private void KeepIt_Click(object sender, RoutedEventArgs e)
    {
        ConfirmPanel.Visibility = Visibility.Collapsed;
        Actions.Visibility = Visibility.Visible;
    }

    private void Find_Click(object sender, RoutedEventArgs e)
    {
        if (_shown is not { } a) return;
        var dialog = new OpenFileDialog
        {
            Title = $"Find {a.Info.ExeName}",
            Filter = $"{a.Name}|{a.Info.ExeName}",
            FileName = a.Info.ExeName,
        };
        if (dialog.ShowDialog(this) != true) return;
        if (!_app.Hub.Adopt(a, dialog.FileName))
        {
            a.Error = $"That isn't {a.Info.ExeName}.";
            a.Changed();
        }
    }

    private async void UpdateAll_Click(object sender, RoutedEventArgs e)
    {
        foreach (var a in _app.Hub.Apps.Where(x => x.UpdateAvailable).ToList())
            await _app.Hub.InstallAsync(a);
    }

    private async void SelfLink_Click(object sender, RoutedEventArgs e)
    {
        var hub = _app.Hub;
        if (hub.Self.Local.NeedsRestart) _app.RestartSelf();
        else if (hub.SelfUpdateAvailable)
        {
            if (await hub.InstallAsync(hub.Self)) _app.RestartSelf();
        }
        else await hub.CheckAsync(automatic: false);
    }

    private void SettingSwitch_Click(object sender, RoutedEventArgs e)
    {
        _app.Settings.CheckForUpdates = CheckSwitch.IsChecked == true;
        _app.Settings.InstallUpdates = InstallSwitch.IsChecked == true;
        _app.Settings.StartWithWindows = StartupSwitch.IsChecked == true;
        InstallSwitch.IsEnabled = _app.Settings.CheckForUpdates;
        _app.SaveSettings();
    }

    private void OpenLog_Click(object sender, RoutedEventArgs e)
    {
        if (File.Exists(Log.FilePath))
            Process.Start(new ProcessStartInfo(Log.FilePath) { UseShellExecute = true });
    }

    /// <summary>The same window Windows opens from Installed apps, in its own process so it can remove this one.</summary>
    private void RemoveBuffet_Click(object sender, RoutedEventArgs e)
    {
        if (Environment.ProcessPath is { } exe) Local.Launch(exe, "--uninstall");
    }

    /// <summary>Rounds the screenshot's corners to match its frame. Border doesn't clip what's inside it.</summary>
    private void Shot_SizeChanged(object sender, SizeChangedEventArgs e) =>
        Shot.Clip = new RectangleGeometry(new Rect(e.NewSize), 7, 7);

    // Closing the window really closes it (Buffet keeps running in the tray) so its memory can be released.
    protected override void OnClosed(EventArgs e)
    {
        _app.Hub.Changed -= Refresh;
        if (_shown is not null) _shown.PropertyChanged -= Shown_PropertyChanged;
        base.OnClosed(e);
    }
}
