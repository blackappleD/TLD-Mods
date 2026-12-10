using System.Diagnostics;
using System.Text.RegularExpressions;

namespace TLDModInstaller;

public enum CheckLevel { Ok, Info, Warning, Error }

public sealed record CheckItem(string Title, CheckLevel Level, string Status, string Detail = "");

/// <summary>当前游戏目录里各组件的安装状态。</summary>
public sealed class EnvState
{
    public string GameDir = "";
    public bool GameFound;
    public bool GameRunning;
    public string? UnityVersion;
    public string? GameVersion;
    public bool DotnetInstalled;
    public string? DotnetVersion;
    public string? MelonLoaderVersion;
    public bool MelonLoaderMatches;
    public string? ProxyFile;            // 当前 MelonLoader 代理 dll 的文件名
    public bool ProxyOk;
    public bool AssembliesGenerated;
    public readonly List<CheckItem> Items = new();

    /// <summary>环境是否已完整可用（不含 mod）。</summary>
    public bool EnvironmentReady => GameFound && DotnetInstalled && MelonLoaderMatches && ProxyOk;
}

public static class EnvInspector
{
    public const string BootstrapProductName = "MelonLoader.Bootstrap";

    // MelonLoader 支持的代理 dll 名
    private static readonly string[] ProxyNames =
    {
        "version.dll", "winhttp.dll", "winmm.dll", "dinput8.dll", "dsound.dll", "d3d8.dll", "d3d9.dll",
        "d3d10.dll", "d3d11.dll", "d3d12.dll", "dxgi.dll", "msacm32.dll", "wininet.dll",
    };

    public static EnvState Inspect(string gameDir, Manifest manifest)
    {
        var s = new EnvState { GameDir = gameDir };
        var game = manifest.Game;

        // ── 游戏 ──
        s.GameFound = GameLocator.IsGameDir(gameDir, game);
        if (!s.GameFound)
        {
            s.Items.Add(new("游戏", CheckLevel.Error, "未找到", $"目录中没有 {game.Exe}，请选择《漫漫长夜》的安装目录"));
            return s;
        }

        s.UnityVersion = TryProductVersion(Path.Combine(gameDir, "UnityPlayer.dll"))?.Split(' ')[0];
        s.GameVersion = ReadGameVersionFromLog(gameDir);
        string gameDetail = $"Unity {s.UnityVersion ?? "?"}";
        var level = CheckLevel.Ok;
        string status = s.GameVersion != null ? $"版本 {s.GameVersion}" : "已找到";
        if (s.GameVersion != null && !string.IsNullOrEmpty(game.TestedVersion) && s.GameVersion != game.TestedVersion)
        {
            level = CheckLevel.Warning;
            gameDetail += $"；mod 在 {game.TestedVersion} 上测试，版本不同可能不兼容";
        }
        else if (s.GameVersion == null)
        {
            gameDetail += "；游戏版本要在 MelonLoader 首次启动后才能读取";
        }
        s.Items.Add(new("游戏", level, status, gameDetail));

        s.GameRunning = IsGameRunning(game);
        if (s.GameRunning)
            s.Items.Add(new("游戏进程", CheckLevel.Warning, "正在运行", "安装前请先退出游戏"));

        // ── .NET 6 运行时 ──
        s.DotnetVersion = FindDotnetRuntime(manifest.DotnetRuntime.MajorMinor);
        s.DotnetInstalled = s.DotnetVersion != null;
        s.Items.Add(s.DotnetInstalled
            ? new(".NET 6 运行时", CheckLevel.Ok, s.DotnetVersion!, "MelonLoader 需要")
            : new(".NET 6 运行时", CheckLevel.Error, "未安装", "MelonLoader 需要，安装时会自动下载（需管理员确认）"));

        // ── MelonLoader ──
        var mlDll = Path.Combine(gameDir, "MelonLoader", "net6", "MelonLoader.dll");
        s.MelonLoaderVersion = File.Exists(mlDll) ? NormalizeVersion(TryFileVersion(mlDll)) : null;
        s.MelonLoaderMatches = s.MelonLoaderVersion != null &&
                               VersionEquals(s.MelonLoaderVersion, manifest.MelonLoader.Version);
        if (s.MelonLoaderVersion == null)
            s.Items.Add(new("MelonLoader", CheckLevel.Error, "未安装", $"将安装 {manifest.MelonLoader.Version}"));
        else if (!s.MelonLoaderMatches)
            s.Items.Add(new("MelonLoader", CheckLevel.Warning, s.MelonLoaderVersion,
                $"社区推荐 {manifest.MelonLoader.Version}，安装时会替换（保留 Mods 和配置）"));
        else
            s.Items.Add(new("MelonLoader", CheckLevel.Ok, s.MelonLoaderVersion));

        // ── 代理 dll ──
        var proxies = FindBootstrapProxies(gameDir);
        s.ProxyFile = proxies.FirstOrDefault();
        var wanted = manifest.MelonLoader.ProxyDll;
        if (proxies.Count == 0)
        {
            s.Items.Add(new("加载器入口", s.MelonLoaderVersion == null ? CheckLevel.Info : CheckLevel.Error, "缺失",
                $"安装时会放置 {wanted}"));
        }
        else if (proxies.Count == 1 && proxies[0].Equals(wanted, StringComparison.OrdinalIgnoreCase))
        {
            s.ProxyOk = true;
            s.Items.Add(new("加载器入口", CheckLevel.Ok, proxies[0]));
        }
        else
        {
            s.Items.Add(new("加载器入口", CheckLevel.Warning, string.Join(", ", proxies),
                $"新版 Windows 11 下 version.dll 可能不被加载，安装时会改名为 {wanted}"));
        }

        // ── 程序集 ──
        s.AssembliesGenerated = File.Exists(Path.Combine(gameDir, "MelonLoader", "Il2CppAssemblies", "Assembly-CSharp.dll"));
        if (s.MelonLoaderVersion != null)
        {
            s.Items.Add(s.AssembliesGenerated
                ? new("Il2Cpp 程序集", CheckLevel.Ok, "已生成")
                : new("Il2Cpp 程序集", CheckLevel.Info, "未生成", "首次启动游戏时自动生成，需要几分钟，请耐心等待"));
        }

        return s;
    }

