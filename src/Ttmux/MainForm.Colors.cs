using Ttmux.Core.Hosts;
using Ttmux.Core.TeraTerm;

namespace Ttmux;

/// <summary>Tera Term の色。</summary>
internal sealed partial class MainForm
{
    private partial string? PrepareColorIni(LaunchItem item, HostsFile hosts) =>
        HostColors.TryResolve(item, hosts, out var fg, out var bg) ? ColorIniFor(fg, bg) : null;

    /// <summary>
    /// 元の Tera Term の設定ファイルを写して、文字色と背景色だけ差し替えたファイルを作る。
    /// 元のファイルが見つからなければ null(色なしで開く)。
    /// </summary>
    internal string? ColorIniFor(RgbColor fg, RgbColor bg)
    {
        var baseIni = TeraTermIni.FindBase(_settings.TeraTermIniPath,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), _settings.TeraTermPath);
        if (baseIni == null)
        {
            SetHint("Tera Term の設定ファイル(TERATERM.INI)が見つからないので、色は付けずに開きます。設定で場所を指定できます。");
            return null;
        }
        try
        {
            Directory.CreateDirectory(_paths.TempDir);
            var text = File.ReadAllText(baseIni, System.Text.Encoding.Latin1);
            var path = Path.Combine(_paths.TempDir, TeraTermIni.ColorFileName(fg, bg));
            File.WriteAllText(path, TeraTermIni.WithVtColor(text, fg, bg), System.Text.Encoding.Latin1);
            return path;
        }
        catch (IOException ex)
        {
            SetHint($"色の設定ファイルを作れませんでした: {ex.Message}");
            return null;
        }
    }
}
