using System.Security.Cryptography;

namespace TLDModInstaller;

/// <summary>按地址列表依次下载，校验 SHA-256，长时间无数据视为卡住并换下一个地址。</summary>
public sealed class Downloader
{
    private static readonly TimeSpan StallTimeout = TimeSpan.FromSeconds(20);

    private readonly HttpClient _http;
    private readonly Action<string> _log;
    private readonly IProgress<(long done, long? total)> _progress;

    public bool PreferMirror { get; set; }

    public Downloader(HttpClient http, Action<string> log, IProgress<(long, long?)> progress)
    {
        _http = http;
        _log = log;
        _progress = progress;
    }

    public static string CacheDir
    {
        get
        {
            var d = Path.Combine(Path.GetTempPath(), "TLDModInstaller");
            Directory.CreateDirectory(d);
            return d;
        }
    }

    /// <summary>下载到缓存目录，返回本地文件路径。缓存中已有且哈希正确则直接复用。</summary>
    public async Task<string> DownloadAsync(Package pkg, CancellationToken ct)
    {
        var target = Path.Combine(CacheDir, $"{Sanitize(pkg.Name)}-{pkg.Version}-{pkg.File}");
        if (File.Exists(target) && HashMatches(target, pkg.Sha256))
        {
            _log($"  使用已下载的 {pkg.File}");
            return target;
        }

        // 和安装器放在同一目录的离线文件（packages\<文件名>）也可直接使用
        var offline = Path.Combine(AppContext.BaseDirectory, "packages", pkg.File);
        if (File.Exists(offline) && HashMatches(offline, pkg.Sha256))
        {
            _log($"  使用离线包 {offline}");
            return offline;
        }

        var urls = OrderUrls(pkg.Urls);
        if (urls.Count == 0) throw new InvalidOperationException($"{pkg.Name} 没有下载地址");

        Exception? last = null;
        foreach (var url in urls)
        {
            ct.ThrowIfCancellationRequested();
            var host = new Uri(url).Host;
            _log($"  下载 {pkg.File}（{host}）…");
            var tmp = target + ".part";
            try
            {
                await DownloadOnceAsync(url, tmp, ct);
                if (!HashMatches(tmp, pkg.Sha256))
                    throw new InvalidDataException("文件校验失败（SHA-256 不一致），可能被篡改或下载不完整");
                File.Move(tmp, target, true);
                _log($"  下载完成，校验通过");
                return target;
            }
            catch (OperationCanceledException) when (ct.IsCancellationRequested)
            {
                TryDelete(tmp);
                throw;
            }
            catch (Exception e)
            {
                TryDelete(tmp);
                last = e;
                _log($"  {host} 下载失败：{Manifest.Short(e)}，尝试下一个地址");
            }
        }
        throw new IOException($"{pkg.Name} 所有下载地址都失败了：{last?.Message}", last);
    }

    private List<string> OrderUrls(List<string> urls)
    {
        if (!PreferMirror) return urls.ToList();
        // 国内优先：非 GitHub 的地址（如 jsDelivr、微软 CDN）排前面
        return urls.OrderBy(u => new Uri(u).Host.Contains("github", StringComparison.OrdinalIgnoreCase) ? 1 : 0).ToList();
    }

    private async Task DownloadOnceAsync(string url, string path, CancellationToken ct)
    {
        using var stall = CancellationTokenSource.CreateLinkedTokenSource(ct);
        stall.CancelAfter(StallTimeout);

        using var resp = await _http.GetAsync(url, HttpCompletionOption.ResponseHeadersRead, stall.Token);
        resp.EnsureSuccessStatusCode();
        long? total = resp.Content.Headers.ContentLength;

        await using var src = await resp.Content.ReadAsStreamAsync(stall.Token);
        await using var dst = new FileStream(path, FileMode.Create, FileAccess.Write, FileShare.None, 81920, true);
        var buf = new byte[81920];
        long done = 0;
        int n;
        while ((n = await src.ReadAsync(buf, stall.Token)) > 0)
        {
            await dst.WriteAsync(buf.AsMemory(0, n), ct);
            done += n;
            stall.CancelAfter(StallTimeout); // 有数据就重置卡住计时
            _progress.Report((done, total));
        }
    }

    public static bool HashMatches(string path, string expected)
    {
        if (string.IsNullOrWhiteSpace(expected)) return true; // 清单未提供哈希时不校验
        using var fs = File.OpenRead(path);
        var hash = Convert.ToHexString(SHA256.HashData(fs));
        return hash.Equals(expected.Trim(), StringComparison.OrdinalIgnoreCase);
    }

    private static string Sanitize(string s) =>
        string.Concat(s.Where(c => char.IsLetterOrDigit(c) || c is '.' or '-' or '_'));

    private static void TryDelete(string p)
    {
        try { if (File.Exists(p)) File.Delete(p); } catch { }
    }
}
