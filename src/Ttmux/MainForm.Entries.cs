using System.Diagnostics;
using Ttmux.Core.Config;
using Ttmux.Core.Hosts;
using Ttmux.Core.Macro;
using Ttmux.Core.Workspace;
using Ttmux.Core.Security;
using Ttmux.Panes;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>ホストとマクロの登録(画面から)、自動化のマクロを流す。</summary>
internal sealed partial class MainForm
{
    private string MacroFolder => _settings.MacroFolder ?? "";

    /// <summary>登録した内容を hosts.json へ書き、一覧を作り直す。</summary>
    private bool SaveHosts(HostsFile file)
    {
        try
        {
            HostsStore.Save(_paths.HostsFile, file, _lockKey);
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            MessageBox.Show(this, $"登録を保存できませんでした。\r\n{ex.Message}", "登録", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return false;
        }
        RefreshSidebar();
        return true;
    }

    /// <summary>左上の ＋ のメニュー。</summary>
    private void ShowAddMenu(Control owner, Point at)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add("ホストを登録…", null, (_, _) => OpenEntryForm(LaunchKind.Host, null, null, null));
        menu.Items.Add("マクロを登録…", null, (_, _) => OpenEntryForm(LaunchKind.Automation, null, null, null));
        menu.Items.Add("グループを作る…", null, (_, _) => OpenGroupForm(null));
        menu.Items.Add("環境(本番・検証・開発など)を編集…", null, (_, _) => OpenEnvironmentForm(null));
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("hosts.json を直接開く(上級者向け)", null, (_, _) => EditHostsFile());
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(owner, at);
    }

    private void OpenAddNode(object? tag)
    {
        if (tag is AddNode a) OpenEntryForm(a.Kind, a.Group, a.Sub, null);
        else if (tag is AddGroupNode) OpenGroupForm(null);
    }

    /// <summary>新しく登録する画面を開く。macroPath はフォルダーのマクロを登録するときに渡す。</summary>
    private void OpenEntryForm(LaunchKind kind, string? group, string? sub, string? macroPath)
    {
        var file = LoadHostsForEdit();
        if (file == null) return;
        using var dlg = new EntryForm(file, MacroFolder, kind, group, sub, macroPath);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (SaveHosts(file)) SetHint($"「{NameOf(dlg.Result)}」を登録しました。");
    }

    /// <summary>登録してあるホストかマクロを直す。</summary>
    private void EditEntry(LaunchItem item)
    {
        var file = LoadHostsForEdit();
        if (file == null) return;
        var entry = FindEntry(file, item);
        if (entry == null)
        {
            MessageBox.Show(this, "登録が見つかりません。ほかで書き換えられたかもしれません。", "登録", MessageBoxButtons.OK, MessageBoxIcon.Information);
            RefreshSidebar();
            return;
        }
        using var dlg = new EntryForm(file, MacroFolder, entry);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (SaveHosts(file)) SetHint($"「{NameOf(dlg.Result)}」の登録を直しました。");
    }

    /// <summary>登録を削除する。マクロのファイルは消さない。ワークスペースで使っていれば、そのことを伝えて聞く。</summary>
    private void DeleteEntry(LaunchItem item)
    {
        var file = LoadHostsForEdit();
        if (file == null) return;
        var entry = FindEntry(file, item);
        if (entry == null) { RefreshSidebar(); return; }
        var kind = entry is HostEntry ? "ホスト" : "マクロ";
        var text = $"{kind}「{item.Name}」の登録を削除します。\r\nマクロのファイルは消しません(マクロのフォルダーの中なら「未登録のマクロ」に戻ります)。";
        var users = WorkspacesUsing(item.Name);
        if (users.Count > 0)
            text += $"\r\n\r\nワークスペース「{string.Join("」「", users)}」がこの名前で開いています。削除すると、そこでは開けなくなります。\r\n\r\n削除しますか?";
        var answer = MessageBox.Show(this, text, $"{kind}を削除", MessageBoxButtons.OKCancel,
            users.Count > 0 ? MessageBoxIcon.Warning : MessageBoxIcon.Question, MessageBoxDefaultButton.Button2);
        if (answer != DialogResult.OK) return;
        if (entry is HostEntry h) file.Hosts.Remove(h);
        if (entry is MacroEntry m) file.Macros.Remove(m);
        if (SaveHosts(file)) SetHint($"{kind}「{item.Name}」の登録を削除しました。");
    }

