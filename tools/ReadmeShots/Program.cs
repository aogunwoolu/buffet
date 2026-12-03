// Makes the pictures in docs/readme from a real, running Buffet.
//
//   dotnet build src/Buffet -o %TEMP%\buffet-shots
//   dotnet run --project tools/ReadmeShots -- %TEMP%\buffet-shots\Buffet.exe docs\readme
//
// It starts a Debug copy of Buffet in light and dark (BUFFET_INSTANCE keeps it apart from your own copy),
// captures its windows with PrintWindow, steps through the apps with UI Automation for the GIF, and lays
// everything on the same dot canvas the app draws.

using System.Diagnostics;
using System.IO;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using ReadmeShots;

static class Shots
{
    [STAThread]
    static void Main(string[] args)
    {
        SetProcessDpiAwarenessContext(-4); // per-monitor v2, so captures are full size
        var exe = Path.GetFullPath(args[0]);
        var outDir = Path.GetFullPath(args[1]);
        var icon = new BitmapImage(new Uri(Path.Combine(outDir, "..", "icon.png")));
        Directory.CreateDirectory(outDir);

        foreach (var dark in new[] { false, true })
        {
            var t = dark ? "dark" : "light";
            var theme = new Theme(dark);

            // The window, stepping through the apps.
            var frames = new List<BitmapSource>();
            using (var p = Launch(exe, t, flyout: false))
            {
                var hwnd = WaitForWindow(p);
                Thread.Sleep(2500);
                var list = AutomationElement.FromHandle(hwnd).FindFirst(TreeScope.Descendants,
                    new PropertyCondition(AutomationElement.ControlTypeProperty, ControlType.List));
                var items = list.FindAll(TreeScope.Children, System.Windows.Automation.Condition.TrueCondition);
                for (var i = 0; i < items.Count; i++)
                {
                    ((SelectionItemPattern)items[i].GetCurrentPattern(SelectionItemPattern.Pattern)).Select();
                    Thread.Sleep(700);
                    frames.Add(Capture(hwnd));
                }
                p.Kill();
            }

            var chowder = frames[^1];
            Save(OnCanvas(chowder, theme, 48), Path.Combine(outDir, $"window-{t}.png"));
            Save(Banner(chowder, icon, theme), Path.Combine(outDir, $"banner-{t}.png"));

            // A smaller GIF of the same window as you click through the apps.
            var gifFrames = frames.Select(f => Scale(OnCanvas(f, theme, 40), 0.72)).ToList();
            WriteGif(gifFrames, Path.Combine(outDir, $"browse-{t}.gif"), 2200);

            using (var p = Launch(exe, t, flyout: true))
            {
                var hwnd = WaitForWindow(p);
                Thread.Sleep(2500);
                Save(OnCanvas(Capture(hwnd), theme, 48), Path.Combine(outDir, $"flyout-{t}.png"));
                p.Kill();
            }
            Console.WriteLine($"{t}: done");
        }
    }

    sealed record Theme(bool Dark)
    {
        public Color Canvas => Hex(Dark ? "#0D0D0D" : "#FAFAFA");
        public Color Dot => Hex(Dark ? "#2E2E2E" : "#D3D3D3");
        public Color Edge => Hex(Dark ? "#000000" : "#FAFAFA");
        public Color Line => Hex(Dark ? "#2C2C2C" : "#E2E2E2");
        public Color Ink => Hex(Dark ? "#F2F2F2" : "#111111");
        public Color Ink2 => Hex(Dark ? "#A6A6A6" : "#5E5E5E");
    }

    static Color Hex(string s) => (Color)ColorConverter.ConvertFromString(s);

    // Capturing

    static Process Launch(string exe, string theme, bool flyout)
    {
        var info = new ProcessStartInfo(exe) { UseShellExecute = false };
        info.Environment["BUFFET_INSTANCE"] = "readme";
        info.Environment["BUFFET_PREVIEW_THEME"] = theme;
        if (flyout) info.Environment["BUFFET_PREVIEW_FLYOUT"] = "1";
        return Process.Start(info)!;
    }

    static IntPtr WaitForWindow(Process p)
    {
        for (var i = 0; i < 100; i++)
        {
            var h = Largest(p.Id);
            if (h != IntPtr.Zero) return h;
            Thread.Sleep(100);
        }
        throw new Exception("Buffet's window didn't appear.");
    }

