using System;
using System.Linq;
using System.Net;
using System.Net.Http;
using System.Text.Json;
using System.Threading.Tasks;

namespace Buffet;

public sealed record Asset(string Name, string Url, long Size, string? Sha256);

/// <summary>The newest published release of one app.</summary>
public sealed record Release(Version Version, string Page, string Notes, DateTime Published, Asset? Small, Asset? Standalone)
{
    /// <summary>The download to use on this PC: the small exe when .NET is installed, otherwise the standalone zip.</summary>
    public Asset? Pick() => DotNet.DesktopRuntimeInstalled ? Small ?? Standalone : Standalone ?? Small;
}

public enum LookupResult { Found, NoReleases, Failed }

/// <summary>Reads releases from GitHub. Every app publishes Name-x.y.z.exe and Name-x.y.z-standalone.zip.</summary>
public static class Releases
{
    public static async Task<(LookupResult, Release?)> LatestAsync(HttpClient http, AppInfo app)
    {
        try
        {
            using var response = await http.GetAsync($"https://api.github.com/repos/{app.Repo}/releases/latest");
            if (response.StatusCode == HttpStatusCode.NotFound) return (LookupResult.NoReleases, null);
            if (!response.IsSuccessStatusCode) return (LookupResult.Failed, null);

            using var doc = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
            var root = doc.RootElement;
            var tag = root.GetProperty("tag_name").GetString()?.TrimStart('v', 'V');
            if (!Version.TryParse(tag, out var version)) return (LookupResult.Failed, null);

            var assets = root.GetProperty("assets").EnumerateArray().Select(a => new Asset(
                a.GetProperty("name").GetString() ?? "",
                a.GetProperty("browser_download_url").GetString() ?? "",
                a.GetProperty("size").GetInt64(),
                // GitHub publishes a SHA-256 for each upload. Older releases may not have one.
                a.TryGetProperty("digest", out var d) && d.GetString() is { } digest && digest.StartsWith("sha256:")
                    ? digest["sha256:".Length..] : null)).ToList();

            var small = assets.FirstOrDefault(a => a.Name.Equals($"{app.Name}-{tag}.exe", StringComparison.OrdinalIgnoreCase));
            var standalone = assets.FirstOrDefault(a => a.Name.Equals($"{app.Name}-{tag}-standalone.zip", StringComparison.OrdinalIgnoreCase));

            return (LookupResult.Found, new Release(
                Normalise(version),
                root.GetProperty("html_url").GetString() ?? app.ReleasesPage,
                root.TryGetProperty("body", out var body) ? body.GetString() ?? "" : "",
                root.TryGetProperty("published_at", out var at) && at.TryGetDateTime(out var when) ? when.ToLocalTime() : DateTime.MinValue,
                small, standalone));
        }
        catch
        {
            // Offline, rate-limited, or GitHub changed shape: try again later.
            return (LookupResult.Failed, null);
        }
    }

    public static Version Normalise(Version v) => new(v.Major, v.Minor, Math.Max(0, v.Build));
}

public static class DotNet
{
    /// <summary>True when the .NET 10 Desktop Runtime is installed, so the small builds will start.</summary>
    public static bool DesktopRuntimeInstalled { get; } = Check();

    private static bool Check()
    {
        foreach (var root in new[]
        {
            Environment.GetEnvironmentVariable("DOTNET_ROOT"),
            System.IO.Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"),
        })
        {
            if (string.IsNullOrEmpty(root)) continue;
            var shared = System.IO.Path.Combine(root, "shared", "Microsoft.WindowsDesktop.App");
            try
            {
                if (System.IO.Directory.Exists(shared) &&
                    System.IO.Directory.EnumerateDirectories(shared).Any(d =>
                        Version.TryParse(System.IO.Path.GetFileName(d).Split('-')[0], out var v) && v.Major >= 10))
                    return true;
            }
            catch
            {
                // Unreadable folder: keep looking.
            }
        }
        return false;
    }
}
