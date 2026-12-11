using System.Diagnostics;
using Ttmux.Core.Hosts;
using Ttmux.Core.Layout;
using Ttmux.Core.Macro;
using Ttmux.Core.Workspace;
using Ttmux.Panes;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>ワークスペース(.wm): どのホストを、どの並べ方と大きさで、順番に / 一度に開くか。</summary>
internal sealed partial class MainForm
{
    private bool _runningWorkspace;

    private IEnumerable<string> WorkspaceFiles()
    {
        try
        {
            return Directory.Exists(_paths.WorkspaceDir)
                ? Directory.EnumerateFiles(_paths.WorkspaceDir, "*.wm").OrderBy(f => f, StringComparer.CurrentCulture).ToList()
                : Enumerable.Empty<string>();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Enumerable.Empty<string>();
        }
    }

    private void ShowWorkspaceMenu(string? path, Point at)
    {
        var menu = new ContextMenuStrip();
        if (path != null)
        {
            menu.Items.Add(new ToolStripMenuItem(Path.GetFileNameWithoutExtension(path)) { Enabled = false });
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("開く(実行)", null, (_, _) => _ = RunWorkspaceAsync(path));
            menu.Items.Add("編集", null, (_, _) => OpenInEditor(path));
            menu.Items.Add(new ToolStripSeparator());
        }
        menu.Items.Add("新しく作る…", null, (_, _) => NewWorkspace());
        menu.Items.Add("フォルダーを開く", null, (_, _) =>
        {
            Directory.CreateDirectory(_paths.WorkspaceDir);
            Process.Start(new ProcessStartInfo(_paths.WorkspaceDir) { UseShellExecute = true });
        });
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(_hostTree, at);
    }

    private void NewWorkspace()
    {
        var name = TextPrompt.Ask(this, "ワークスペースを作る", "名前", "朝の監視");
        if (string.IsNullOrWhiteSpace(name)) return;
        name = string.Concat(name.Trim().Select(c => Path.GetInvalidFileNameChars().Contains(c) ? '_' : c));
        Directory.CreateDirectory(_paths.WorkspaceDir);
        var path = Path.Combine(_paths.WorkspaceDir, name + ".wm");
        if (!File.Exists(path)) File.WriteAllText(path, WorkspaceScript.Sample, new System.Text.UTF8Encoding(false));
        RefreshSidebar();
        OpenInEditor(path);
        SetHint("見本を書いておきました。書き換えて保存したら、左の一覧でダブルクリックすると開きます。");
    }

    /// <summary>ワークスペースを開く。書き方の間違いや見つからない名前があれば、何も開かずに知らせる。</summary>
    internal async Task RunWorkspaceAsync(string path)
    {
        if (_runningWorkspace)
        {
            SetHint("ほかのワークスペースを開いている途中です。");
            return;
        }
        WorkspaceScript script;
        try
        {
            script = WorkspaceScript.Parse(MacroText.Decode(File.ReadAllBytes(path)), Path.GetFileNameWithoutExtension(path));
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetHint($"ワークスペースを読めませんでした: {ex.Message}");
            return;
        }

        var hosts = LoadHosts();
        var items = BuildLaunchItems(hosts);
        var errors = script.Errors.Select(e => $"{e.Line} 行目: {e.Message}").ToList();
        var plan = new List<(ScriptTab Tab, List<LaunchItem> Items)>();
        foreach (var tab in script.Tabs)
        {
            var list = new List<LaunchItem>();
            foreach (var it in tab.Items)
            {
                var resolved = Resolve(it, items, Path.GetDirectoryName(path)!);
                if (resolved != null) list.Add(resolved);
                else errors.Add($"{it.Line} 行目: 「{it.Value}」が{(it.Kind == ScriptItemKind.Open ? "ホスト一覧にもマクロのフォルダーにも" : "")}見つかりません");
            }
            plan.Add((tab, list));
        }
        if (plan.Count == 0 || plan.All(p => p.Items.Count == 0)) errors.Add("開くもの(open / macro)が書いてありません");
        if (errors.Count > 0)
        {
            MessageBox.Show(this, $"{Path.GetFileName(path)} を開けませんでした。\r\n\r\n{string.Join("\r\n", errors.Take(15))}",
                "ワークスペース", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }

        _runningWorkspace = true;
        try
        {
            foreach (var (st, list) in plan)
            {
                var first = list[0];
                var color = first.Group != null && GroupColors(hosts).TryGetValue(first.Group, out var c) ? c : Theme.Accent;
                var tab = AddTab(st.Title, color);
                if (st.Layout is { } kind) tab.Layout.Kind = kind;
                SetHint($"「{st.Title}」を開いています…");
                if (st.Mode == OpenMode.Parallel)
                {
                    await Task.WhenAll(list.Select(i => LaunchAsync(i, hosts, false, tab)));
                }
                else
                {
                    foreach (var i in list) await LaunchAsync(i, hosts, false, tab);
                }
                ApplySizes(tab, st.Sizes);
            }
            SetHint($"{Path.GetFileNameWithoutExtension(path)} を開きました。");
        }
        finally
        {
            _runningWorkspace = false;
        }
    }

    private LaunchItem? Resolve(ScriptItem it, List<LaunchItem> items, string scriptDir)
    {
        if (it.Kind == ScriptItemKind.Open)
        {
            return items.FirstOrDefault(i => i.FromHostsFile && string.Equals(i.Name, it.Value, StringComparison.OrdinalIgnoreCase))
                ?? items.FirstOrDefault(i => string.Equals(i.Name, it.Value, StringComparison.OrdinalIgnoreCase));
        }
        var value = Environment.ExpandEnvironmentVariables(it.Value);
        var candidates = Path.IsPathRooted(value)
            ? new[] { value }
            : new[] { Path.Combine(scriptDir, value), Path.Combine(_settings.MacroFolder ?? "", value) };
        var file = candidates.FirstOrDefault(File.Exists);
        return file == null ? null : new LaunchItem { Name = Path.GetFileNameWithoutExtension(file), MacroPath = file };
    }

    /// <summary>size の比率を並べ方に当てはめる。数が合わなければ均等のまま。</summary>
    private void ApplySizes(WorkspaceTab tab, List<double> sizes)
    {
        if (sizes.Count == 0) return;
        var group = tab.Layout.Kind == LayoutKind.Rows ? "rows" : "cols";
        var expected = tab.Layout.Kind switch
        {
            LayoutKind.MainSub => 2,
            LayoutKind.Grid => (int)Math.Ceiling(Math.Sqrt(tab.Panes.Count)),
            _ => tab.Panes.Count,
        };
        if (sizes.Count != expected)
        {
            SetHint($"「{tab.Title}」の size は {expected} 個の数を書くと当てはまります(いまは {sizes.Count} 個)。");
            return;
        }
        tab.Layout.Weights[group] = sizes.ToList();
        if (tab == CurrentTab) RelayoutPanes();
    }
}
