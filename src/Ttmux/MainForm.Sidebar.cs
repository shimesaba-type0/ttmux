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

    /// <summary>「ホスト」「マクロ」「未登録のマクロ」の見出し。</summary>
    private sealed record SectionNode(LaunchKind Kind);

    /// <summary>グループ(Sub が null)かサブグループ。Group が "" ならグループなし。</summary>
    private sealed record GroupNode(LaunchKind Section, string Group, string? Sub);

    /// <summary>押すと登録の画面を開く「＋ 登録…」の行。</summary>
    private sealed record AddNode(LaunchKind Kind, string? Group, string? Sub);

    /// <summary>押すとグループを作る画面を開く行。</summary>
    private sealed record AddGroupNode;

    private bool _sidebarBuilt;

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
        var add = new Button { Text = "＋", Width = 28, Height = 24, Dock = DockStyle.Right, FlatStyle = FlatStyle.Flat, ForeColor = Theme.Text };
        add.FlatAppearance.BorderSize = 0;
        add.Click += (_, _) => ShowAddMenu(add, new Point(0, add.Height));
        new ToolTip().SetToolTip(add, "ホストやマクロを登録する");
        head.Controls.Add(add);
        head.Controls.Add(refresh);
        _sidebar.Controls.Add(_hostTree);
        _sidebar.Controls.Add(head);

        _hostTree.DrawNode += DrawHostNode;
        _hostTree.NodeMouseDoubleClick += (_, e) =>
        {
            if (e.Node.Tag is HostNode h) _ = ActivateAsync(h.Item, _sidebarHosts, ModifierKeys.HasFlag(Keys.Shift));
            else if (e.Node.Tag is WorkspaceNode w) _ = RunWorkspaceAsync(w.Path);
        };
        _hostTree.KeyDown += (_, e) =>
        {
            if (e.KeyCode == Keys.Delete && e.Modifiers == Keys.None)
            {
                e.SuppressKeyPress = true;
                DeleteSelectedNode();
                return;
            }
            if (e.KeyCode != Keys.Enter) return;
            if (_hostTree.SelectedNode?.Tag is HostNode h)
            {
                e.SuppressKeyPress = true;
                _ = ActivateAsync(h.Item, _sidebarHosts, e.Shift);
            }
            else if (_hostTree.SelectedNode?.Tag is AddNode or AddGroupNode)
            {
                e.SuppressKeyPress = true;
                OpenAddNode(_hostTree.SelectedNode.Tag);
            }
            else if (_hostTree.SelectedNode?.Tag is WorkspaceNode w)
            {
                e.SuppressKeyPress = true;
                _ = RunWorkspaceAsync(w.Path);
            }
        };
        _hostTree.NodeMouseClick += (_, e) =>
        {
            if (e.Button == MouseButtons.Left && e.Node.Tag is AddNode or AddGroupNode)
            {
                var tag = e.Node.Tag;
                BeginInvoke(() => OpenAddNode(tag)); // 木の選択が落ち着いてから開く
                return;
            }
            if (e.Button != MouseButtons.Right) return;
            _hostTree.SelectedNode = e.Node;
            if (e.Node.Tag is HostNode h) ShowHostMenu(h.Item, e.Location);
            else if (e.Node.Tag is GroupNode g) ShowGroupMenu(g, e.Location);
            else if (e.Node.Tag is SectionNode sec) ShowSectionMenu(sec.Kind, e.Location);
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

    /// <summary>hosts.json とマクロのフォルダーを読み直して、一覧を作り直す。開いていたグループはそのまま。</summary>
    private void RefreshSidebar()
    {
        if (_locked)
        {
            _hostTree.Nodes.Clear(); // ロック中は一覧を出さない
            return;
        }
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
            .Where(n => n.Nodes.Count > 0 && !n.IsExpanded).Select(n => n.FullPath).ToHashSet();
        var selected = _hostTree.SelectedNode?.FullPath;

        _hostTree.BeginUpdate();
        _hostTree.Nodes.Clear();
        var hostSection = AddSection(LaunchKind.Host, "ホスト(接続)", "ssh などへつなぐマクロ。ダブルクリックで開きます");
        FillSection(hostSection, LaunchKind.Host, items.Where(i => i.Kind == LaunchKind.Host), hosts, withAdd: true);
        hostSection.Nodes.Add(new TreeNode("＋ グループを作る…") { Tag = new AddGroupNode(), ToolTipText = "場所や用途でまとめるグループ" });

        var macroSection = AddSection(LaunchKind.Automation, "マクロ(自動化)", "つないだあとの操作を自動化するマクロ。ダブルクリックで、選んでいるペインに流します");
        FillSection(macroSection, LaunchKind.Automation, items.Where(i => i.Kind == LaunchKind.Automation), hosts, withAdd: true);

        var folder = items.Where(i => i.Kind == LaunchKind.Folder).ToList();
        if (folder.Count > 0)
        {
            var folderSection = AddSection(LaunchKind.Folder, "未登録のマクロ(フォルダー)", $"マクロのフォルダーにあって、まだ登録していない .ttl({folder.Count} 件)。右クリックで登録できます");
            FillSection(folderSection, LaunchKind.Folder, folder, hosts, withAdd: false);
            if (!_sidebarBuilt) collapsed.Add(folderSection.FullPath);
        }

        var ws = new TreeNode("ワークスペース") { Tag = "workspaces", ToolTipText = "右クリックで新しく作れます" };
        foreach (var file in WorkspaceFiles())
            ws.Nodes.Add(new TreeNode(Path.GetFileNameWithoutExtension(file)) { Tag = new WorkspaceNode(file), ToolTipText = file });
        if (ws.Nodes.Count == 0) ws.Nodes.Add(new TreeNode("(右クリックで作れます)") { ForeColor = Theme.SubText });
        _hostTree.Nodes.Add(ws);

        foreach (var n in _hostTree.Nodes.Cast<TreeNode>().SelectMany(Flatten).Where(n => n.Nodes.Count > 0))
            if (!collapsed.Contains(n.FullPath)) n.Expand();
        if (selected != null)
            _hostTree.SelectedNode = _hostTree.Nodes.Cast<TreeNode>().SelectMany(Flatten).FirstOrDefault(n => n.FullPath == selected);
        _hostTree.ShowNodeToolTips = true;
        _hostTree.EndUpdate();
        _sidebarBuilt = true;
    }

    private TreeNode AddSection(LaunchKind kind, string text, string tip)
    {
        var node = new TreeNode(text) { Tag = new SectionNode(kind), ToolTipText = tip };
        _hostTree.Nodes.Add(node);
        return node;
    }

    /// <summary>
    /// 見出しの下に、グループ → サブグループ → 項目を並べる。登録の見出しでは、
    /// まだ空のグループも出して、それぞれに「＋ 登録…」を置く。
    /// </summary>
    private void FillSection(TreeNode section, LaunchKind kind, IEnumerable<LaunchItem> source, HostsFile hosts, bool withAdd)
    {
        var items = source.ToList();
        var groups = new List<(string Name, List<string> Subs)>();
        if (withAdd) groups.AddRange(hosts.Groups.Where(g => !string.IsNullOrWhiteSpace(g.Name)).Select(g => (g.Name, g.Subs.ToList())));
        foreach (var name in items.Select(i => i.Group).Where(g => !string.IsNullOrWhiteSpace(g)).Distinct(StringComparer.CurrentCultureIgnoreCase))
            if (!groups.Any(g => string.Equals(g.Name, name, StringComparison.CurrentCultureIgnoreCase))) groups.Add((name!, new List<string>()));
        if (!withAdd) groups.Sort((a, b) => StringComparer.CurrentCulture.Compare(a.Name, b.Name));

        string addText = kind == LaunchKind.Host ? "＋ ホストを登録…" : "＋ マクロを登録…";
        foreach (var (name, declaredSubs) in groups)
        {
            var inGroup = items.Where(i => string.Equals(i.Group, name, StringComparison.CurrentCultureIgnoreCase)).ToList();
            var groupNode = new TreeNode(name) { Tag = new GroupNode(kind, name, null) };
            section.Nodes.Add(groupNode);
            var subs = declaredSubs.ToList();
            foreach (var s in inGroup.Select(i => i.Sub).Where(s => !string.IsNullOrWhiteSpace(s)))
                if (!subs.Any(x => string.Equals(x, s, StringComparison.CurrentCultureIgnoreCase))) subs.Add(s!);
            if (!withAdd) subs.Sort(StringComparer.CurrentCulture);
            foreach (var sub in subs)
            {
                var subNode = new TreeNode(sub) { Tag = new GroupNode(kind, name, sub) };
                groupNode.Nodes.Add(subNode);
                AddItems(subNode, inGroup.Where(i => string.Equals(i.Sub, sub, StringComparison.CurrentCultureIgnoreCase)));
                if (withAdd) subNode.Nodes.Add(new TreeNode(addText) { Tag = new AddNode(kind, name, sub) });
            }
            AddItems(groupNode, inGroup.Where(i => string.IsNullOrWhiteSpace(i.Sub) || !subs.Any(x => string.Equals(x, i.Sub, StringComparison.CurrentCultureIgnoreCase))));
            if (withAdd) groupNode.Nodes.Add(new TreeNode(addText) { Tag = new AddNode(kind, name, null) });
        }
        AddItems(section, items.Where(i => string.IsNullOrWhiteSpace(i.Group)));
        if (withAdd)
            section.Nodes.Add(new TreeNode(addText + (groups.Count > 0 ? "(グループなし)" : "")) { Tag = new AddNode(kind, null, null) });
    }

    private void AddItems(TreeNode parent, IEnumerable<LaunchItem> items)
    {
        foreach (var item in items.OrderBy(i => i.Name, StringComparer.CurrentCulture))
            parent.Nodes.Add(new TreeNode(item.Name) { Tag = new HostNode(item), ToolTipText = Describe(item) });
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
        var heading = e.Node.Tag is SectionNode or "workspaces";
        var font = heading || e.Node.Tag is GroupNode { Sub: null } ? new Font(_hostTree.Font, FontStyle.Bold) : _hostTree.Font;
        try
        {
            Color? chip = e.Node.Tag switch
            {
                "workspaces" => Theme.Prefix,
                SectionNode => Theme.Accent,
                GroupNode { Sub: null } gn => ColorText.Parse(HostsEdit.FindGroup(_sidebarHosts, gn.Group)?.Color, Theme.Neutral),
                HostNode h when h.Item.Env != null => ColorText.Parse(_sidebarHosts.Environments.FirstOrDefault(en => en.Name == h.Item.Env)?.Bg, Theme.Neutral),
                HostNode h when h.Item.Bg != null => ColorText.Parse(h.Item.Bg, Theme.Neutral),
                _ => null,
            };
            if (chip is { } c)
            {
                var isGroup = e.Node.Tag is GroupNode or SectionNode or "workspaces";
                var size = isGroup ? 4 : 10;
                var h = isGroup ? bounds.Height - 8 : 10;
                using var b = new SolidBrush(c);
                g.FillRectangle(b, x, bounds.Y + (bounds.Height - h) / 2, size, h);
                if (e.Node.Tag is HostNode) using (var p = new Pen(Theme.Line)) g.DrawRectangle(p, x, bounds.Y + (bounds.Height - h) / 2, size, h);
                x += size + 6;
            }
            var color = e.Node.Tag is AddNode or AddGroupNode ? Theme.Accent
                : e.Node.Tag is HostNode { Item.Kind: LaunchKind.Folder } ? Theme.SubText
                : e.Node.ForeColor.IsEmpty ? Theme.Text : e.Node.ForeColor;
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
