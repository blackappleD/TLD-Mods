using System.Reflection;
using System.Text.Json;
using System.Text.Json.Serialization;

namespace TLDModInstaller;

/// <summary>mods.json 的数据结构。</summary>
public sealed class Manifest
{
    public int SchemaVersion { get; set; }
    public string Updated { get; set; } = "";
    public GameInfo Game { get; set; } = new();
    public Package DotnetRuntime { get; set; } = new();
    public Package MelonLoader { get; set; } = new();
    public List<ModInfo> Mods { get; set; } = new();

    public const int SupportedSchema = 1;

    /// <summary>远程清单地址，按顺序尝试；第二个是 jsDelivr CDN（国内通常可访问）。</summary>
    public static readonly string[] RemoteUrls =
    {
        "https://raw.githubusercontent.com/blackappleD/TLD-Mods/main/mods.json",
        "https://cdn.jsdelivr.net/gh/blackappleD/TLD-Mods@main/mods.json",
    };

    private static readonly JsonSerializerOptions JsonOptions = new()
    {
        PropertyNameCaseInsensitive = true,
        ReadCommentHandling = JsonCommentHandling.Skip,
        AllowTrailingCommas = true,
    };

    public static Manifest Parse(string json)
    {
        var m = JsonSerializer.Deserialize<Manifest>(json, JsonOptions)
                ?? throw new InvalidDataException("清单为空");
        if (m.SchemaVersion > SupportedSchema)
            throw new InvalidDataException($"清单格式版本 {m.SchemaVersion} 过新，请下载新版安装器");
        return m;
    }

    public static Manifest LoadEmbedded()
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream("mods.json")
                      ?? throw new InvalidOperationException("缺少内置清单");
        using var r = new StreamReader(s);
        return Parse(r.ReadToEnd());
    }

    /// <summary>依次尝试远程地址，全部失败则用内置清单。</summary>
    public static async Task<(Manifest manifest, string source)> LoadAsync(HttpClient http, Action<string> log)
    {
        foreach (var url in RemoteUrls)
        {
            try
            {
                using var cts = new CancellationTokenSource(TimeSpan.FromSeconds(8));
                var json = await http.GetStringAsync(url + "?t=" + DateTime.UtcNow.Ticks / TimeSpan.TicksPerMinute, cts.Token);
                var m = Parse(json);
                return (m, new Uri(url).Host);
            }
            catch (Exception e)
            {
                log($"获取在线清单失败（{new Uri(url).Host}）：{Short(e)}");
            }
        }
        return (LoadEmbedded(), "内置清单");
    }

    public ModInfo? FindMod(string id) => Mods.FirstOrDefault(m => m.Id.Equals(id, StringComparison.OrdinalIgnoreCase));

    internal static string Short(Exception e) => e is TaskCanceledException or OperationCanceledException ? "超时" : e.Message;
}

public sealed class GameInfo
{
    public string Name { get; set; } = "The Long Dark";
    public int SteamAppId { get; set; } = 305620;
    public string Exe { get; set; } = "tld.exe";
    public string TestedVersion { get; set; } = "";
    public string UnityVersion { get; set; } = "";
}

/// <summary>可下载的文件（运行时、MelonLoader、mod 共用）。</summary>
public class Package
{
    public string Name { get; set; } = "";
    public string Version { get; set; } = "";
    public string File { get; set; } = "";
    public string Sha256 { get; set; } = "";
    public string Homepage { get; set; } = "";
    public List<string> Urls { get; set; } = new();

    // 仅 dotnetRuntime / melonLoader 使用
    public string MajorMinor { get; set; } = "";
    public string ProxyDll { get; set; } = "winhttp.dll";
}

public sealed class ModInfo : Package
{
    public string Id { get; set; } = "";
    public string Author { get; set; } = "";
    public string Description { get; set; } = "";
    public bool Library { get; set; }
    public List<string> Requires { get; set; } = new();
    public List<string> Recommends { get; set; } = new();

    [JsonIgnore] public string DisplayName => string.IsNullOrEmpty(Name) ? Id : Name;
}