    /// <summary>その名前を open / macro で使っているワークスペースの名前。</summary>
    private List<string> WorkspacesUsing(string name)
    {
        var result = new List<string>();
        foreach (var path in WorkspaceFiles())
        {
            try
            {
                var script = WorkspaceScript.Parse(MacroText.Decode(File.ReadAllBytes(path)), Path.GetFileNameWithoutExtension(path));
                if (script.Tabs.SelectMany(t => t.Items).Any(i => string.Equals(i.Value, name, StringComparison.CurrentCultureIgnoreCase)))
                    result.Add(Path.GetFileNameWithoutExtension(path));
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                // 読めないワークスペースは数えない
            }
        }
        return result;
    }

    private static object? FindEntry(HostsFile file, LaunchItem item) => item.Kind switch
    {
        LaunchKind.Host => file.Hosts.FirstOrDefault(h => string.Equals(h.Name?.Trim(), item.Name, StringComparison.CurrentCultureIgnoreCase)),
        LaunchKind.Automation => file.Macros.FirstOrDefault(m => string.Equals(m.Name?.Trim(), item.Name, StringComparison.CurrentCultureIgnoreCase)),
        _ => null,
    };

    private static string NameOf(object? entry) => entry switch
    {
        HostEntry h => h.Name,
        MacroEntry m => m.Name,
        _ => "",
    };

    /// <summary>グループを作る(existing が null)か、直す。</summary>
    private void OpenGroupForm(string? existing)
    {
        var file = LoadHostsForEdit();
        if (file == null) return;
        var group = HostsEdit.FindGroup(file, existing);
        if (group == null && existing != null)
        {
            // ホストに書いてあるだけで、グループの欄に無いグループ
            HostsEdit.EnsureGroup(file, existing, null);
            group = HostsEdit.FindGroup(file, existing);
        }
        using var dlg = new GroupForm(file, group);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (SaveHosts(file)) SetHint(group == null ? $"グループ「{dlg.Result?.Name}」を作りました。中の「＋ 登録…」からホストやマクロを入れられます。" : $"グループ「{dlg.Result?.Name}」を直しました。");
    }

