using System.Diagnostics;
using Ttmux.Core.Config;
using Ttmux.Core.Hosts;
using Ttmux.Core.Security;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>ランチャーとホスト一覧。</summary>
internal sealed partial class MainForm
{
    /// <summary>登録を読む。読めなければ(ロック中など)空。</summary>
    private HostsFile LoadHosts() => TryLoadHosts(out var file, out _) ? file : new HostsFile();

    private bool TryLoadHosts(out HostsFile file, out string? error)
    {
        try
        {
            file = HostsStore.Load(_paths.HostsFile, _lockKey);
            error = null;
            return true;
        }
        catch (Exception ex) when (ex is HostsLockedException or UnlockException)
        {
            file = new HostsFile();
            error = ex.Message;
            return false;
        }
    }

    /// <summary>登録を書き換えるために読む。読めなければ知らせて null(暗号化したファイルを平文で上書きしないため)。</summary>
    private HostsFile? LoadHostsForEdit()
    {
        if (_locked) return null;
        string? error;
        try
        {
            if (TryLoadHosts(out var file, out error)) return file;
        }
        catch (IOException ex)
        {
            error = ex.Message;
        }
        MessageBox.Show(this, $"登録のファイルを読めません。\r\n{error}", "登録", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        return null;
    }

    private List<LaunchItem> BuildLaunchItems(HostsFile hosts) =>
        HostCatalog.Build(hosts, _settings.MacroFolder, HostCatalog.FindMacros(_settings.MacroFolder));

    private static Dictionary<string, Color> GroupColors(HostsFile hosts) =>
        hosts.Groups.Where(g => !string.IsNullOrEmpty(g.Name))
            .GroupBy(g => g.Name).ToDictionary(g => g.Key, g => ColorText.Parse(g.First().Color, Theme.Neutral));

    private static Dictionary<string, Color> EnvColors(HostsFile hosts) =>
        hosts.Environments.Where(e => !string.IsNullOrEmpty(e.Name))
            .GroupBy(e => e.Name).ToDictionary(e => e.Key, e => ColorText.Parse(e.First().Bg, Theme.Neutral));

    /// <summary>ランチャーを開く(トリガーのあと f)。</summary>
    private void OpenLauncher()
    {
        if (_locked) return;
        var hosts = LoadHosts();
        var items = BuildLaunchItems(hosts);
        var hint = "候補がありません。左の一覧の ＋ からホストを登録するか、「設定」でマクロのフォルダーを指定してください。";
        var dlg = new LauncherForm(items, GroupColors(hosts), EnvColors(hosts), hint);
        var screen = RectangleToScreen(ClientRectangle);
        dlg.Location = new Point(screen.X + (screen.Width - dlg.Width) / 2, screen.Y + LogicalToDeviceUnits(60));
        dlg.FormClosed += (_, _) =>
        {
            var item = dlg.DialogResult == DialogResult.OK ? dlg.Selected : null;
            var newTab = dlg.OpenInNewTab;
            dlg.Dispose();
            if (item != null) _ = ActivateAsync(item, hosts, newTab);
            else CurrentTab?.FocusedPane?.FocusTerminal();
        };
        dlg.Show(this);
    }

    /// <summary>ランチャーの候補を開く。</summary>
    internal async Task LaunchAsync(LaunchItem item, HostsFile hosts, bool newTab, Panes.WorkspaceTab? tab = null)
    {
        var groupColor = item.Group != null && GroupColors(hosts).TryGetValue(item.Group, out var c) ? c : Theme.Neutral;
        if (item.MacroPath != null && !File.Exists(item.MacroPath))
        {
            MessageBox.Show(this, $"マクロが見つかりません。\r\n{item.MacroPath}", "ランチャー", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        if (newTab) tab = AddTab(string.IsNullOrEmpty(item.Group) ? item.Name : item.GroupPath, groupColor);
        var ini = PrepareColorIni(item, hosts);
        var pane = await OpenPaneAsync(item.Name, item.MacroPath, item.Host, item.Args, ini, groupColor, tab);
        if (pane != null && ini != null && HostColors.TryResolve(item, hosts, out var fg, out var bg))
            pane.TermColors = new Core.TeraTerm.ColorPair(fg, bg);
    }

    /// <summary>Tera Term の色を付けるための設定ファイル。色が無ければ null。</summary>
    private partial string? PrepareColorIni(LaunchItem item, HostsFile hosts);

    /// <summary>hosts.json をエディタで開く。無ければ見本を作る。</summary>
    private void EditHostsFile()
    {
        if (_locked) return;
        if (_lockFile != null || HostsStore.IsEncrypted(_paths.HostsFile))
        {
            MessageBox.Show(this, "ロックを使っている間は、登録のファイルを暗号化しているので、エディタでは開けません。画面から登録してください。", "登録", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (!File.Exists(_paths.HostsFile))
        {
            JsonStore.Save(_paths.HostsFile, new HostsFile());
            SetHint("hosts.json を作りました。書き方は README の「ホストとマクロの登録」を見てください。保存すると一覧に反映されます。");
        }
        OpenInEditor(_paths.HostsFile);
    }

    /// <summary>設定のエディタ(既定はメモ帳)でファイルを開く。</summary>
    internal void OpenInEditor(string path)
    {
        try
        {
            Process.Start(new ProcessStartInfo(_settings.EditorPath, $"\"{path}\"") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"エディタを開けませんでした。設定でエディタの場所を確かめてください。\r\n{ex.Message}", "エディタ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
