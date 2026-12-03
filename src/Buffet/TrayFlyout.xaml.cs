using System;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Input;
using System.Windows.Interop;
using System.Windows.Media;

namespace Buffet;

/// <summary>
/// The menu that opens from the tray icon. Created on demand and closed (not hidden) when it loses focus,
/// so it costs nothing while you're not looking at it.
/// </summary>
public partial class TrayFlyout : Window
{
    private readonly App _app = App.Current;
    private readonly System.Drawing.Point _anchor; // cursor position in physical pixels

    public TrayFlyout(System.Drawing.Point anchor)
    {
        _anchor = anchor;
        InitializeComponent();
        // Start off-screen; it's moved into place once its height is known.
        WindowStartupLocation = WindowStartupLocation.Manual;
        Left = -10000; Top = -10000;
        AppRows.ItemsSource = _app.Hub.Apps;
        _app.Hub.Changed += Refresh;
        Refresh();
    }

    protected override void OnSourceInitialized(EventArgs e)
    {
        base.OnSourceInitialized(e);
        // Native Windows 11 rounded corners, without the cost of a transparent window.
        var hwnd = new WindowInteropHelper(this).Handle;
        var round = 2; // DWMWCP_ROUND
        DwmSetWindowAttribute(hwnd, 33, ref round, sizeof(int));
    }

    protected override void OnContentRendered(EventArgs e)
    {
        base.OnContentRendered(e);
        PlaceNearTray();
        Activate();
    }

    private void PlaceNearTray()
    {
        var dpi = VisualTreeHelper.GetDpi(this);
        var work = SystemParameters.WorkArea; // device-independent units
        var x = _anchor.X / dpi.DpiScaleX - ActualWidth / 2;
        var y = _anchor.Y / dpi.DpiScaleY - ActualHeight - 12;
        const double margin = 12;
        Left = Math.Clamp(x, work.Left + margin, work.Right - ActualWidth - margin);
        Top = Math.Clamp(y, work.Top + margin, work.Bottom - ActualHeight - margin);
    }

    private void Refresh()
    {
        var hub = _app.Hub;
        var (headline, detail) = Summary.Describe(hub);
        SummaryText.Text = headline == "Up to date" ? detail : $"{headline}. {detail}";

        var updates = hub.UpdateCount;
        UpdateRow.Visibility = updates > 0 ? Visibility.Visible : Visibility.Collapsed;
        UpdateLabel.Text = updates == 1 ? "Install 1 update" : $"Install {updates} updates";
        UpdateRow.IsEnabled = hub.Apps.All(a => !a.Busy);

        CheckNote.Text = hub.Checking ? "Checking" : Summary.Checked(hub).TrimEnd('.').Replace("Checked ", "");
        CheckRow.IsEnabled = !hub.Checking;
    }

    private void AppRow_Click(object sender, RoutedEventArgs e)
    {
        if ((sender as FrameworkElement)?.Tag is not AppState app) return;
        Close();
        if (app.Installed && !app.UpdateAvailable) _app.Hub.Open(app);
        else _app.OpenMainWindow(app);
    }

    private async void Update_Click(object sender, RoutedEventArgs e)
    {
        foreach (var a in _app.Hub.Apps.Where(x => x.UpdateAvailable).ToList())
            await _app.Hub.InstallAsync(a);
    }

    private async void Check_Click(object sender, RoutedEventArgs e) => await _app.Hub.CheckAsync(automatic: false);

    private void Open_Click(object sender, RoutedEventArgs e)
    {
        Close();
        _app.OpenMainWindow();
    }

    private void Quit_Click(object sender, RoutedEventArgs e)
    {
        Close();
        _app.Quit();
    }

    protected override void OnDeactivated(EventArgs e)
    {
        base.OnDeactivated(e);
        if (IsVisible) Close();
    }

    protected override void OnKeyDown(KeyEventArgs e)
    {
        if (e.Key == Key.Escape) Close();
        else if (e.Key is Key.Down or Key.Up)
        {
            // Up and Down move between rows, like a menu.
            (Keyboard.FocusedElement as UIElement ?? this).MoveFocus(new TraversalRequest(
                e.Key == Key.Down ? FocusNavigationDirection.Next : FocusNavigationDirection.Previous));
            e.Handled = true;
        }
        base.OnKeyDown(e);
    }

    protected override void OnClosed(EventArgs e)
    {
        _app.Hub.Changed -= Refresh;
        base.OnClosed(e);
    }

    [DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(IntPtr hwnd, int attribute, ref int value, int size);
}
