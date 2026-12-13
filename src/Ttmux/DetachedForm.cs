using Ttmux.Panes;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>切り離したペインを入れておく小さな別ウィンドウ。閉じるとタブへ戻る。</summary>
internal sealed class DetachedForm : Form
{
    public DetachedForm(PaneView pane, Size size)
    {
        Pane = pane;
        Text = $"{pane.PaneName} - ttmux";
        Font = Theme.UiFont();
        BackColor = Theme.Back;
        StartPosition = FormStartPosition.Manual;
        ClientSize = size;
        MinimumSize = new Size(320, 200);
        ShowInTaskbar = true;
        AppIcon.ApplyTo(this);
        pane.Dock = DockStyle.Fill;
        Controls.Add(pane);
    }

    public PaneView Pane { get; }

    /// <summary>×で閉じようとしたとき(ペインはタブへ戻す)。</summary>
    public event EventHandler? ReturnRequested;

    /// <summary>ペインを取り出して閉じる。</summary>
    public void TakeOutAndClose()
    {
        _takenOut = true;
        Controls.Remove(Pane);
        Pane.Dock = DockStyle.None;
        Close();
    }

    private bool _takenOut;

    protected override void OnActivated(EventArgs e)
    {
        base.OnActivated(e);
        Pane.IsFocusedPane = true;
        Pane.FocusTerminal();
    }

    protected override void OnDeactivate(EventArgs e)
    {
        base.OnDeactivate(e);
        Pane.IsFocusedPane = false;
    }

    protected override void OnFormClosing(FormClosingEventArgs e)
    {
        base.OnFormClosing(e);
        if (_takenOut || e.Cancel) return;
        // ×で閉じても Tera Term は閉じず、タブへ戻す。閉じたいときはペインの「閉じる」
        if (e.CloseReason == CloseReason.UserClosing && !Pane.IsDisposed)
        {
            e.Cancel = true;
            ReturnRequested?.Invoke(this, EventArgs.Empty);
        }
    }
}
