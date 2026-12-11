using Ttmux.Core.Input;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>迷子対策: ペイン番号の大きな表示と、ウィンドウを探す。</summary>
internal sealed partial class MainForm
{
    private NumberOverlay? _numbers;
    private readonly System.Windows.Forms.Timer _numbersTimer = new() { Interval = 4000 };
    private volatile bool _numbersVisible;

    /// <summary>全ペインに大きな番号を出す(トリガーのあと q)。出ている間に数字でそのペインへ。</summary>
    internal void ShowNumbers()
    {
        var tab = CurrentTab;
        if (tab == null || tab.Panes.Count == 0) return;
        _numbers ??= new NumberOverlay();
        var area = _paneArea.RectangleToScreen(_paneArea.ClientRectangle);
        _numbers.SetMarks(area, tab.Panes.Where(p => p.Visible).Select(p => (p.RectangleToScreen(p.ClientRectangle), p.Number)));
        if (!_numbers.Visible) _numbers.Show(this);
        _numbersVisible = true;
        _numbersTimer.Stop();
        _numbersTimer.Start();
        SetHint("数字を押すとそのペインへ移ります。");
    }

    internal void HideNumbers()
    {
        _numbersTimer.Stop();
        _numbersVisible = false;
        _numbers?.Hide();
    }

    private void SetupFind()
    {
        _numbersTimer.Tick += (_, _) => HideNumbers();
        Move += (_, _) => HideNumbers();
        Resize += (_, _) => HideNumbers();
    }

    /// <summary>番号を出している間のキー。扱ったら true(キーは端末へ届けない)。フックのスレッドから呼ばれる。</summary>
    private bool HandleNumberKey(Keys key)
    {
        if (!_numbersVisible) return false;
        int n;
        if (key is >= Keys.D1 and <= Keys.D9) n = key - Keys.D0;
        else if (key is >= Keys.NumPad1 and <= Keys.NumPad9) n = key - Keys.NumPad0;
        else if (key == Keys.Escape) n = 0;
        else return false;
        BeginInvoke(() =>
        {
            HideNumbers();
            var tab = CurrentTab;
            if (n > 0 && tab != null && n <= tab.Panes.Count) FocusPane(tab.Panes[n - 1]);
            else tab?.FocusedPane?.FocusTerminal();
        });
        return true;
    }

    /// <summary>ウィンドウを探す(トリガーのあと w)。</summary>
    internal void FindWindow()
    {
        var targets = new List<FindTarget>();
        for (var ti = 0; ti < _tabs.Count; ti++)
        {
            var tab = _tabs[ti];
            for (var pi = 0; pi < tab.Panes.Count; pi++)
            {
                var pane = tab.Panes[pi];
                var tIndex = ti;
                targets.Add(new FindTarget(pane.PaneName, $"タブ {ti + 1}「{tab.Title}」 #{pi + 1}", pane.HeaderColor, () =>
                {
                    if (tIndex < _tabs.Count && _tabs[tIndex] == tab) _tabBar.SelectedIndex = tIndex;
                    tab.Zoomed = false;
                    ShowCurrentTab();
                    FocusPane(pane);
                    pane.Flash();
                    SetHint($"{pane.PaneName}: タブ「{tab.Title}」");
                }));
            }
        }
        AddMoreFindTargets(targets);
        if (targets.Count == 0)
        {
            SetHint("開いているウィンドウがありません。");
            return;
        }
        var dlg = new FindWindowForm(targets);
        var screen = RectangleToScreen(ClientRectangle);
        dlg.Location = new Point(screen.X + (screen.Width - dlg.Width) / 2, screen.Y + LogicalToDeviceUnits(60));
        dlg.FormClosed += (_, _) =>
        {
            var t = dlg.DialogResult == DialogResult.OK ? dlg.Selected : null;
            dlg.Dispose();
            if (t != null) t.Go();
            else CurrentTab?.FocusedPane?.FocusTerminal();
        };
        dlg.Show(this);
    }

    /// <summary>切り離したウィンドウなど、ほかの探す先(#16 で足す)。</summary>
    partial void AddMoreFindTargets(List<FindTarget> targets);
}
