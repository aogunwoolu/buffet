using System;
using System.IO;
using System.IO.Compression;
using System.Linq;
using System.Net.Http;
using System.Security.Cryptography;
using System.Threading;
using System.Threading.Tasks;

namespace Buffet;

public sealed class InstallException(string message) : Exception(message);

/// <summary>
/// Downloads a release and puts it in place. A running exe can't be overwritten on Windows, but it can be
/// renamed, so the old file is moved aside as Name.exe.old and the new one takes its name. The running copy
/// carries on, and the next start uses the new version.
/// </summary>
public static class Installer
{
    private static string Downloads => Path.Combine(Settings.CacheFolder, "downloads");

    /// <returns>The path of the installed exe.</returns>
    public static async Task<string> InstallAsync(HttpClient http, AppInfo app, Release release, string? currentPath,
        IProgress<(long Done, long Total)> progress, CancellationToken cancel)
    {
        var asset = release.Pick() ?? throw new InstallException($"{app.Name} {release.Version} has no download for Windows.");
        var target = currentPath ?? Local.DefaultPath(app);
        var folder = Path.GetDirectoryName(target)!;
        Directory.CreateDirectory(folder);
        Directory.CreateDirectory(Downloads);
        CleanUp(folder, Path.GetFileName(target));

        var download = Path.Combine(Downloads, asset.Name + ".part");
        try
        {
            await DownloadAsync(http, asset, download, progress, cancel);

            var staged = target + ".new";
            if (asset.Name.EndsWith(".zip", StringComparison.OrdinalIgnoreCase))
            {
                using var zip = ZipFile.OpenRead(download);
                var entry = zip.Entries.FirstOrDefault(e => e.Name.Equals(app.ExeName, StringComparison.OrdinalIgnoreCase))
                    ?? throw new InstallException($"The download doesn't contain {app.ExeName}.");
                entry.ExtractToFile(staged, overwrite: true);
            }
            else
            {
                File.Move(download, staged, overwrite: true);
            }

            Swap(target, staged);
            // Stamp the time so Buffet can tell a running copy started before this update.
            File.SetLastWriteTime(target, DateTime.Now);
            Log.Write($"Installed {app.Name} {release.Version} to {target} ({asset.Name}).");
            return target;
        }
        finally
        {
            try { File.Delete(download); } catch { }
        }
    }

    private static async Task DownloadAsync(HttpClient http, Asset asset, string path,
        IProgress<(long Done, long Total)> progress, CancellationToken cancel)
    {
        using var response = await http.GetAsync(asset.Url, HttpCompletionOption.ResponseHeadersRead, cancel);
        if (!response.IsSuccessStatusCode)
            throw new InstallException($"GitHub answered {(int)response.StatusCode} for {asset.Name}. Try again later.");

        var total = response.Content.Headers.ContentLength ?? asset.Size;
        using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        await using (var input = await response.Content.ReadAsStreamAsync(cancel))
        await using (var output = File.Create(path))
        {
            var buffer = new byte[81920];
            long done = 0;
            var lastReport = 0L;
            int read;
            while ((read = await input.ReadAsync(buffer, cancel)) > 0)
            {
                await output.WriteAsync(buffer.AsMemory(0, read), cancel);
                hash.AppendData(buffer, 0, read);
                done += read;
                if (done - lastReport > 256 * 1024 || done == total)
                {
                    progress.Report((done, total));
                    lastReport = done;
                }
            }
            if (done != asset.Size)
                throw new InstallException($"The download stopped early ({done / 1048576.0:0.0} of {asset.Size / 1048576.0:0.0} MB). Try again.");
        }

        if (asset.Sha256 is { } expected &&
            !Convert.ToHexString(hash.GetHashAndReset()).Equals(expected, StringComparison.OrdinalIgnoreCase))
            throw new InstallException($"{asset.Name} didn't match the checksum GitHub published for it, so it wasn't installed.");
    }

    private static void Swap(string target, string staged)
    {
        if (!File.Exists(target))
        {
            File.Move(staged, target);
            return;
        }

        // The usual name for the old copy may itself still be in use, if an earlier update hasn't been restarted.
        var aside = target + ".old";
        try { if (File.Exists(aside)) File.Delete(aside); }
        catch { aside = $"{target}.{DateTime.Now:yyyyMMddHHmmss}.old"; }

        File.Move(target, aside);
        try
        {
            File.Move(staged, target);
        }
        catch
        {
            File.Move(aside, target);
            throw;
        }
    }

    /// <summary>
    /// Deletes copies of this exe set aside by earlier updates. Ones still running stay until next time.
    /// Only files named after the exe are touched, since the folder may be one like Downloads.
    /// </summary>
    public static void CleanUp(string folder, string exeName)
    {
        try
        {
            foreach (var file in Directory.EnumerateFiles(folder, exeName + "*.old").Append(Path.Combine(folder, exeName + ".new")))
            {
                try { File.Delete(file); } catch { }
            }
        }
        catch
        {
            // Folder gone or unreadable: nothing to tidy.
        }
    }

    /// <summary>Removes the exe and its shortcut. Settings and data in the app's own folders are left alone.</summary>
    public static void Remove(AppInfo app, string path)
    {
        if (StartupEntry.Read(app.Name) is { } run && Path.GetFullPath(run).Equals(Path.GetFullPath(path), StringComparison.OrdinalIgnoreCase))
            StartupEntry.Set(app.Name, null);
        ShellLink.Delete(app.Name);

        var folder = Path.GetDirectoryName(path)!;
        File.Delete(path);
        CleanUp(folder, Path.GetFileName(path));
        // Only remove the folder if Buffet made it and nothing else is in it.
        if (folder.StartsWith(Settings.ProgramsFolder, StringComparison.OrdinalIgnoreCase) && !Directory.EnumerateFileSystemEntries(folder).Any())
        {
            try { Directory.Delete(folder); } catch { }
        }
        Log.Write($"Removed {app.Name} from {path}.");
    }
}
