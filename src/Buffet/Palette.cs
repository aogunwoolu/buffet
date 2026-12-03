using System.Windows;
using System.Windows.Media;
using Microsoft.Win32;

namespace Buffet;

/// <summary>Monochrome colours for light and dark mode, plus the dot-grid canvas brush. Same values as Brisket.</summary>
public static class Palette
{
    public static bool IsDark()
    {
#if DEBUG
        // Development aid: BUFFET_PREVIEW_THEME=light|dark overrides the system setting in Debug builds.
        var preview = System.Environment.GetEnvironmentVariable("BUFFET_PREVIEW_THEME");
        if (preview is "light") return false;
        if (preview is "dark") return true;
#endif
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("AppsUseLightTheme") is int v && v == 0;
    }

    public static void Apply(ResourceDictionary resources)
    {
        var dark = IsDark();
        // Keep the built-in Windows 11 controls (drop-downs, menus) on the same light/dark mode as the palette.
        Application.Current.ThemeMode = dark ? ThemeMode.Dark : ThemeMode.Light;

        if (SystemParameters.HighContrast)
        {
            // High contrast: hand every token to the system colours the person picked.
            resources["Paper"] = SystemColors.WindowBrush;
            resources["Surface"] = SystemColors.WindowBrush;
            resources["Ink"] = SystemColors.WindowTextBrush;
            resources["Ink2"] = SystemColors.WindowTextBrush;
            resources["Ink3"] = SystemColors.GrayTextBrush;
            resources["Line"] = SystemColors.GrayTextBrush;
            resources["Selected"] = SystemColors.HighlightBrush;
            resources["DotCanvas"] = SystemColors.WindowBrush;
            resources["CanvasFade"] = Brushes.Transparent;
            return;
        }

        Set(resources, "Paper",   dark ? "#121212" : "#F4F4F4");
        Set(resources, "Surface", dark ? "#1A1A1A" : "#FFFFFF");
        Set(resources, "Line",    dark ? "#2C2C2C" : "#E2E2E2");
        Set(resources, "Ink",     dark ? "#F2F2F2" : "#111111");
        Set(resources, "Ink2",    dark ? "#A6A6A6" : "#5E5E5E");
        Set(resources, "Ink3",    dark ? "#6E6E6E" : "#8C8C8C");
        resources["Selected"] = resources["Ink"];
        resources["DotCanvas"] = DotGrid(dark ? "#0D0D0D" : "#FAFAFA", dark ? "#2E2E2E" : "#D3D3D3");
        resources["CanvasFade"] = Fade(dark ? "#000000" : "#FAFAFA");
    }

    /// <summary>
    /// Gives a window's title bar the same light or dark as the palette. Windows otherwise follows its own
    /// setting, which can leave a dark title bar on a light window.
    /// </summary>
    public static void MatchTitleBar(Window window)
    {
        void Set()
        {
            var hwnd = new System.Windows.Interop.WindowInteropHelper(window).Handle;
            var dark = IsDark() ? 1 : 0;
            DwmSetWindowAttribute(hwnd, 20 /* DWMWA_USE_IMMERSIVE_DARK_MODE */, ref dark, sizeof(int));
            // Redraw the frame now rather than at the next activation.
            SetWindowPos(hwnd, System.IntPtr.Zero, 0, 0, 0, 0, 0x0001 | 0x0002 | 0x0004 | 0x0010 | 0x0020);
        }
        window.ThemeMode = IsDark() ? ThemeMode.Dark : ThemeMode.Light;
        // WPF's own theme sets the title bar from the Windows setting when the window is created, so this runs after it.
        window.SourceInitialized += (_, _) => Set();
        window.ContentRendered += (_, _) => Set();
    }

    [System.Runtime.InteropServices.DllImport("dwmapi.dll")]
    private static extern int DwmSetWindowAttribute(System.IntPtr hwnd, int attribute, ref int value, int size);

    [System.Runtime.InteropServices.DllImport("user32.dll")]
    private static extern bool SetWindowPos(System.IntPtr hwnd, System.IntPtr after, int x, int y, int cx, int cy, uint flags);

    private static void Set(ResourceDictionary r, string key, string hex)
    {
        var brush = new SolidColorBrush((Color)ColorConverter.ConvertFromString(hex));
        brush.Freeze();
        r[key] = brush;
    }

    /// <summary>A tiled brush: one dot per 18 px cell. Tiling is done by the compositor, so it's free to draw.</summary>
    private static Brush DotGrid(string background, string dot)
    {
        const double cell = 18;
        var bg = (Color)ColorConverter.ConvertFromString(background);
        var fg = (Color)ColorConverter.ConvertFromString(dot);

        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(bg), null, new RectangleGeometry(new Rect(0, 0, cell, cell))));
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(fg), null, new EllipseGeometry(new Point(cell / 2, cell / 2), 1.1, 1.1)));

        var brush = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile,
            Viewport = new Rect(0, 0, cell, cell),
            ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, cell, cell),
            ViewboxUnits = BrushMappingMode.Absolute,
            Stretch = Stretch.None,
        };
        RenderOptions.SetCachingHint(brush, CachingHint.Cache);
        brush.Freeze();
        return brush;
    }

    /// <summary>A soft vignette laid over the dot grid so the dots fade out toward the edges.</summary>
    private static Brush Fade(string edge)
    {
        var c = (Color)ColorConverter.ConvertFromString(edge);
        var brush = new RadialGradientBrush
        {
            Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.62, RadiusY = 0.62,
        };
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(0, c.R, c.G, c.B), 0.42));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(150, c.R, c.G, c.B), 0.78));
        brush.GradientStops.Add(new GradientStop(Color.FromArgb(255, c.R, c.G, c.B), 1.0));
        brush.Freeze();
        return brush;
    }
}
