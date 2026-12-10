using System.Diagnostics;
using System.Text.Json;

namespace TLDModInstaller;

public sealed class MainForm : Form
{
    private readonly HttpClient _http = new() { Timeout = Timeout.InfiniteTimeSpan };
    private Manifest _manifest = Manifest.LoadEmbedded();
    private EnvState? _env;
    private CancellationTokenSource? _cts;
    private bool _busy;

    // 控件
    private readonly TextBox _gameDir = new() { Dock = DockStyle.Fill };
    private readonly Button _browse = new() { Text = "浏览…", AutoSize = true };
    private readonly Button _detect = new() { Text = "自动查找", AutoSize = true };
    private readonly ListView _envList = MakeList(false);
    private readonly ListView _modList = MakeList(true);
    private readonly CheckBox _preferMirror = new() { Text = "下载优先使用国内可访问的镜像（GitHub 慢时勾选）", AutoSize = true };
    private readonly Button _installAll = new() { Text = "一键安装（环境 + 勾选的 Mod）", AutoSize = true };
    private readonly Button _fixEnv = new() { Text = "仅安装/修复环境", AutoSize = true };
    private readonly Button _uninstall = new() { Text = "卸载勾选的 Mod", AutoSize = true };
    private readonly Button _openDir = new() { Text = "打开 Mods 目录", AutoSize = true };
    private readonly Button _launch = new() { Text = "启动游戏", AutoSize = true };
    private readonly Button _refresh = new() { Text = "刷新", AutoSize = true };
    private readonly Button _cancel = new() { Text = "取消", AutoSize = true, Enabled = false };
    private readonly ProgressBar _progress = new() { Dock = DockStyle.Fill, Height = 18 };
    private readonly Label _status = new() { AutoSize = true, Anchor = AnchorStyles.Left, Text = "" };
    private readonly TextBox _log = new()
    {
        Dock = DockStyle.Fill, Multiline = true, ReadOnly = true, ScrollBars = ScrollBars.Vertical,
        Font = new Font("Consolas", 9f), BackColor = SystemColors.Window,
    };

    public MainForm()
    {
        Text = $"漫漫长夜 Mod 安装器  v{Application.ProductVersion.Split('+')[0]}";
        Font = new Font("Microsoft YaHei UI", 9f);
        AutoScaleMode = AutoScaleMode.Dpi;
        ClientSize = new Size(900, 720);
        MinimumSize = new Size(760, 600);
        StartPosition = FormStartPosition.CenterScreen;

        _envList.Columns.Add("项目", 130);
        _envList.Columns.Add("状态", 150);
        _envList.Columns.Add("说明", 560);
        _modList.Columns.Add("Mod", 180);
        _modList.Columns.Add("已安装", 80);
        _modList.Columns.Add("最新", 70);
        _modList.Columns.Add("说明", 510);

        BuildLayout();
        WireEvents();
    }

    private static ListView MakeList(bool checkBoxes) => new()
    {
        Dock = DockStyle.Fill, View = View.Details, FullRowSelect = true, CheckBoxes = checkBoxes,
        HeaderStyle = ColumnHeaderStyle.Nonclickable, ShowItemToolTips = true,
    };

