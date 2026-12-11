using Ttmux.Core.Logs;
using Ttmux.Core.TeraTerm;
using Ttmux.Memo;
using Ttmux.Panes;

namespace Ttmux;

/// <summary>ペインのログをメモのタブへ取り込む。元のログファイルは読むだけ。</summary>
internal sealed partial class MainForm
{
    private const long MaxLogBytes = 8L * 1024 * 1024;

    private void AddLogMenu(ContextMenuStrip menu, PaneView pane)
    {
        var log = new ToolStripMenuItem("ログをメモへ");
        log.DropDownItems.Add(new ToolStripMenuItem("ログのコピーを取り込む(編集できる)…", null, (_, _) => ImportLogCopy(pane)));
        log.DropDownItems.Add(new ToolStripMenuItem("ログを読み取り専用で取り込む(追従)…", null, (_, _) => FollowLog(pane)));
        log.DropDownItems.Add(new ToolStripSeparator());
        log.DropDownItems.Add(new ToolStripMenuItem("Tera Term のログを始める…", null, (_, _) =>
        {
            if (!TeraTermMenu.OpenLogStart(pane.Host)) SetHint("Tera Term の「ファイル › ログ」が見つかりませんでした。「Tera Term のメニュー」から開いてください。");
        }) { Enabled = pane.Host.Menu != IntPtr.Zero });
        menu.Items.Add(log);
    }

    /// <summary>ログの中身をいまの時点で写して、編集できるメモにする。</summary>
    private void ImportLogCopy(PaneView pane)
    {
        var path = AskLogFile(pane, "メモに写すログ");
        if (path == null) return;
        try
        {
            var follower = new LogFollower(path);
            var skipped = follower.SkipToTail(MaxLogBytes);
            var text = LogText.Clean(follower.ReadNew());
            if (skipped) text = DropFirstLine(text);
            var tab = AddMemoTab(title: $"{pane.PaneName} のログ");
            tab.Memo!.AppendText(text);
            SetHint(skipped ? "ログが大きいので、最後の 8 MB だけ写しました。元のログはそのままです。" : "ログを写しました。元のログはそのままです。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetHint($"ログを読めませんでした: {ex.Message}");
        }
    }

    /// <summary>ログを読み取り専用で開き、増えた行を追い続ける。</summary>
    private void FollowLog(PaneView pane)
    {
        var path = AskLogFile(pane, "追い続けるログ");
        if (path == null) return;
        var open = _tabs.FindIndex(t => t.Memo?.FollowingLog != null && string.Equals(t.Memo.FollowingLog, path, StringComparison.OrdinalIgnoreCase));
        if (open >= 0)
        {
            _tabBar.SelectedIndex = open;
            return;
        }
        LogFollower follower;
        try
        {
            follower = new LogFollower(path);
            if (follower.SkipToTail(MaxLogBytes)) SetHint("ログが大きいので、最後の 8 MB から追います。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            SetHint($"ログを読めませんでした: {ex.Message}");
            return;
        }
        var memo = new MemoView(null, follower) { Dock = DockStyle.Fill, Visible = false };
        _paneArea.Controls.Add(memo);
        memo.BringToFront();
        var tab = AddTab($"{pane.PaneName} のログ(追従)", MemoTabColor);
        tab.Memo = memo;
        ShowCurrentTab();
        memo.FocusEditor();
    }

    private static string DropFirstLine(string text)
    {
        var nl = text.IndexOf('\n');
        return nl < 0 ? text : text[(nl + 1)..];
    }

    /// <summary>ログファイルを選んでもらう。Tera Term のログの置き場所から、いちばん新しいものを選んでおく。</summary>
    private string? AskLogFile(PaneView pane, string title)
    {
        var dirs = LogFolders().Where(Directory.Exists).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var since = SafeStartTime(pane);
        var newest = dirs
            .SelectMany(d => SafeFiles(d))
            .Where(f => f.LastWriteTime >= since)
            .OrderByDescending(f => f.LastWriteTime)
            .FirstOrDefault();
        using var dlg = new OpenFileDialog
        {
            Title = $"{title}({pane.PaneName})",
            Filter = "ログ (*.log;*.txt)|*.log;*.txt|すべてのファイル (*.*)|*.*",
            InitialDirectory = newest?.DirectoryName ?? dirs.FirstOrDefault() ?? "",
            FileName = newest?.Name ?? "",
            ReadOnlyChecked = true,
        };
        return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
    }

    private IEnumerable<string> LogFolders()
    {
        var baseIni = TeraTermIni.FindBase(_settings.TeraTermIniPath,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), _settings.TeraTermPath);
        if (baseIni != null)
        {
            string? configured = null;
            try
            {
                configured = TeraTermIni.ReadValue(File.ReadAllText(baseIni, System.Text.Encoding.Latin1), "LogDefaultPath");
            }
            catch (IOException)
            {
            }
            if (!string.IsNullOrWhiteSpace(configured)) yield return Environment.ExpandEnvironmentVariables(configured);
        }
        var docs = Environment.GetFolderPath(Environment.SpecialFolder.MyDocuments);
        yield return Path.Combine(docs, "teraterm5");
        yield return Path.Combine(docs, "teraterm");
        if (Path.GetDirectoryName(_settings.TeraTermPath) is { Length: > 0 } dir) yield return dir;
        yield return docs;
    }

    private static DateTime SafeStartTime(PaneView pane)
    {
        try
        {
            return pane.Process?.StartTime ?? DateTime.MinValue;
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.ComponentModel.Win32Exception)
        {
            return DateTime.MinValue;
        }
    }

    private static IEnumerable<FileInfo> SafeFiles(string dir)
    {
        try
        {
            return new DirectoryInfo(dir).EnumerateFiles("*.log").Concat(new DirectoryInfo(dir).EnumerateFiles("*.txt")).ToList();
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            return Array.Empty<FileInfo>();
        }
    }
}
