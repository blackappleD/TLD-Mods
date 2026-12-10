using System.ComponentModel;
using System.Diagnostics;
using System.IO.Compression;

namespace TLDModInstaller;

/// <summary>实际的安装/卸载操作。所有方法在后台线程执行，通过 log 汇报进度。</summary>
public sealed class InstallerOps
{
    private readonly Manifest _manifest;
    private readonly Downloader _downloader;
    private readonly Action<string> _log;

    // MelonLoader 压缩包里的目录，升级/重装时先删掉旧的（Il2CppAssemblies、Logs 等保留）
    private static readonly string[] MelonLoaderOwnedDirs = { "Dependencies", "Documentation", "net35", "net6" };

    public InstallerOps(Manifest manifest, Downloader downloader, Action<string> log)
    {
        _manifest = manifest;
        _downloader = downloader;
        _log = log;
    }

    private void EnsureGameNotRunning()
    {
        if (EnvInspector.IsGameRunning(_manifest.Game))
            throw new InvalidOperationException("游戏正在运行，请先退出游戏再安装");
    }

    /// <summary>安装/修复运行环境：.NET 6、MelonLoader、代理 dll。</summary>
    public async Task EnsureEnvironmentAsync(string gameDir, CancellationToken ct)
    {
        EnsureGameNotRunning();
        var s = EnvInspector.Inspect(gameDir, _manifest);
        if (!s.GameFound) throw new InvalidOperationException("未找到游戏目录");

        if (!s.DotnetInstalled)
            await InstallDotnetAsync(ct);
        else
            _log($"✔ .NET 6 运行时已安装（{s.DotnetVersion}）");

        if (!s.MelonLoaderMatches)
            await InstallMelonLoaderAsync(gameDir, s.MelonLoaderVersion, ct);
        else
            _log($"✔ MelonLoader {s.MelonLoaderVersion} 已安装");

        FixProxy(gameDir);
        Directory.CreateDirectory(Path.Combine(gameDir, "Mods"));
    }

    private async Task InstallDotnetAsync(CancellationToken ct)
    {
        var pkg = _manifest.DotnetRuntime;
        _log($"▶ 安装 {pkg.Name} {pkg.Version}");
        var exe = await _downloader.DownloadAsync(pkg, ct);
        _log("  正在运行安装程序，请在弹出的管理员确认窗口中点「是」…");

        Process? p;
        try
        {
            p = Process.Start(new ProcessStartInfo(exe, "/install /quiet /norestart")
            {
                UseShellExecute = true,
                Verb = "runas",
            });
        }
        catch (Win32Exception e) when (e.NativeErrorCode == 1223)
        {
            throw new InvalidOperationException("已取消管理员确认，.NET 6 未安装");
        }
        if (p == null) throw new InvalidOperationException("无法启动 .NET 安装程序");
        await p.WaitForExitAsync(ct);

        // 0 成功，3010 成功但需要重启，1638 已安装更高版本
        if (p.ExitCode is not (0 or 3010 or 1638))
            throw new InvalidOperationException($".NET 6 安装失败（退出码 {p.ExitCode}）");
        if (EnvInspector.FindDotnetRuntime(pkg.MajorMinor) == null)
            throw new InvalidOperationException(".NET 6 安装后仍未检测到，请手动安装后重试");
        _log("✔ .NET 6 运行时安装完成" + (p.ExitCode == 3010 ? "（建议稍后重启电脑）" : ""));
    }

