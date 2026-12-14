using Ttmux.Native;

namespace Ttmux.Panes;

/// <summary>
/// 別プロセスのウィンドウ(Tera Term)を子ウィンドウとして入れておく入れ物。
/// タイトルバーと枠線を外し、入れ物の大きさに合わせて動かす。
/// </summary>
internal sealed class WindowHost : Panel
{
    private IntPtr _child;
    private long _origStyle;
    private long _origExStyle;

    public WindowHost()
    {
        BackColor = Color.Black;
        TabStop = true;
    }

    public IntPtr Child => _child;

    /// <summary>
    /// 入っている Tera Term(端末の面)がマウスで押されたとき。
    /// 子ウィンドウへのクリックは Control.MouseDown に来ないので、WM_PARENTNOTIFY と WM_MOUSEACTIVATE で拾う。
    /// </summary>
    public event EventHandler? ChildClicked;

    /// <summary>
    /// 入れる前の Tera Term のメニュー。子ウィンドウにするとメニューバーが消えるので、ここに取っておいて右クリックから出す。
    /// </summary>
    public IntPtr Menu { get; private set; }

    public bool HasChild => _child != IntPtr.Zero && Win32.IsWindow(_child);

    /// <summary>ウィンドウを入れる。</summary>
    public void Attach(IntPtr hwnd)
    {
        if (_child != IntPtr.Zero) Release(restore: true);
        _child = hwnd;
        Menu = Win32.GetMenu(hwnd);
        _origStyle = Win32.GetStyle(hwnd);
        _origExStyle = Win32.GetExStyle(hwnd);

        var style = _origStyle & ~(Win32.WS_POPUP | Win32.WS_CAPTION | Win32.WS_THICKFRAME | Win32.WS_SYSMENU | Win32.WS_MINIMIZEBOX | Win32.WS_MAXIMIZEBOX);
        style |= Win32.WS_CHILD | Win32.WS_CLIPSIBLINGS;
        // WS_EX_NOPARENTNOTIFY を外して、端末の面のクリックを WM_PARENTNOTIFY でこちらへ知らせてもらう
        var ex = _origExStyle & ~(Win32.WS_EX_APPWINDOW | Win32.WS_EX_WINDOWEDGE | Win32.WS_EX_CLIENTEDGE | Win32.WS_EX_DLGMODALFRAME | Win32.WS_EX_NOPARENTNOTIFY);

        Win32.ShowWindow(hwnd, Win32.SW_RESTORE);
        Win32.SetStyle(hwnd, style);
        Win32.SetExStyle(hwnd, ex);
        Win32.SetParent(hwnd, Handle);
        Win32.SetWindowPos(hwnd, IntPtr.Zero, 0, 0, ClientSize.Width, ClientSize.Height,
            Win32.SWP_NOZORDER | Win32.SWP_FRAMECHANGED | Win32.SWP_SHOWWINDOW);
        FitChild();
    }

    /// <summary>
    /// ウィンドウを手放す。restore が true なら元のふつうのウィンドウに戻してデスクトップへ出す。
    /// </summary>
    public IntPtr Release(bool restore)
    {
        var h = _child;
        _child = IntPtr.Zero;
        Menu = IntPtr.Zero;
        if (h == IntPtr.Zero || !Win32.IsWindow(h)) return IntPtr.Zero;
        if (restore)
        {
            Win32.SetParent(h, IntPtr.Zero);
            Win32.SetStyle(h, _origStyle);
            Win32.SetExStyle(h, _origExStyle);
            var screen = RectangleToScreen(ClientRectangle);
            Win32.SetWindowPos(h, IntPtr.Zero, screen.X, screen.Y, Math.Max(screen.Width, 400), Math.Max(screen.Height, 300),
                Win32.SWP_NOZORDER | Win32.SWP_FRAMECHANGED | Win32.SWP_SHOWWINDOW);
        }
        return h;
    }

    /// <summary>入っているウィンドウを閉じるよう頼む(Tera Term 側で確認が出ることがある)。</summary>
    public void CloseChild()
    {
        if (HasChild) Win32.PostMessage(_child, Win32.WM_CLOSE, IntPtr.Zero, IntPtr.Zero);
    }

    /// <summary>入っているウィンドウへキーボードフォーカスを移す。</summary>
    public void FocusChild()
    {
        if (HasChild) Win32.FocusForeignWindow(_child);
        else Focus();
    }

    public void FitChild()
    {
        if (!HasChild) return;
        Win32.MoveWindow(_child, 0, 0, Math.Max(1, ClientSize.Width), Math.Max(1, ClientSize.Height), true);
    }

    protected override void OnResize(EventArgs eventargs)
    {
        base.OnResize(eventargs);
        FitChild();
    }

    protected override void OnVisibleChanged(EventArgs e)
    {
        base.OnVisibleChanged(e);
        if (Visible) FitChild();
    }

    protected override void OnMouseDown(MouseEventArgs e)
    {
        base.OnMouseDown(e);
        FocusChild();
    }

    /// <summary>
    /// ttmux に戻ってきたときなどに入れ物そのものにフォーカスが来たら、中の Tera Term へ渡す。
    /// そうしないと、見た目は選択中でもキーが Tera Term に届かない。
    /// </summary>
    protected override void OnGotFocus(EventArgs e)
    {
        base.OnGotFocus(e);
        if (!HasChild || !IsHandleCreated) return;
        BeginInvoke(() =>
        {
            // その間に別のところ(別のペインのクリックなど)へフォーカスが移っていたら何もしない
            if (!Focused) return;
            if (ForwardFocus != null) ForwardFocus();
            else FocusChild();
        });
    }

    /// <summary>
    /// 入れ物にフォーカスが来たときに、キー入力をどの Tera Term へ渡すか。
    /// 空なら自分の中の Tera Term へ渡す。タブの中では「選択中のペイン」へ渡すのに使う。
    /// </summary>
    public Action? ForwardFocus { get; set; }

    protected override void WndProc(ref Message m)
    {
        var clicked = m.Msg switch
        {
            // 子(Tera Term)でボタンが押されると、親へ WM_PARENTNOTIFY が送られる。下位ワードが押したボタン
            Win32.WM_PARENTNOTIFY => Win32.IsButtonDown((int)(m.WParam.ToInt64() & 0xFFFF)),
            // 子がクリックで有効になるとき、子の DefWindowProc が親へ回してくる。上位ワードが押したボタン
            Win32.WM_MOUSEACTIVATE => Win32.IsButtonDown((int)((m.LParam.ToInt64() >> 16) & 0xFFFF)),
            _ => false,
        };
        base.WndProc(ref m);
        // Tera Term がまだクリックを処理している最中なので、終わってから選択とフォーカスを移す。
        // 1 回のクリックで WM_PARENTNOTIFY と WM_MOUSEACTIVATE の両方が来るので、まとめて 1 回にする
        if (!clicked || _clickPending || !HasChild || !IsHandleCreated) return;
        _clickPending = true;
        BeginInvoke(() =>
        {
            _clickPending = false;
            ChildClicked?.Invoke(this, EventArgs.Empty);
        });
    }

    private bool _clickPending;
}