    static BitmapSource Capture(IntPtr hwnd)
    {
        GetWindowRect(hwnd, out var r);
        DwmGetWindowAttribute(hwnd, 9 /* DWMWA_EXTENDED_FRAME_BOUNDS */, out var f, 16);
        using var bmp = new System.Drawing.Bitmap(r.R - r.L, r.B - r.T);
        using (var g = System.Drawing.Graphics.FromImage(bmp))
        {
            var dc = g.GetHdc();
            PrintWindow(hwnd, dc, 2 /* PW_RENDERFULLCONTENT */);
            g.ReleaseHdc(dc);
        }
        // Trim the invisible resize border around the visible frame.
        using var visible = bmp.Clone(new System.Drawing.Rectangle(f.L - r.L, f.T - r.T, f.R - f.L, f.B - f.T), bmp.PixelFormat);
        using var ms = new MemoryStream();
        visible.Save(ms, System.Drawing.Imaging.ImageFormat.Png);
        ms.Position = 0;
        var decoded = BitmapFrame.Create(ms, BitmapCreateOptions.None, BitmapCacheOption.OnLoad);
        decoded.Freeze();
        return decoded;
    }

    // Laying out, at the captured pixel size (96 dpi, so one unit is one pixel)

    static Grid Canvas(Theme t, double w, double h)
    {
        const double cell = 18;
        var group = new DrawingGroup();
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(t.Canvas), null, new RectangleGeometry(new Rect(0, 0, cell, cell))));
        group.Children.Add(new GeometryDrawing(new SolidColorBrush(t.Dot), null, new EllipseGeometry(new Point(cell / 2, cell / 2), 1.1, 1.1)));
        var dots = new DrawingBrush(group)
        {
            TileMode = TileMode.Tile, Stretch = Stretch.None,
            Viewport = new Rect(0, 0, cell, cell), ViewportUnits = BrushMappingMode.Absolute,
            Viewbox = new Rect(0, 0, cell, cell), ViewboxUnits = BrushMappingMode.Absolute,
        };
        var fade = new RadialGradientBrush { Center = new Point(0.5, 0.5), GradientOrigin = new Point(0.5, 0.5), RadiusX = 0.62, RadiusY = 0.62 };
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(0, t.Edge.R, t.Edge.G, t.Edge.B), 0.42));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(150, t.Edge.R, t.Edge.G, t.Edge.B), 0.78));
        fade.GradientStops.Add(new GradientStop(Color.FromArgb(255, t.Edge.R, t.Edge.G, t.Edge.B), 1.0));

        var grid = new Grid { Width = w, Height = h, Background = dots };
        grid.Children.Add(new System.Windows.Shapes.Rectangle { Fill = fade });
        return grid;
    }

    /// <summary>A captured window with rounded corners and a hairline edge, as Windows 11 draws it.</summary>
    static Border Framed(BitmapSource shot, Theme t, double width, double height) => new()
    {
        Width = width, Height = height,
        CornerRadius = new CornerRadius(8),
        BorderThickness = new Thickness(1),
        BorderBrush = new SolidColorBrush(t.Line),
        Background = new ImageBrush(shot) { Stretch = Stretch.Fill },
    };

    static BitmapSource OnCanvas(BitmapSource shot, Theme t, double margin)
    {
        var grid = Canvas(t, shot.PixelWidth + margin * 2, shot.PixelHeight + margin * 2);
        grid.Children.Add(Framed(shot, t, shot.PixelWidth, shot.PixelHeight));
        return Render(grid);
    }

    static BitmapSource Banner(BitmapSource shot, ImageSource icon, Theme t)
    {
        const double w = 1600, h = 560;
        var grid = Canvas(t, w, h);

        var text = new StackPanel { Margin = new Thickness(93, 0, 0, 0), VerticalAlignment = VerticalAlignment.Center, Width = 640, HorizontalAlignment = HorizontalAlignment.Left };
        text.Children.Add(new Image { Source = icon, Width = 100, Height = 100, HorizontalAlignment = HorizontalAlignment.Left, Margin = new Thickness(0, 0, 0, 30) });
        RenderOptions.SetBitmapScalingMode(text.Children[0], BitmapScalingMode.HighQuality);
        var font = new FontFamily("Segoe UI Variable Display, Segoe UI");
        text.Children.Add(new TextBlock { Text = "Buffet", FontFamily = font, FontSize = 64, FontWeight = FontWeights.SemiBold, Foreground = new SolidColorBrush(t.Ink), Margin = new Thickness(2, 0, 0, 10) });
        text.Children.Add(new TextBlock
        {
            Text = "One place for small Windows apps that each bring over something a Mac does well. Pick the ones you want, and Buffet keeps them up to date.",
            FontFamily = new FontFamily("Segoe UI Variable Text, Segoe UI"), FontSize = 24, LineHeight = 34, TextWrapping = TextWrapping.Wrap,
            Foreground = new SolidColorBrush(t.Ink2), Margin = new Thickness(4, 0, 0, 0),
        });
        grid.Children.Add(text);

        var scale = Math.Min(560 / (double)shot.PixelWidth, 400 / (double)shot.PixelHeight);
        var framed = Framed(shot, t, Math.Round(shot.PixelWidth * scale), Math.Round(shot.PixelHeight * scale));
        framed.HorizontalAlignment = HorizontalAlignment.Right;
        framed.VerticalAlignment = VerticalAlignment.Center;
        framed.Margin = new Thickness(0, 0, 56, 0);
        RenderOptions.SetBitmapScalingMode(framed, BitmapScalingMode.HighQuality);
        grid.Children.Add(framed);
        return Render(grid);
    }

    static BitmapSource Render(FrameworkElement e)
    {
        TextOptions.SetTextFormattingMode(e, TextFormattingMode.Ideal);
        e.Measure(new Size(e.Width, e.Height));
        e.Arrange(new Rect(0, 0, e.Width, e.Height));
        e.UpdateLayout();
        var bmp = new RenderTargetBitmap((int)e.Width, (int)e.Height, 96, 96, PixelFormats.Pbgra32);
        bmp.Render(e);
        bmp.Freeze();
        return bmp;
    }

    static BitmapSource Scale(BitmapSource b, double s)
    {
        var scaled = new TransformedBitmap(b, new ScaleTransform(s, s));
        var image = new Image { Source = scaled, Width = Math.Round(b.PixelWidth * s), Height = Math.Round(b.PixelHeight * s) };
        RenderOptions.SetBitmapScalingMode(image, BitmapScalingMode.HighQuality);
        return Render(image);
    }

    static void Save(BitmapSource b, string path)
    {
        var enc = new PngBitmapEncoder();
        enc.Frames.Add(BitmapFrame.Create(b));
        using var fs = File.Create(path);
        enc.Save(fs);
        Console.WriteLine($"  {Path.GetFileName(path)} {b.PixelWidth}x{b.PixelHeight}");
    }

    static void WriteGif(List<BitmapSource> frames, string path, int holdMs)
    {
        var w = frames[0].PixelWidth; var h = frames[0].PixelHeight;
        using (var gif = new GifEncoder(path, w, h))
        {
            foreach (var f in frames)
            {
                var pixels = new byte[w * h * 4];
                new FormatConvertedBitmap(f, PixelFormats.Bgra32, null, 0).CopyPixels(pixels, w * 4, 0);
                gif.Add(pixels, holdMs);
            }
        }
        Console.WriteLine($"  {Path.GetFileName(path)} {w}x{h}, {new FileInfo(path).Length / 1024} KB");
    }

    // Win32

    [StructLayout(LayoutKind.Sequential)] struct RECT { public int L, T, R, B; }
    delegate bool EnumProc(IntPtr h, IntPtr l);
    [DllImport("user32.dll")] static extern bool EnumWindows(EnumProc f, IntPtr l);
    [DllImport("user32.dll")] static extern int GetWindowThreadProcessId(IntPtr h, out int pid);
    [DllImport("user32.dll")] static extern bool IsWindowVisible(IntPtr h);
    [DllImport("user32.dll")] static extern bool GetWindowRect(IntPtr h, out RECT r);
    [DllImport("user32.dll")] static extern bool PrintWindow(IntPtr h, IntPtr dc, uint flags);
    [DllImport("user32.dll")] static extern bool SetProcessDpiAwarenessContext(nint value);
    [DllImport("dwmapi.dll")] static extern int DwmGetWindowAttribute(IntPtr h, int a, out RECT r, int size);

    static IntPtr Largest(int pid)
    {
        IntPtr best = IntPtr.Zero; long area = 0;
        EnumWindows((h, _) =>
        {
            GetWindowThreadProcessId(h, out var p);
            if (p == pid && IsWindowVisible(h) && GetWindowRect(h, out var r))
            {
                long a = (long)(r.R - r.L) * (r.B - r.T);
                if (a > area) { area = a; best = h; }
            }
            return true;
        }, IntPtr.Zero);
        return best;
    }
}