    private void BuildLayout()
    {
        var root = new TableLayoutPanel { Dock = DockStyle.Fill, Padding = new Padding(10), ColumnCount = 1, RowCount = 6 };
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Absolute, 190));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.AutoSize));
        root.RowStyles.Add(new RowStyle(SizeType.Percent, 50));

        var dirRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 4 };
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dirRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        dirRow.Controls.Add(new Label { Text = "游戏目录：", AutoSize = true, Anchor = AnchorStyles.Left }, 0, 0);
        dirRow.Controls.Add(_gameDir, 1, 0);
        dirRow.Controls.Add(_browse, 2, 0);
        dirRow.Controls.Add(_detect, 3, 0);

        var envBox = new GroupBox { Text = "环境检查", Dock = DockStyle.Fill };
        envBox.Controls.Add(_envList);
        var modBox = new GroupBox { Text = "Mod 列表（勾选要安装或卸载的 Mod）", Dock = DockStyle.Fill };
        modBox.Controls.Add(_modList);

        var buttons = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = true };
        buttons.Controls.AddRange(new Control[] { _installAll, _fixEnv, _uninstall, _openDir, _launch, _refresh, _cancel });
        var opts = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true };
        opts.Controls.Add(_preferMirror);

        var progressRow = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 2 };
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.Percent, 100));
        progressRow.ColumnStyles.Add(new ColumnStyle(SizeType.AutoSize));
        progressRow.Controls.Add(_progress, 0, 0);
        progressRow.Controls.Add(_status, 1, 0);

        root.Controls.Add(dirRow, 0, 0);
        root.Controls.Add(envBox, 0, 1);
        root.Controls.Add(modBox, 0, 2);
        root.Controls.Add(opts, 0, 3);
        var actions = new TableLayoutPanel { Dock = DockStyle.Top, AutoSize = true, ColumnCount = 1 };
        actions.Controls.Add(buttons, 0, 0);
        actions.Controls.Add(progressRow, 0, 1);
        root.Controls.Add(actions, 0, 4);
        var logBox = new GroupBox { Text = "日志", Dock = DockStyle.Fill };
        logBox.Controls.Add(_log);
        root.Controls.Add(logBox, 0, 5);
        Controls.Add(root);
    }

    private void WireEvents()
    {
        Load += async (_, _) => await OnLoadAsync();
        FormClosing += (_, e) =>
        {
            if (_busy && MessageBox.Show(this, "正在安装，确定要退出吗？", Text, MessageBoxButtons.YesNo, MessageBoxIcon.Warning) != DialogResult.Yes)
                e.Cancel = true;
            else
                _cts?.Cancel();
        };
        _browse.Click += (_, _) => Browse();
        _detect.Click += (_, _) => AutoDetect(true);
        _gameDir.Leave += (_, _) => { SaveSettings(); RefreshState(); };
        _gameDir.KeyDown += (_, e) => { if (e.KeyCode == Keys.Enter) { SaveSettings(); RefreshState(); } };
        _refresh.Click += async (_, _) => await ReloadManifestAsync();
        _openDir.Click += (_, _) => OpenModsDir();
        _launch.Click += (_, _) => LaunchGame();
        _cancel.Click += (_, _) => _cts?.Cancel();
        _preferMirror.CheckedChanged += (_, _) => SaveSettings();
        _modList.ItemChecked += OnModChecked;

        _installAll.Click += async (_, _) => await RunAsync("安装", async (ops, dir, ct) =>
        {
            await ops.EnsureEnvironmentAsync(dir, ct);
            var mods = CheckedMods();
            if (mods.Count > 0) await ops.InstallModsAsync(dir, mods, ct);
            else Log("（没有勾选 Mod，只安装了环境）");
        });
        _fixEnv.Click += async (_, _) => await RunAsync("修复环境", (ops, dir, ct) => ops.EnsureEnvironmentAsync(dir, ct));
        _uninstall.Click += async (_, _) =>
        {
            var mods = CheckedMods();
            if (mods.Count == 0) { MessageBox.Show(this, "请先勾选要卸载的 Mod", Text); return; }
            if (MessageBox.Show(this, "确定卸载：\n" + string.Join("\n", mods.Select(m => m.DisplayName)), Text,
                    MessageBoxButtons.OKCancel, MessageBoxIcon.Question) != DialogResult.OK) return;
            await RunAsync("卸载", (ops, dir, _) => { ops.UninstallMods(dir, mods); return Task.CompletedTask; });
        };
    }

    // ───────────── 启动 ─────────────

    private async Task OnLoadAsync()
    {
        var settings = LoadSettings();
        _preferMirror.Checked = settings.PreferMirror;
        if (!string.IsNullOrEmpty(settings.GameDir) && GameLocator.IsGameDir(settings.GameDir, _manifest.Game))
            _gameDir.Text = settings.GameDir;
        else
            AutoDetect(false);

        RefreshState();
        await ReloadManifestAsync();
    }

    private async Task ReloadManifestAsync()
    {
        SetStatus("正在获取最新 Mod 列表…");
        var (m, source) = await Manifest.LoadAsync(_http, Log);
        _manifest = m;
        Log($"Mod 列表来源：{source}（更新于 {m.Updated}），推荐 MelonLoader {m.MelonLoader.Version}，测试游戏版本 {m.Game.TestedVersion}");
        SetStatus("");
        RefreshState();
    }

    private void AutoDetect(bool userClicked)
    {
        var dir = GameLocator.Find(_manifest.Game);
        if (dir != null)
        {
            _gameDir.Text = dir;
            Log($"已找到游戏目录：{dir}");
            SaveSettings();
        }
        else
        {
            Log("没有自动找到游戏目录，请点「浏览…」手动选择《漫漫长夜》的安装文件夹（里面有 tld.exe）");
            if (userClicked) MessageBox.Show(this, "没有找到游戏，请手动选择安装目录（包含 tld.exe 的文件夹）。", Text);
        }
        RefreshState();
    }

    private void Browse()
    {
        using var dlg = new FolderBrowserDialog { Description = "选择《漫漫长夜》安装目录（包含 tld.exe）", UseDescriptionForTitle = true };
        if (Directory.Exists(_gameDir.Text)) dlg.InitialDirectory = _gameDir.Text;
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (!GameLocator.IsGameDir(dlg.SelectedPath, _manifest.Game))
        {
            MessageBox.Show(this, "这个目录里没有 tld.exe，请选择游戏安装目录。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        _gameDir.Text = dlg.SelectedPath;
        SaveSettings();
        RefreshState();
    }

    // ───────────── 状态显示 ─────────────

    private void RefreshState()
    {
        var dir = _gameDir.Text.Trim();
        _env = EnvInspector.Inspect(dir, _manifest);

        _envList.BeginUpdate();
        _envList.Items.Clear();
        foreach (var item in _env.Items)
        {
            var lvi = new ListViewItem(new[] { item.Title, LevelIcon(item.Level) + " " + item.Status, item.Detail })
            {
                ForeColor = item.Level switch
                {
                    CheckLevel.Ok => Color.ForestGreen,
                    CheckLevel.Warning => Color.DarkOrange,
                    CheckLevel.Error => Color.Firebrick,
                    _ => SystemColors.WindowText,
                },
                ToolTipText = item.Detail,
            };
            _envList.Items.Add(lvi);
        }
        _envList.EndUpdate();

        var previouslyChecked = _modList.Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => ((ModInfo)i.Tag!).Id).ToHashSet();
        bool firstFill = _modList.Items.Count == 0;
        _suppressCheckEvents = true;
        _modList.BeginUpdate();
        _modList.Items.Clear();
        foreach (var mod in _manifest.Mods)
        {
            string? installed = null;
            if (_env.GameFound)
            {
                var path = Path.Combine(dir, "Mods", mod.File);
                if (File.Exists(path)) installed = EnvInspector.NormalizeVersion(EnvInspector.TryFileVersion(path)) ?? "?";
            }
            string desc = mod.Description;
            if (mod.Recommends.Count > 0) desc += $"（建议同时安装 {string.Join("、", mod.Recommends)}）";
            if (mod.Requires.Count > 0) desc += $"（需要 {string.Join("、", mod.Requires)}）";

            var lvi = new ListViewItem(new[] { mod.DisplayName, installed ?? "未安装", mod.Version, desc })
            {
                Tag = mod,
                ToolTipText = $"{mod.DisplayName} {mod.Version}\n{desc}\n作者：{mod.Author}\n{mod.Homepage}",
                Checked = firstFill ? (installed != null || !mod.Library) : previouslyChecked.Contains(mod.Id),
            };
            if (installed != null && installed != "?" && EnvInspector.CompareVersions(installed, mod.Version) < 0)
            {
                lvi.SubItems[1].Text = installed + " ↑";
                lvi.ForeColor = Color.DarkOrange;
                lvi.ToolTipText += "\n有新版本，安装即可更新";
            }
            _modList.Items.Add(lvi);
        }
        _modList.EndUpdate();
        _suppressCheckEvents = false;
        if (firstFill) ApplyRecommends();

        bool ok = _env.GameFound && !_busy;
        _installAll.Enabled = _fixEnv.Enabled = _uninstall.Enabled = _openDir.Enabled = ok;
        _launch.Enabled = _env.GameFound && !_busy;
    }

    private static string LevelIcon(CheckLevel l) => l switch
    {
        CheckLevel.Ok => "✔",
        CheckLevel.Warning => "⚠",
        CheckLevel.Error => "✘",
        _ => "ℹ",
    };

    private bool _suppressCheckEvents;

    private void OnModChecked(object? sender, ItemCheckedEventArgs e)
    {
        if (_suppressCheckEvents || !e.Item.Checked) return;
        ApplyRecommends();
    }

    /// <summary>勾选某个 mod 时，自动勾上它需要/推荐的 mod（用户仍可手动取消推荐项）。</summary>
    private void ApplyRecommends()
    {
        _suppressCheckEvents = true;
        var wanted = _modList.Items.Cast<ListViewItem>().Where(i => i.Checked)
            .SelectMany(i => ((ModInfo)i.Tag!).Requires.Concat(((ModInfo)i.Tag!).Recommends))
            .ToHashSet(StringComparer.OrdinalIgnoreCase);
        foreach (ListViewItem i in _modList.Items)
            if (wanted.Contains(((ModInfo)i.Tag!).Id)) i.Checked = true;
        _suppressCheckEvents = false;
    }

    private List<ModInfo> CheckedMods() =>
        _modList.Items.Cast<ListViewItem>().Where(i => i.Checked).Select(i => (ModInfo)i.Tag!).ToList();

    // ───────────── 执行操作 ─────────────

    private async Task RunAsync(string what, Func<InstallerOps, string, CancellationToken, Task> action)
    {
        if (_busy) return;
        var dir = _gameDir.Text.Trim();
        if (!GameLocator.IsGameDir(dir, _manifest.Game))
        {
            MessageBox.Show(this, "请先选择正确的游戏目录。", Text);
            return;
        }
        if (EnvInspector.IsGameRunning(_manifest.Game))
        {
            MessageBox.Show(this, "游戏正在运行，请先退出游戏。", Text, MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _busy = true;
        _cts = new CancellationTokenSource();
        SetBusy(true);
        Log($"──── 开始{what} ────");
        var progress = new Progress<(long done, long? total)>(p =>
        {
            if (p.total is > 0)
            {
                _progress.Style = ProgressBarStyle.Continuous;
                _progress.Value = (int)Math.Clamp(p.done * 100 / p.total.Value, 0, 100);
                SetStatus($"{p.done / 1024.0 / 1024:0.0} / {p.total.Value / 1024.0 / 1024:0.0} MB");
            }
            else
            {
                _progress.Style = ProgressBarStyle.Marquee;
                SetStatus($"{p.done / 1024.0 / 1024:0.0} MB");
            }
        });
        var downloader = new Downloader(_http, Log, progress) { PreferMirror = _preferMirror.Checked };
        var ops = new InstallerOps(_manifest, downloader, Log);
        try
        {
            await Task.Run(() => action(ops, dir, _cts.Token));
            Log($"──── {what}完成 ────");
            var env = EnvInspector.Inspect(dir, _manifest);
            if (what != "卸载" && env.EnvironmentReady && !env.AssembliesGenerated)
                Log("提示：首次启动游戏时 MelonLoader 会生成程序集，需要几分钟，期间看起来像卡住，请耐心等待。");
            SetStatus($"{what}完成");
        }
        catch (OperationCanceledException)
        {
            Log($"──── 已取消 ────");
            SetStatus("已取消");
        }
        catch (UnauthorizedAccessException e)
        {
            Log("✘ 没有写入权限：" + e.Message);
            Log("  请右键安装器选择「以管理员身份运行」后重试。");
            SetStatus("失败");
            MessageBox.Show(this, "没有写入游戏目录的权限，请以管理员身份运行安装器后重试。", Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        catch (Exception e)
        {
            Log("✘ " + e.Message);
            SetStatus("失败");
            MessageBox.Show(this, e.Message, Text, MessageBoxButtons.OK, MessageBoxIcon.Error);
        }
        finally
        {
            _busy = false;
            SetBusy(false);
            RefreshState();
        }
    }

    private void SetBusy(bool busy)
    {
        foreach (var c in new Control[] { _installAll, _fixEnv, _uninstall, _refresh, _browse, _detect, _gameDir, _launch, _modList })
            c.Enabled = !busy;
        _cancel.Enabled = busy;
        _progress.Style = busy ? ProgressBarStyle.Marquee : ProgressBarStyle.Continuous;
        if (!busy) _progress.Value = 0;
        UseWaitCursor = busy;
    }

    private void OpenModsDir()
    {
        var dir = Path.Combine(_gameDir.Text.Trim(), "Mods");
        Directory.CreateDirectory(dir);
        Process.Start(new ProcessStartInfo("explorer.exe", $"\"{dir}\"") { UseShellExecute = true });
    }

    private void LaunchGame()
    {
        try
        {
            Process.Start(new ProcessStartInfo($"steam://rungameid/{_manifest.Game.SteamAppId}") { UseShellExecute = true });
            Log("已通过 Steam 启动游戏");
        }
        catch (Exception e)
        {
            Log("启动失败：" + e.Message);
        }
    }

    // ───────────── 日志 / 状态 ─────────────

    private void Log(string msg)
    {
        if (InvokeRequired) { BeginInvoke(() => Log(msg)); return; }
        _log.AppendText($"[{DateTime.Now:HH:mm:ss}] {msg}{Environment.NewLine}");
    }

    private void SetStatus(string msg)
    {
        if (InvokeRequired) { BeginInvoke(() => SetStatus(msg)); return; }
        _status.Text = msg;
    }

    // ───────────── 设置持久化 ─────────────

    private sealed class Settings
    {
        public string? GameDir { get; set; }
        public bool PreferMirror { get; set; }
    }

    private static string SettingsPath =>
        Path.Combine(Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "TLDModInstaller", "settings.json");

    private static Settings LoadSettings()
    {
        try { return JsonSerializer.Deserialize<Settings>(File.ReadAllText(SettingsPath)) ?? new(); }
        catch { return new(); }
    }

    private void SaveSettings()
    {
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(SettingsPath)!);
            File.WriteAllText(SettingsPath, JsonSerializer.Serialize(new Settings { GameDir = _gameDir.Text.Trim(), PreferMirror = _preferMirror.Checked }));
        }
        catch { }
    }
}
