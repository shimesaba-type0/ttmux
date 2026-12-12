using System.Diagnostics;
using Ttmux.Core.Config;
using Ttmux.Core.Hosts;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>ランチャーとホスト一覧。</summary>
internal sealed partial class MainForm
{
    private HostsFile LoadHosts() => JsonStore.Load<HostsFile>(_paths.HostsFile);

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
        if (!File.Exists(_paths.HostsFile))
        {
            JsonStore.Save(_paths.HostsFile, HostsFile.Sample());
            SetHint("hosts.json の見本を作りました。書き換えて保存すると、次にランチャーを開いたときから使えます。");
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
