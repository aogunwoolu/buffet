using System;

namespace Buffet;

/// <summary>Whether an exe was installed by a package manager, which then owns where it lives and how it's removed.</summary>
public static class PackageManaged
{
    private static readonly string[] Folders =
    {
        @"\Microsoft\WinGet\Packages\",   // winget, portable installs
        @"\scoop\apps\",                  // Scoop
        @"\chocolatey\lib\",              // Chocolatey
    };

    public static bool Is(string exe)
    {
        foreach (var folder in Folders)
            if (exe.Contains(folder, StringComparison.OrdinalIgnoreCase)) return true;
        return false;
    }
}