    private void DeleteGroup(string name)
    {
        var file = LoadHostsForEdit();
        if (file == null) return;
        var count = HostsEdit.CountIn(file, name);
        var text = count == 0
            ? $"グループ「{name}」を削除します。"
            : $"グループ「{name}」には {count} 件のホストとマクロが入っています。\r\n削除しても中の登録は消さず、「グループなし」へ移します。\r\n\r\n削除しますか?";
        if (MessageBox.Show(this, text, "グループを削除", MessageBoxButtons.OKCancel, count == 0 ? MessageBoxIcon.Question : MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        HostsEdit.DeleteGroup(file, name);
        if (SaveHosts(file)) SetHint($"グループ「{name}」を削除しました。");
    }

    private void DeleteSub(string group, string sub)
    {
        var file = LoadHostsForEdit();
        if (file == null) return;
        var count = HostsEdit.CountInSub(file, group, sub);
        var text = count == 0
            ? $"サブグループ「{group} › {sub}」を削除します。"
            : $"サブグループ「{group} › {sub}」には {count} 件のホストとマクロが入っています。\r\n削除しても中の登録は消さず、「{group}」の直下へ移します。\r\n\r\n削除しますか?";
        if (MessageBox.Show(this, text, "サブグループを削除", MessageBoxButtons.OKCancel, count == 0 ? MessageBoxIcon.Question : MessageBoxIcon.Warning, MessageBoxDefaultButton.Button2) != DialogResult.OK) return;
        HostsEdit.DeleteSub(file, group, sub);
        if (SaveHosts(file)) SetHint($"サブグループ「{group} › {sub}」を削除しました。");
    }

    private void RenameSub(string group, string sub)
    {
        var file = LoadHostsForEdit();
        if (file == null) return;
        var name = TextPrompt.Ask(this, "サブグループの名前を変える", "新しい名前", sub)?.Trim();
        if (string.IsNullOrEmpty(name) || name == sub) return;
        var error = HostsEdit.RenameSub(file, group, sub, name);
        if (error != null)
        {
            MessageBox.Show(this, error, "サブグループ", MessageBoxButtons.OK, MessageBoxIcon.Information);
            return;
        }
        if (SaveHosts(file)) SetHint($"サブグループの名前を「{name}」に変えました。");
    }

    /// <summary>環境(本番・検証・開発など)の一覧を開く。select はそこを選んだ状態で開く。</summary>
    private void OpenEnvironmentForm(string? select)
    {
        var file = LoadHostsForEdit();
        if (file == null) return;
        using var dlg = new EnvironmentForm(file, select);
        if (dlg.ShowDialog(this) != DialogResult.OK) return;
        if (SaveHosts(file)) SetHint("環境を保存しました。");
    }

    /// <summary>一覧で選んでいるものを削除する(Delete キー)。</summary>
    private void DeleteSelectedNode()
    {
        switch (_hostTree.SelectedNode?.Tag)
        {
            case HostNode { Item.Kind: not LaunchKind.Folder } h:
                DeleteEntry(h.Item);
                break;
            case GroupNode { Section: not LaunchKind.Folder } g when g.Group.Length > 0:
                if (g.Sub == null) DeleteGroup(g.Group);
                else DeleteSub(g.Group, g.Sub);
                break;
        }
    }

    private void ShowHostMenu(LaunchItem item, Point at)
    {
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem(item.Name) { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        switch (item.Kind)
        {
            case LaunchKind.Host:
                menu.Items.Add("このタブで開く", null, (_, _) => _ = LaunchAsync(item, _sidebarHosts, false));
                menu.Items.Add("新しいタブで開く", null, (_, _) => _ = LaunchAsync(item, _sidebarHosts, true));
                break;
            case LaunchKind.Automation:
                menu.Items.Add(new ToolStripMenuItem("選んでいるペインで実行", null, (_, _) => RunInFocusedPane(item)) { Enabled = FocusedTerminal() != null });
                menu.Items.Add("新しい Tera Term で実行", null, (_, _) => _ = LaunchAsync(item, _sidebarHosts, false));
                break;
            default:
                menu.Items.Add("このタブで開く", null, (_, _) => _ = LaunchAsync(item, _sidebarHosts, false));
                menu.Items.Add("新しいタブで開く", null, (_, _) => _ = LaunchAsync(item, _sidebarHosts, true));
                menu.Items.Add(new ToolStripSeparator());
                menu.Items.Add("ホストとして登録…", null, (_, _) => OpenEntryForm(LaunchKind.Host, null, null, item.MacroPath));
                menu.Items.Add("マクロ(自動化)として登録…", null, (_, _) => OpenEntryForm(LaunchKind.Automation, null, null, item.MacroPath));
                break;
        }
        if (item.MacroPath != null)
            menu.Items.Add("マクロを編集", null, (_, _) => OpenInEditor(item.MacroPath));
        if (item.Kind != LaunchKind.Folder)
        {
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add("登録を編集…", null, (_, _) => EditEntry(item));
            if (item.Kind == LaunchKind.Host)
                menu.Items.Add(item.Env == null ? "環境を編集…" : $"環境「{item.Env}」を編集…", null, (_, _) => OpenEnvironmentForm(item.Env));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("削除…", null, (_, _) => DeleteEntry(item)) { ShortcutKeyDisplayString = "Delete" });
        }
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(_hostTree, at);
    }

    private void ShowGroupMenu(GroupNode node, Point at)
    {
        if (node.Section == LaunchKind.Folder || node.Group.Length == 0) return;
        var menu = new ContextMenuStrip();
        menu.Items.Add(new ToolStripMenuItem(node.Sub == null ? node.Group : $"{node.Group} › {node.Sub}") { Enabled = false });
        menu.Items.Add(new ToolStripSeparator());
        menu.Items.Add("ここにホストを登録…", null, (_, _) => OpenEntryForm(LaunchKind.Host, node.Group, node.Sub, null));
        menu.Items.Add("ここにマクロを登録…", null, (_, _) => OpenEntryForm(LaunchKind.Automation, node.Group, node.Sub, null));
        menu.Items.Add(new ToolStripSeparator());
        if (node.Sub == null)
        {
            menu.Items.Add("グループを編集…", null, (_, _) => OpenGroupForm(node.Group));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("グループを削除…", null, (_, _) => DeleteGroup(node.Group)) { ShortcutKeyDisplayString = "Delete" });
        }
        else
        {
            menu.Items.Add("サブグループの名前を変える…", null, (_, _) => RenameSub(node.Group, node.Sub));
            menu.Items.Add($"グループ「{node.Group}」を編集…", null, (_, _) => OpenGroupForm(node.Group));
            menu.Items.Add(new ToolStripSeparator());
            menu.Items.Add(new ToolStripMenuItem("サブグループを削除…", null, (_, _) => DeleteSub(node.Group, node.Sub)) { ShortcutKeyDisplayString = "Delete" });
        }
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(_hostTree, at);
    }

    private void ShowSectionMenu(LaunchKind kind, Point at)
    {
        if (kind == LaunchKind.Folder) return;
        var menu = new ContextMenuStrip();
        menu.Items.Add(kind == LaunchKind.Host ? "ホストを登録…" : "マクロを登録…", null, (_, _) => OpenEntryForm(kind, null, null, null));
        menu.Items.Add("グループを作る…", null, (_, _) => OpenGroupForm(null));
        if (kind == LaunchKind.Host) menu.Items.Add("環境(本番・検証・開発など)を編集…", null, (_, _) => OpenEnvironmentForm(null));
        menu.Closed += (_, _) => BeginInvoke(menu.Dispose);
        menu.Show(_hostTree, at);
    }

    /// <summary>
    /// 一覧やランチャーで選んだものを動かす。ホストとフォルダーのマクロは Tera Term を開き、
    /// 自動化のマクロは選んでいるペインに流す。
    /// </summary>
    internal Task ActivateAsync(LaunchItem item, HostsFile hosts, bool newTab)
    {
        if (item.Kind != LaunchKind.Automation) return LaunchAsync(item, hosts, newTab);
        RunInFocusedPane(item);
        return Task.CompletedTask;
    }

    private PaneView? FocusedTerminal() => CurrentTab?.FocusedPane is { Host.HasChild: true } p ? p : null;

    /// <summary>自動化のマクロを、選んでいるペインの Tera Term につないで流す(ttpmacro /D=)。</summary>
    private void RunInFocusedPane(LaunchItem item)
    {
        if (item.MacroPath == null || !File.Exists(item.MacroPath))
        {
            MessageBox.Show(this, $"マクロが見つかりません。\r\n{item.MacroPath}", "マクロ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        var pane = FocusedTerminal();
        if (pane == null)
        {
            var answer = MessageBox.Show(this,
                "マクロを流すペインがありません。先にホストを開いて、そのペインを選んでください。\r\n\r\n新しい Tera Term を開いて、そこで実行しますか?",
                "マクロ", MessageBoxButtons.YesNo, MessageBoxIcon.Information, MessageBoxDefaultButton.Button2);
            if (answer == DialogResult.Yes) _ = LaunchAsync(item, _sidebarHosts, false);
            return;
        }
        var ttpmacro = Path.Combine(Path.GetDirectoryName(_settings.TeraTermPath) ?? "", "ttpmacro.exe");
        if (!File.Exists(ttpmacro))
        {
            MessageBox.Show(this, $"ttpmacro.exe が見つかりません。設定で Tera Term の場所を確かめてください。\r\n{ttpmacro}", "マクロ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
            return;
        }
        try
        {
            var topic = (pane.Host.Child.ToInt64() & 0xFFFFFFFF).ToString("X8");
            Process.Start(new ProcessStartInfo(ttpmacro, $"/D={topic} \"{item.MacroPath}\"")
            {
                UseShellExecute = false,
                WorkingDirectory = Path.GetDirectoryName(item.MacroPath) ?? "",
            })?.Dispose();
            SetHint($"「{item.Name}」を {pane.PaneName} で実行しています。");
            pane.FocusTerminal();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"マクロを実行できませんでした。\r\n{ex.Message}", "マクロ", MessageBoxButtons.OK, MessageBoxIcon.Warning);
        }
    }
}
