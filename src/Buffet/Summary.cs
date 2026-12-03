using System;
using System.Linq;

namespace Buffet;

/// <summary>The words for where things stand, shared by the window, the tray menu and the tray tooltip.</summary>
public static class Summary
{
    public static (string Headline, string Detail) Describe(Hub hub)
    {
        var apps = hub.Apps;
        var installed = apps.Count(a => a.Installed);
        var updates = apps.Where(a => a.UpdateAvailable).ToList();
        var restarts = apps.Where(a => a.Local.NeedsRestart && !a.UpdateAvailable).ToList();

        if (updates.Count > 0)
        {
            var list = Join(updates.Select(a => $"{a.Name} {a.Release!.Version}").ToList());
            return (updates.Count == 1 ? "1 update" : $"{updates.Count} updates",
                updates.Count == 1 ? $"{list} is ready to install." : $"{list} are ready to install.");
        }
        if (restarts.Count > 0)
        {
            var list = Join(restarts.Select(a => a.Name).ToList());
            return ("Up to date", $"Restart {list} to use the new version.");
        }
        if (installed == 0)
            return ("Nothing installed yet", hub.Checking ? "Asking GitHub for the latest versions." : "Pick an app to read about it and install it.");

        var count = installed == apps.Count ? $"All {apps.Count} apps are installed." : $"{installed} of {apps.Count} apps installed.";
        return ("Up to date", $"{count} {Checked(hub)}");
    }

    public static string Short(Hub hub)
    {
        if (hub.Checking) return "checking for updates";
        var updates = hub.UpdateCount;
        if (updates > 0) return updates == 1 ? "1 update" : $"{updates} updates";
        var installed = hub.Apps.Count(a => a.Installed);
        return installed == 0 ? "nothing installed yet" : "up to date";
    }

    public static string Checked(Hub hub)
    {
        if (hub.Checking) return "Checking now.";
        if (hub.LastChecked == default) return "Not checked yet.";
        var ago = DateTime.Now - hub.LastChecked;
        return ago.TotalMinutes < 1 ? "Checked just now."
            : ago.TotalMinutes < 60 ? $"Checked {(int)ago.TotalMinutes} min ago."
            : ago.TotalHours < 24 ? (int)ago.TotalHours == 1 ? "Checked an hour ago." : $"Checked {(int)ago.TotalHours} hours ago."
            : hub.LastChecked.Date == DateTime.Today.AddDays(-1) ? "Checked yesterday."
            : $"Checked on {hub.LastChecked:d MMMM}.";
    }

    private static string Join(System.Collections.Generic.IList<string> items) => items.Count switch
    {
        0 => "",
        1 => items[0],
        _ => string.Join(", ", items.Take(items.Count - 1)) + " and " + items[^1],
    };
}
