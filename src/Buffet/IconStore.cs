using System;
using System.Collections.Generic;
using System.Drawing;
using System.IO;
using System.Net.Http;
using System.Threading.Tasks;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Microsoft.Win32;

namespace Buffet;

/// <summary>Tray icons, plus each app's icon and screenshot.</summary>
public static class IconStore
{
    private static readonly Dictionary<string, Icon> TrayCache = new();

    public static Icon Tray(bool updatesWaiting)
    {
        var glyph = TaskbarIsLight() ? "black" : "white";
        var file = updatesWaiting ? $"tray-{glyph}-update.ico" : $"tray-{glyph}.ico";
        if (TrayCache.TryGetValue(file, out var cached)) return cached;
        using var stream = typeof(IconStore).Assembly.GetManifestResourceStream($"Buffet.Assets.{file}")!;
        var icon = new Icon(stream, System.Windows.Forms.SystemInformation.SmallIconSize);
        TrayCache[file] = icon;
        return icon;
    }

    private static bool TaskbarIsLight()
    {
        using var key = Registry.CurrentUser.OpenSubKey(@"Software\Microsoft\Windows\CurrentVersion\Themes\Personalize");
        return key?.GetValue("SystemUsesLightTheme") is int v && v == 1;
    }

    // App pictures. A copy fetched from the app's repository wins over the one built into Buffet,
    // so an app can change its icon without a new Buffet.

    private static string PictureFolder => Path.Combine(Settings.CacheFolder, "pictures");
    private static string PicturePath(string key) => Path.Combine(PictureFolder, key + ".png");

    public static ImageSource? AppIcon(AppInfo app) => Picture(app.Id);
    public static ImageSource? Screenshot(AppInfo app) => app.Screenshot is null ? null : Picture(app.Id + "-screenshot");

    private static ImageSource? Picture(string key)
    {
        try
        {
            var file = PicturePath(key);
            if (File.Exists(file))
            {
                using var fs = File.OpenRead(file);
                return Decode(fs);
            }
            using var embedded = typeof(IconStore).Assembly.GetManifestResourceStream($"Buffet.Apps.{key}.png");
            return embedded is null ? null : Decode(embedded);
        }
        catch
        {
            return null;
        }
    }

    private static ImageSource Decode(Stream stream)
    {
        var image = new BitmapImage();
        image.BeginInit();
        image.CacheOption = BitmapCacheOption.OnLoad;
        image.StreamSource = stream;
        image.EndInit();
        image.Freeze();
        return image;
    }

    /// <summary>Fetches pictures for apps that aren't built into Buffet. Returns true if anything new arrived.</summary>
    public static async Task<bool> FetchMissingAsync(HttpClient http, AppInfo app)
    {
        var changed = await FetchAsync(http, app.Id, $"https://raw.githubusercontent.com/{app.Repo}/main/docs/icon.png");
        if (app.Screenshot is { } shot)
            changed |= await FetchAsync(http, app.Id + "-screenshot", $"https://raw.githubusercontent.com/{app.Repo}/main/{shot.TrimStart('/')}");
        return changed;
    }

    private static async Task<bool> FetchAsync(HttpClient http, string key, string url)
    {
        if (File.Exists(PicturePath(key)) || typeof(IconStore).Assembly.GetManifestResourceInfo($"Buffet.Apps.{key}.png") is not null)
            return false;
        try
        {
            var bytes = await http.GetByteArrayAsync(url);
            // Check it's an image before keeping it.
            using (var ms = new MemoryStream(bytes)) Decode(ms);
            Directory.CreateDirectory(PictureFolder);
            await File.WriteAllBytesAsync(PicturePath(key), bytes);
            return true;
        }
        catch
        {
            return false;
        }
    }
}
