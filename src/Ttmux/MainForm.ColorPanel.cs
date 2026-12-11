using System.Diagnostics;
using Ttmux.Core.Config;
using Ttmux.Core.TeraTerm;
using Ttmux.Panes;

namespace Ttmux;

/// <summary>ペインの色パネルと、動いている Tera Term への色の反映。</summary>
internal sealed partial class MainForm
{
    private ColorPanelForm? _colorPanel;
    private readonly System.Windows.Forms.Timer _colorDebounce = new() { Interval = 150 };
    private (PaneView Pane, ColorPair Colors)? _pendingColor;
    private Process? _colorMacro;

    private void OpenColorPanel(PaneView pane)
    {
        _colorPanel?.Close();
        var start = pane.TermColors ?? CurrentTeraTermColors() ?? new ColorPair(new RgbColor(255, 255, 255), new RgbColor(0, 0, 0));
        var hosts = LoadHosts();
        var envColors = hosts.Environments
            .Select(e => RgbColor.TryParse(e.Fg, out var fg) && RgbColor.TryParse(e.Bg, out var bg) ? new ColorPair(fg, bg) : (ColorPair?)null)
            .OfType<ColorPair>();
        var panel = new ColorPanelForm(pane.PaneName, start, envColors, _settings.MyColors);
        panel.ColorChanged += c => QueueLiveColor(pane, c);
        panel.MyColorsChanged += () => JsonStore.Save(_paths.SettingsFile, _settings);
        panel.OpenTeraTermSetup += () =>
        {
            panel.Close();
            if (!TeraTermMenu.OpenWindowSetup(pane.Host))
                SetHint("Tera Term の「設定 › ウィンドウ」が見つかりませんでした。右クリックの「Tera Term のメニュー」から開いてください。");
        };
        panel.FormClosed += (_, _) =>
        {
            if (_colorPanel == panel) _colorPanel = null;
            pane.TermColors = panel.Current;
            panel.Dispose();
            if (pane.IsHandleCreated && !pane.IsDisposed) pane.FocusTerminal();
        };
        var at = pane.PointToScreen(new Point(Math.Max(0, pane.Width - LogicalToDeviceUnits(420)), LogicalToDeviceUnits(24)));
        var area = Screen.FromControl(this).WorkingArea;
        panel.Location = new Point(Math.Clamp(at.X, area.Left, Math.Max(area.Left, area.Right - LogicalToDeviceUnits(420))), Math.Max(area.Top, at.Y));
        _colorPanel = panel;
        panel.Show(this);
        SetHint("色を選ぶと、その場でペインに反映します。");
    }

    /// <summary>元の Tera Term の設定ファイルにある色。</summary>
    private ColorPair? CurrentTeraTermColors()
    {
        var baseIni = TeraTermIni.FindBase(_settings.TeraTermIniPath,
            Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), _settings.TeraTermPath);
        try
        {
            return baseIni != null && TeraTermIni.TryReadVtColor(File.ReadAllText(baseIni, System.Text.Encoding.Latin1), out var fg, out var bg)
                ? new ColorPair(fg, bg) : null;
        }
        catch (IOException)
        {
            return null;
        }
    }

    /// <summary>スライダーを動かしているあいだは、止まってから 1 回だけ反映する。</summary>
    private void QueueLiveColor(PaneView pane, ColorPair colors)
    {
        _pendingColor = (pane, colors);
        if (_colorDebounce.Tag == null)
        {
            _colorDebounce.Tag = true;
            _colorDebounce.Tick += (_, _) => FlushLiveColor();
        }
        _colorDebounce.Stop();
        _colorDebounce.Start();
    }

    private void FlushLiveColor()
    {
        _colorDebounce.Stop();
        if (_pendingColor is not { } p) return;
        if (_colorMacro is { HasExited: false })
        {
            _colorDebounce.Start(); // 前の反映が終わるのを待つ
            return;
        }
        _pendingColor = null;
        ApplyLiveColor(p.Pane, p.Colors);
    }

    /// <summary>
    /// 動いている Tera Term の色を変える。Tera Term のマクロ(ttpmacro)をそのウィンドウにつないで、
    /// 既定の文字色・背景色を変える制御シーケンスを表示させる。
    /// </summary>
    private void ApplyLiveColor(PaneView pane, ColorPair colors)
    {
        if (!pane.Host.HasChild) return;
        var ttpmacro = Path.Combine(Path.GetDirectoryName(_settings.TeraTermPath) ?? "", "ttpmacro.exe");
        if (!File.Exists(ttpmacro))
        {
            SetHint("ttpmacro.exe が見つからないので、色はその場では変えられません。");
            return;
        }
        try
        {
            Directory.CreateDirectory(_paths.TempDir);
            var ttl = Path.Combine(_paths.TempDir, "live-color.ttl");
            File.WriteAllText(ttl, LiveColorMacro.Build(colors), System.Text.Encoding.ASCII);
            var topic = (pane.Host.Child.ToInt64() & 0xFFFFFFFF).ToString("X8");
            _colorMacro = Process.Start(new ProcessStartInfo(ttpmacro, $"/D={topic} \"{ttl}\"")
            {
                UseShellExecute = false,
                WorkingDirectory = _paths.TempDir,
            });
        }
        catch (Exception ex) when (ex is IOException or System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            SetHint($"色をその場で変えられませんでした: {ex.Message}");
        }
    }
}
