using System;
using System.Collections.Generic;
using System.IO;
using System.Text.RegularExpressions;
using Microsoft.Win32;
using RedLoader;

namespace MoreThanLittleThings.Forest;

internal static class ForestLocator
{
    private const string AppKey = @"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App 242760";

    internal static string Source { get; private set; } = "";

    internal static string? Find(string modFolder, string configPath)
    {
        foreach (var (source, folder) in Candidates(modFolder, configPath))
        {
            if (File.Exists(Path.Combine(folder, "globalgamemanagers.assets")))
            {
                Source = source;
                return folder;
            }
        }

        return null;
    }

    private static IEnumerable<(string Source, string Folder)> Candidates(string modFolder, string configPath)
    {
        foreach (var root in SteamGameFolders())
        {
            yield return ("Steam", Path.Combine(root, "TheForest_Data"));
        }

        yield return ("mod folder", Path.Combine(modFolder, "TheForest_Data"));
        if (!string.IsNullOrWhiteSpace(configPath))
        {
            var path = configPath.Trim().Trim('"');
            yield return ("config path", Path.GetFileName(path.TrimEnd('\\', '/')).Equals("TheForest_Data", StringComparison.OrdinalIgnoreCase) ? path : Path.Combine(path, "TheForest_Data"));
        }
    }

    private static List<string> SteamGameFolders()
    {
        var folders = new List<string>();
        try
        {
            foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
            {
                using var machine = RegistryKey.OpenBaseKey(RegistryHive.LocalMachine, view).OpenSubKey(AppKey);
                if (machine?.GetValue("InstallLocation") is string install && install.Length > 0)
                {
                    folders.Add(install);
                }
            }

            using var steam = Registry.CurrentUser.OpenSubKey(@"Software\Valve\Steam");
            if (steam?.GetValue("SteamPath") is string steamPath && steamPath.Length > 0)
            {
                var libraries = Path.Combine(steamPath, "steamapps", "libraryfolders.vdf");
                var roots = new List<string> { steamPath };
                if (File.Exists(libraries))
                {
                    foreach (Match match in Regex.Matches(File.ReadAllText(libraries), "\"path\"\\s*\"([^\"]+)\""))
                    {
                        roots.Add(match.Groups[1].Value.Replace(@"\\", @"\"));
                    }
                }

                foreach (var root in roots)
                {
                    folders.Add(Path.Combine(root, "steamapps", "common", "The Forest"));
                }
            }
        }
        catch (Exception exception)
        {
            RLog.Error($"[{ModMain.ModName}] Could not read the Steam install locations: {exception}");
        }

        return folders;
    }
}
