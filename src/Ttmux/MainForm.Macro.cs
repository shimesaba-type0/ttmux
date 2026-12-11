using System.Diagnostics;
using Ttmux.Panes;

namespace Ttmux;

/// <summary>マクロの編集・ビューワー・ヘルプ。</summary>
internal sealed partial class MainForm
{
    /// <summary>ペインのマクロをエディタで開く。マクロが無ければ選んでもらう(トリガーのあと e)。</summary>
    private void EditMacro(PaneView? pane)
    {
        var path = pane?.MacroPath ?? AskMacroFile("編集するマクロ");
        if (path != null) OpenInEditor(path);
    }

    /// <summary>マクロビューワーを開く(トリガーのあと v)。</summary>
    private void ViewMacro(PaneView? pane)
    {
        var path = pane?.MacroPath ?? AskMacroFile("見るマクロ");
        if (path == null) return;
        if (!File.Exists(path))
        {
            SetHint($"マクロが見つかりません: {path}");
            return;
        }
        var viewer = new MacroViewerForm(path, OpenInEditor, OpenMacroHelp);
        viewer.FormClosed += (_, _) => viewer.Dispose();
        viewer.Show(this);
    }

    private string? AskMacroFile(string title)
    {
        using var dlg = new OpenFileDialog
        {
            Title = title,
            Filter = "Tera Term マクロ (*.ttl)|*.ttl|すべてのファイル (*.*)|*.*",
            InitialDirectory = Directory.Exists(_settings.MacroFolder) ? _settings.MacroFolder : "",
        };
        return dlg.ShowDialog(this) == DialogResult.OK ? dlg.FileName : null;
    }

    /// <summary>
    /// Tera Term のマクロのマニュアルを開く。Tera Term のフォルダーにあるヘルプ(.chm)を使い、無ければ Tera Term のサイトを開く。
    /// </summary>
    internal void OpenMacroHelp()
    {
        var dir = Path.GetDirectoryName(_settings.TeraTermPath) ?? "";
        var chm = new[] { "teratermj.chm", "teraterm.chm" }.Select(n => Path.Combine(dir, n)).FirstOrDefault(File.Exists);
        try
        {
            if (chm != null) Process.Start(new ProcessStartInfo("hh.exe", $"\"{chm}\"") { UseShellExecute = true });
            else Process.Start(new ProcessStartInfo("https://teratermproject.github.io/") { UseShellExecute = true });
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SetHint($"ヘルプを開けませんでした: {ex.Message}");
        }
    }
}
