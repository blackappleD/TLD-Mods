using System.Text.RegularExpressions;
using Microsoft.Win32;

namespace TLDModInstaller;

/// <summary>通过 Steam 注册表和 libraryfolders.vdf 自动查找游戏目录。</summary>
public static class GameLocator
{
    public static string? Find(GameInfo game)
    {
        foreach (var dir in Candidates(game))
        {
            try
            {
                if (IsGameDir(dir, game)) return Path.GetFullPath(dir);
            }
            catch { /* 忽略无效路径 */ }
        }
        return null;
    }

    public static bool IsGameDir(string? dir, GameInfo game) =>
        !string.IsNullOrWhiteSpace(dir) && File.Exists(Path.Combine(dir, game.Exe));

    private static IEnumerable<string> Candidates(GameInfo game)
    {
        // 1. 卸载信息里的安装位置
        foreach (var hive in new[] { Registry.LocalMachine, Registry.CurrentUser })
        foreach (var view in new[] { RegistryView.Registry64, RegistryView.Registry32 })
        {
            string? loc = null;
            try
            {
                using var baseKey = RegistryKey.OpenBaseKey(hive == Registry.LocalMachine ? RegistryHive.LocalMachine : RegistryHive.CurrentUser, view);
                using var key = baseKey.OpenSubKey($@"SOFTWARE\Microsoft\Windows\CurrentVersion\Uninstall\Steam App {game.SteamAppId}");
                loc = key?.GetValue("InstallLocation") as string;
            }
            catch { }
            if (!string.IsNullOrEmpty(loc)) yield return loc;
        }

        // 2. Steam 各个库目录
        foreach (var steam in SteamRoots())
        {
            foreach (var lib in LibraryFolders(steam))
            {
                var apps = Path.Combine(lib, "steamapps");
                var acf = Path.Combine(apps, $"appmanifest_{game.SteamAppId}.acf");
                string installDir = "TheLongDark";
                if (File.Exists(acf))
                {
                    var m = Regex.Match(File.ReadAllText(acf), "\"installdir\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase);
                    if (m.Success) installDir = m.Groups[1].Value;
                }
                yield return Path.Combine(apps, "common", installDir);
            }
        }
    }

    private static IEnumerable<string> SteamRoots()
    {
        var roots = new List<string>();
        void Add(string? p)
        {
            if (string.IsNullOrWhiteSpace(p)) return;
            p = p.Replace('/', '\\');
            if (Directory.Exists(p) && !roots.Contains(p, StringComparer.OrdinalIgnoreCase)) roots.Add(p);
        }
        try { Add(Registry.GetValue(@"HKEY_CURRENT_USER\Software\Valve\Steam", "SteamPath", null) as string); } catch { }
        try { Add(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\WOW6432Node\Valve\Steam", "InstallPath", null) as string); } catch { }
        try { Add(Registry.GetValue(@"HKEY_LOCAL_MACHINE\SOFTWARE\Valve\Steam", "InstallPath", null) as string); } catch { }
        Add(@"C:\Program Files (x86)\Steam");
        return roots;
    }

    private static IEnumerable<string> LibraryFolders(string steamRoot)
    {
        var result = new List<string> { steamRoot };
        var vdf = Path.Combine(steamRoot, "steamapps", "libraryfolders.vdf");
        if (File.Exists(vdf))
        {
            foreach (Match m in Regex.Matches(File.ReadAllText(vdf), "\"path\"\\s+\"([^\"]+)\"", RegexOptions.IgnoreCase))
            {
                var p = m.Groups[1].Value.Replace(@"\\", @"\");
                if (!result.Contains(p, StringComparer.OrdinalIgnoreCase)) result.Add(p);
            }
        }
        return result;
    }
}
