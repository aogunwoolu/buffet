using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Net.Http;
using System.Text.Json;
using System.Text.Json.Serialization;
using System.Threading.Tasks;

namespace Buffet;

/// <summary>One app Buffet can install. Read from catalogue.json.</summary>
public sealed record AppInfo
{
    [JsonPropertyName("id")] public string Id { get; init; } = "";
    [JsonPropertyName("name")] public string Name { get; init; } = "";
    [JsonPropertyName("repo")] public string Repo { get; init; } = "";

    /// <summary>A few words, shown under the name in lists.</summary>
    [JsonPropertyName("summary")] public string Summary { get; init; } = "";

    /// <summary>What it brings over from the Mac.</summary>
    [JsonPropertyName("mac")] public string Mac { get; init; } = "";

    /// <summary>Why it's called what it's called.</summary>
    [JsonPropertyName("name_story")] public string NameStory { get; init; } = "";

    /// <summary>Arguments that open the app's own window when it's already running.</summary>
    [JsonPropertyName("open_args")] public string OpenArgs { get; init; } = "";

    /// <summary>Path of a screenshot inside the app's repository, or null.</summary>
    [JsonPropertyName("screenshot")] public string? Screenshot { get; init; }

    public string ReleasesPage => $"https://github.com/{Repo}/releases";
    public string Homepage => $"https://github.com/{Repo}";

    /// <summary>Every app in the family follows the same pattern, so the exe, mutex and Run value all share the name.</summary>
    public string ExeName => Name + ".exe";
    public string MutexName => $@"Local\{Name}.SingleInstance";

    public bool IsValid =>
        Id.Length > 0 && Name.Length > 0 && Name.All(char.IsLetterOrDigit) && Repo.Count(c => c == '/') == 1;
}

public static class Catalogue
{
    private const string RemoteUrl = "https://raw.githubusercontent.com/aogunwoolu/buffet/main/catalogue.json";
    private static string CachePath => Path.Combine(Settings.CacheFolder, "catalogue.json");

    private sealed class File_
    {
        [JsonPropertyName("apps")] public List<AppInfo> Apps { get; set; } = new();
    }

    /// <summary>The last catalogue fetched from GitHub, or the one built into this copy of Buffet.</summary>
    public static IReadOnlyList<AppInfo> Load()
    {
        try
        {
            if (File.Exists(CachePath) && Parse(File.ReadAllText(CachePath)) is { Count: > 0 } cached) return cached;
        }
        catch
        {
            // A damaged cache falls through to the built-in list.
        }
        using var stream = typeof(Catalogue).Assembly.GetManifestResourceStream("Buffet.catalogue.json")!;
        using var reader = new StreamReader(stream);
        return Parse(reader.ReadToEnd()) ?? new List<AppInfo>();
    }

    /// <summary>Fetches the catalogue from GitHub so new apps show up without a new Buffet. Null if it couldn't.</summary>
    public static async Task<IReadOnlyList<AppInfo>?> FetchAsync(HttpClient http)
    {
        try
        {
            var json = await http.GetStringAsync(RemoteUrl);
            if (Parse(json) is not { Count: > 0 } apps) return null;
            Directory.CreateDirectory(Settings.CacheFolder);
            await File.WriteAllTextAsync(CachePath, json);
            return apps;
        }
        catch
        {
            return null;
        }
    }

    private static List<AppInfo>? Parse(string json)
    {
        try
        {
            return JsonSerializer.Deserialize<File_>(json)?.Apps.Where(a => a.IsValid).ToList();
        }
        catch (JsonException)
        {
            return null;
        }
    }
}