    private async Task InstallMelonLoaderAsync(string gameDir, string? oldVersion, CancellationToken ct)
    {
        var pkg = _manifest.MelonLoader;
        _log(oldVersion == null
            ? $"▶ 安装 MelonLoader {pkg.Version}"
            : $"▶ 将 MelonLoader {oldVersion} 替换为 {pkg.Version}（保留 Mods、UserData 和配置）");
        var zip = await _downloader.DownloadAsync(pkg, ct);

        await Task.Run(() =>
        {
            // 移除旧的加载器入口和 MelonLoader 自带目录
            foreach (var proxy in EnvInspector.FindBootstrapProxies(gameDir))
                File.Delete(Path.Combine(gameDir, proxy));
            foreach (var d in MelonLoaderOwnedDirs)
            {
                var dir = Path.Combine(gameDir, "MelonLoader", d);
                if (Directory.Exists(dir)) Directory.Delete(dir, true);
            }

            var root = Path.GetFullPath(gameDir) + Path.DirectorySeparatorChar;
            using var archive = ZipFile.OpenRead(zip);
            foreach (var entry in archive.Entries)
            {
                var dest = Path.GetFullPath(Path.Combine(gameDir, entry.FullName));
                if (!dest.StartsWith(root, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidDataException($"压缩包含有非法路径：{entry.FullName}");
                if (string.IsNullOrEmpty(entry.Name))
                {
                    Directory.CreateDirectory(dest);
                    continue;
                }
                Directory.CreateDirectory(Path.GetDirectoryName(dest)!);
                entry.ExtractToFile(dest, true);
            }
        }, ct);
        _log($"✔ MelonLoader {pkg.Version} 已解压到游戏目录");
    }

    /// <summary>保证只有一个加载器入口，且文件名是清单要求的（默认 winhttp.dll）。</summary>
    public void FixProxy(string gameDir)
    {
        var wanted = _manifest.MelonLoader.ProxyDll;
        var wantedPath = Path.Combine(gameDir, wanted);
        var proxies = EnvInspector.FindBootstrapProxies(gameDir);

        if (proxies.Count == 0)
            throw new InvalidOperationException("未找到 MelonLoader 引导文件，请重新安装 MelonLoader");

        if (File.Exists(wantedPath) && !EnvInspector.IsBootstrap(wantedPath))
            throw new InvalidOperationException(
                $"游戏目录已有一个不属于 MelonLoader 的 {wanted}（可能来自其他工具），请先手动处理后再安装");

        if (proxies.Count == 1 && proxies[0].Equals(wanted, StringComparison.OrdinalIgnoreCase))
        {
            _log($"✔ 加载器入口为 {wanted}");
            return;
        }

        // 保留一个改名为目标名，其余删除，避免重复加载
        var keep = proxies.Contains(wanted, StringComparer.OrdinalIgnoreCase) ? wanted : proxies[0];
        foreach (var p in proxies.Where(p => !p.Equals(keep, StringComparison.OrdinalIgnoreCase)))
            File.Delete(Path.Combine(gameDir, p));
        if (!keep.Equals(wanted, StringComparison.OrdinalIgnoreCase))
            File.Move(Path.Combine(gameDir, keep), wantedPath);
        _log($"✔ 加载器入口已改为 {wanted}（兼容新版 Windows 11）");
    }

    /// <summary>安装/更新指定的 mod（含必需依赖）。</summary>
    public async Task InstallModsAsync(string gameDir, IEnumerable<ModInfo> selected, CancellationToken ct)
    {
        EnsureGameNotRunning();
        var modsDir = Path.Combine(gameDir, "Mods");
        Directory.CreateDirectory(modsDir);

        foreach (var mod in WithRequirements(selected))
        {
            ct.ThrowIfCancellationRequested();
            var dest = Path.Combine(modsDir, mod.File);
            var installed = File.Exists(dest) ? EnvInspector.NormalizeVersion(EnvInspector.TryFileVersion(dest)) : null;
            if (installed != null && File.Exists(dest) && Downloader.HashMatches(dest, mod.Sha256))
            {
                _log($"✔ {mod.DisplayName} {mod.Version} 已是最新");
                continue;
            }
            if (installed != null && EnvInspector.CompareVersions(installed, mod.Version) > 0)
            {
                _log($"✔ {mod.DisplayName} 本地版本 {installed} 比清单的 {mod.Version} 新，保留不动");
                continue;
            }

            _log(installed == null ? $"▶ 安装 {mod.DisplayName} {mod.Version}" : $"▶ 更新 {mod.DisplayName} {installed} → {mod.Version}");
            var file = await _downloader.DownloadAsync(mod, ct);
            File.Copy(file, dest, true);
            _log($"✔ {mod.DisplayName} 已安装到 Mods\\{mod.File}");
        }
    }

    public void UninstallMods(string gameDir, IEnumerable<ModInfo> selected)
    {
        EnsureGameNotRunning();
        var modsDir = Path.Combine(gameDir, "Mods");
        foreach (var mod in selected)
        {
            var path = Path.Combine(modsDir, mod.File);
            if (!File.Exists(path))
            {
                _log($"- {mod.DisplayName} 未安装，跳过");
                continue;
            }
            File.Delete(path);
            _log($"✔ 已卸载 {mod.DisplayName}");
        }
    }

    /// <summary>把必需依赖加进安装列表（依赖排在前面）。</summary>
    private List<ModInfo> WithRequirements(IEnumerable<ModInfo> selected)
    {
        var result = new List<ModInfo>();
        void Add(ModInfo m, int depth)
        {
            if (depth > 10 || result.Contains(m)) return;
            foreach (var reqId in m.Requires)
            {
                var req = _manifest.FindMod(reqId);
                if (req == null) _log($"⚠ {m.DisplayName} 依赖的 {reqId} 不在清单中");
                else Add(req, depth + 1);
            }
            if (!result.Contains(m)) result.Add(m);
        }
        foreach (var m in selected) Add(m, 0);
        return result;
    }
}