    public static bool IsGameRunning(GameInfo game)
    {
        try { return Process.GetProcessesByName(Path.GetFileNameWithoutExtension(game.Exe)).Length > 0; }
        catch { return false; }
    }

    /// <summary>游戏目录下所有 MelonLoader 引导 dll 的文件名。</summary>
    public static List<string> FindBootstrapProxies(string gameDir)
    {
        var list = new List<string>();
        foreach (var name in ProxyNames)
        {
            var p = Path.Combine(gameDir, name);
            if (File.Exists(p) && IsBootstrap(p)) list.Add(name);
        }
        return list;
    }

    public static bool IsBootstrap(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).ProductName == BootstrapProductName; }
        catch { return false; }
    }

    /// <summary>找已安装的 Microsoft.NETCore.App 指定主次版本。</summary>
    public static string? FindDotnetRuntime(string majorMinor)
    {
        var roots = new List<string>();
        var env = Environment.GetEnvironmentVariable("DOTNET_ROOT");
        if (!string.IsNullOrEmpty(env)) roots.Add(env);
        roots.Add(Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), "dotnet"));

        foreach (var root in roots)
        {
            var dir = Path.Combine(root, "shared", "Microsoft.NETCore.App");
            if (!Directory.Exists(dir)) continue;
            var best = Directory.GetDirectories(dir, majorMinor + ".*")
                .Select(Path.GetFileName)
                .Where(n => n != null && Version.TryParse(n, out _))
                .OrderByDescending(n => Version.Parse(n!))
                .FirstOrDefault();
            if (best != null) return best;
        }
        return null;
    }

    private static string? ReadGameVersionFromLog(string gameDir)
    {
        try
        {
            var log = Path.Combine(gameDir, "MelonLoader", "Latest.log");
            if (!File.Exists(log)) return null;
            using var fs = new FileStream(log, FileMode.Open, FileAccess.Read, FileShare.ReadWrite | FileShare.Delete);
            using var r = new StreamReader(fs);
            for (int i = 0; i < 80 && r.ReadLine() is { } line; i++)
            {
                var m = Regex.Match(line, @"Game Version:\s*(\S+)");
                if (m.Success) return m.Groups[1].Value;
            }
        }
        catch { }
        return null;
    }

    public static string? TryFileVersion(string path)
    {
        try
        {
            var v = FileVersionInfo.GetVersionInfo(path);
            return !string.IsNullOrWhiteSpace(v.ProductVersion) ? v.ProductVersion : v.FileVersion;
        }
        catch { return null; }
    }

    private static string? TryProductVersion(string path)
    {
        try { return FileVersionInfo.GetVersionInfo(path).ProductVersion; }
        catch { return null; }
    }

    /// <summary>"0.7.2+e1ad3a" → "0.7.2"，"1.2.0.0" → "1.2.0"。</summary>
    public static string? NormalizeVersion(string? v)
    {
        if (string.IsNullOrWhiteSpace(v)) return null;
        v = v.Split('+', ' ')[0].Trim();
        while (v.EndsWith(".0") && v.Count(c => c == '.') > 2) v = v[..^2];
        return v;
    }

    public static int CompareVersions(string a, string b)
    {
        if (Version.TryParse(Pad(a), out var va) && Version.TryParse(Pad(b), out var vb)) return va.CompareTo(vb);
        return string.Compare(a, b, StringComparison.OrdinalIgnoreCase);

        static string Pad(string s)
        {
            s = NormalizeVersion(s) ?? s;
            var dashIdx = s.IndexOf('-');
            if (dashIdx >= 0) s = s[..dashIdx];
            return s.Count(c => c == '.') == 0 ? s + ".0" : s;
        }
    }

    public static bool VersionEquals(string a, string b) => CompareVersions(a, b) == 0;
}
