using Ttmux.Core.Hosts;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>左のホスト一覧。グループ(2 段まで) → ホスト。</summary>
internal sealed partial class MainForm
{
    private readonly TreeView _hostTree = new()
    {
        Dock = DockStyle.Fill,
        BorderStyle = BorderStyle.None,
        BackColor = Theme.Back,
        ForeColor = Theme.Text,
        FullRowSelect = true,
        HideSelection = false,
        ShowLines = false,
        ItemHeight = 24,
        DrawMode = TreeViewDrawMode.OwnerDrawText,
    };
    private HostsFile _sidebarHosts = new();
    private FileSystemWatcher? _hostsWatcher;

    private sealed record HostNode(LaunchItem Item);

    private sealed record WorkspaceNode(string Path);

    private FileSystemWatcher? _workspaceWatcher;

    private void SetupSidebar()
    {
        _sidebar.Controls.Clear();
        var head = new Panel { Dock = DockStyle.Top, Height = 28, BackColor = Theme.Back };
        head.Controls.Add(new Label { Text = "ホスト", AutoSize = true, ForeColor = Theme.SubText, Location = new Point(6, 7) });
        var refresh = new Button { Text = "↻", Width = 28, Height = 24, Dock = DockStyle.Right, FlatStyle = FlatStyle.Flat, ForeColor = Theme.Text };
        refresh.FlatAppearance.BorderSize = 0;
        refresh.Click += (_, _) => RefreshSidebar();
        new ToolTip().SetToolTip(refresh, "読み直す");
        var edit = new Button { Text = "✎", Width = 28, Height = 24, Dock = DockStyle.Right, FlatStyle = FlatStyle.Flat, ForeColor = Theme.Text };
        edit.FlatAppearance.BorderSize = 0;
        edit.Click += (_, _) => EditHostsFile();
        new ToolTip().SetToolTip(edit, "ホスト一覧を編集");
        head.Controls.Add(edit);
        head.Controls.Add(refresh);
        _sidebar.Controls.Add(_hostTree);
        _sidebar.Controls.Add(head);

        _hostTree.DrawNode += DrawHostNode;
        _hostTree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node.Tag is HostNode h) _ = LaunchAsync(h.Item, _sidebarHosts, ModifierKeys.HasFlag(Keys.Shift));
            else if (e.Node.Tag is WorkspaceNode w) _ = RunWorkspaceAsync(w.Path);
        };
        _hostTree.KeyDown += (_, e) =>
        {
            if (e.KeyCode != Keys.Enter) return;
            if (_hostTree.SelectedNode?.Tag is HostNode h)
            {
                e.SuppressKeyPress = true;
                _ = LaunchAsync(h.Item, _sidebarHosts, e.Shift);
            }
            else if (_hostTree.SelectedNode?.Tag is WorkspaceNode w)
            {
                e.SuppressKeyPress = true;
                _ = RunWorkspaceAsync(w.Path);
            }
        };
        _hostTree.NodeMouseClick += (_, e) =>
        {
            if (e.Button != MouseButtons.Right) return;
            _hostTree.SelectedNode = e.Node;
            if (e.Node.Tag is HostNode h) ShowHostMenu(h.Item, e.Location);
            else if (e.Node.Tag is WorkspaceNode w) ShowWorkspaceMenu(w.Path, e.Location);
            else if (e.Node.Tag is "workspaces") ShowWorkspaceMenu(null, e.Location);
        };

        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(_paths.HostsFile)!);
            _hostsWatcher = new FileSystemWatcher(Path.GetDirectoryName(_paths.HostsFile)!, Path.GetFileName(_paths.HostsFile))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                SynchronizingObject = this,
                EnableRaisingEvents = true,
            };
            _hostsWatcher.Changed += (_, _) => RefreshSidebar();
            _hostsWatcher.Created += (_, _) => RefreshSidebar();
            _hostsWatcher.Renamed += (_, _) => RefreshSidebar();
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _hostsWatcher = null;
        }
        try
        {
            Directory.CreateDirectory(_paths.WorkspaceDir);
            _workspaceWatcher = new FileSystemWatcher(_paths.WorkspaceDir, "*.wm")
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName,
                SynchronizingObject = this,
                EnableRaisingEvents = true,
            };
            _workspaceWatcher.Created += (_, _) => RefreshSidebar();
            _workspaceWatcher.Deleted += (_, _) => RefreshSidebar();
            _workspaceWatcher.Renamed += (_, _) => RefreshSidebar();
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _workspaceWatcher = null;
        }
        RefreshSidebar();
    }

    private void ShowHostMenu(LaunchItem item, Point at)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem(item.Name) { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("このタブで開く", null, (_, _) => _ = LaunchAsync(item, _sidebarHosts, false));
        menu.Items.Add("新しいタブで開く", null, (_, _) => _ = LaunchAsync(item, _sidebarHosts, true));
        if (item.MacroPath != null)
            menu.Items.Add("マクロを編集", null, (_, _) => OpenInEditor(item.MacroPath));
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(_hostTree, at);
    }

    /// <summary>hosts.json とマクロのフォルダーを読み直して、一覧を作り直す。開いていたグループはそのまま。</summary>
    private void RefreshSidebar()
    {
        HostsFile hosts;
        List<LaunchItem> items;
        try
        {
            hosts = LoadHosts();
            items = BuildLaunchItems(hosts);
        }
        catch (IOException)
        {
            return; // 保存の途中。次の通知で読み直す
        }
        _sidebarHosts = hosts;
        var collapsed = _hostTree.Nodes.Cast<TreeNode>().SelectMany(Flatten)
            .Where(n => n.Tag is string && !n.IsExpanded).Select(n => n.FullPath).ToHashSet();

        _hostTree.BeginUpdate();
        _hostTree.Nodes.Clear();
        var order = hosts.Groups.Select(g => g.Name).ToList();
        foreach (var group in items.GroupBy(i => i.Group ?? "")
                     .OrderBy(g => g.Key == "" ? int.MaxValue : order.IndexOf(g.Key) is var k and >= 0 ? k : int.MaxValue - 1)
                     .ThenBy(g => g.Key, StringComparer.CurrentCulture))
        {
            var groupNode = new TreeNode(group.Key == "" ? "(グループなし)" : group.Key) { Tag = "group" };
            _hostTree.Nodes.Add(groupNode);
            foreach (var sub in group.GroupBy(i => i.Sub ?? "").OrderBy(s => s.Key == "" ? 0 : 1))
            {
                var parent = groupNode;
                if (sub.Key != "")
                {
                    parent = new TreeNode(sub.Key) { Tag = "sub" };
                    groupNode.Nodes.Add(parent);
                }
                foreach (var item in sub.OrderBy(i => i.FromHostsFile ? 0 : 1).ThenBy(i => i.Name, StringComparer.CurrentCulture))
                    parent.Nodes.Add(new TreeNode(item.Name) { Tag = new HostNode(item), ToolTipText = Describe(item) });
            }
        }
        if (_hostTree.Nodes.Count == 0)
            _hostTree.Nodes.Add(new TreeNode("(ホストはまだありません。✎ で書けます)") { ForeColor = Theme.SubText });

        var ws = new TreeNode("ワークスペース") { Tag = "workspaces", ToolTipText = "右クリックで新しく作れます" };
        foreach (var file in WorkspaceFiles())
            ws.Nodes.Add(new TreeNode(Path.GetFileNameWithoutExtension(file)) { Tag = new WorkspaceNode(file), ToolTipText = file });
        if (ws.Nodes.Count == 0) ws.Nodes.Add(new TreeNode("(右クリックで作れます)") { ForeColor = Theme.SubText });
        _hostTree.Nodes.Add(ws);

        foreach (var n in _hostTree.Nodes.Cast<TreeNode>().SelectMany(Flatten).Where(n => n.Tag is string))
            if (!collapsed.Contains(n.FullPath)) n.Expand();
        _hostTree.ShowNodeToolTips = true;
        _hostTree.EndUpdate();
    }

    private static IEnumerable<TreeNode> Flatten(TreeNode n) =>
        new[] { n }.Concat(n.Nodes.Cast<TreeNode>().SelectMany(Flatten));

    private static string Describe(LaunchItem item)
    {
        var parts = new List<string>();
        if (!string.IsNullOrEmpty(item.Host)) parts.Add(item.Host);
        if (!string.IsNullOrEmpty(item.Env)) parts.Add(item.Env);
        if (item.Tags.Count > 0) parts.Add(string.Join(" ", item.Tags.Select(t => "#" + t)));
        if (item.MacroPath != null) parts.Add(Path.GetFileName(item.MacroPath));
        return string.Join("  ", parts);
    }

    /// <summary>グループは色の帯、ホストは環境の色の四角と、タグを薄く出す。</summary>
    private void DrawHostNode(object? sender, DrawTreeNodeEventArgs e)
    {
        if (e.Node == null) return;
        var g = e.Graphics;
        var bounds = new Rectangle(e.Bounds.X, e.Bounds.Y, _hostTree.ClientSize.Width - e.Bounds.X, e.Bounds.Height);
        var selected = (e.State & TreeNodeStates.Selected) != 0;
        using (var back = new SolidBrush(selected ? Theme.Panel : Theme.Back)) g.FillRectangle(back, bounds);

        var x = bounds.X + 2;
        var font = e.Node.Tag is "group" or "workspaces" ? new Font(_hostTree.Font, FontStyle.Bold) : _hostTree.Font;
        try
        {
            Color? chip = e.Node.Tag switch
            {
                "workspaces" => Theme.Prefix,
                "group" => ColorText.Parse(_sidebarHosts.Groups.FirstOrDefault(gr => gr.Name == e.Node.Text)?.Color, Theme.Neutral),
                HostNode h when h.Item.Env != null => ColorText.Parse(_sidebarHosts.Environments.FirstOrDefault(en => en.Name == h.Item.Env)?.Bg, Theme.Neutral),
                HostNode h when h.Item.Bg != null => ColorText.Parse(h.Item.Bg, Theme.Neutral),
                _ => null,
            };
            if (chip is { } c)
            {
                var isGroup = e.Node.Tag is "group" or "workspaces";
                var size = isGroup ? 4 : 10;
                var h = isGroup ? bounds.Height - 8 : 10;
                using var b = new SolidBrush(c);
                g.FillRectangle(b, x, bounds.Y + (bounds.Height - h) / 2, size, h);
                if (e.Node.Tag is HostNode) using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, x, bounds.Y + (bounds.Height - h) / 2, size, h);
                x += size + 6;
            }
            var color = e.Node.ForeColor.IsEmpty ? Theme.Text : e.Node.ForeColor;
            var textSize = TextRenderer.MeasureText(g, e.Node.Text, font);
            TextRenderer.DrawText(g, e.Node.Text, font, new Point(x, bounds.Y + (bounds.Height - textSize.Height) / 2), color);
            if (e.Node.Tag is HostNode hn)
            {
                var extra = string.Join(" ", new[] { hn.Item.Env }.Where(s => !string.IsNullOrEmpty(s)).Concat(hn.Item.Tags.Select(t => "#" + t)));
                if (extra.Length > 0)
                    TextRenderer.DrawText(g, extra, _hostTree.Font, new Point(x + textSize.Width + 4, bounds.Y + (bounds.Height - textSize.Height) / 2), Theme.SubText);
            }
        }
        finally
        {
            if (!ReferenceEquals(font, _hostTree.Font)) font.Dispose();
        }
    }
}
