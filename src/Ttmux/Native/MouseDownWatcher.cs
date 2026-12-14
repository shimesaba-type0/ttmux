using System.Runtime.InteropServices;

namespace Ttmux.Native;

/// <summary>
/// マウスのボタンが押された場所のウィンドウを知らせる(画面全体の低レベルフック)。
/// 埋め込んだ Tera Term は別プロセスの子ウィンドウで、クリックが ttmux へ来ないことがあるため、
/// WM_PARENTNOTIFY などで拾えなかったときの控えとして使う。フックの中では位置を覚えて後回しにするだけ。
/// </summary>
internal sealed class MouseDownWatcher : IDisposable
{
    private const int WH_MOUSE_LL = 14;

    [StructLayout(LayoutKind.Sequential)]
    private struct POINT
    {
        public int X, Y;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct MSLLHOOKSTRUCT
    {
        public POINT pt;
        public uint mouseData, flags, time;
        public IntPtr dwExtraInfo;
    }

    private delegate IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, HookProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern IntPtr WindowFromPoint(POINT point);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    private readonly HookProc _proc;
    private readonly IntPtr _hook;
    private readonly Control _owner;

    /// <param name="owner">知らせを受け取る UI スレッドのコントロール。</param>
    public MouseDownWatcher(Control owner)
    {
        _owner = owner;
        _proc = OnHook;
        _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
    }

    /// <summary>ボタンが押された場所にあるウィンドウ(UI スレッドで呼ぶ)。</summary>
    public event Action<IntPtr>? MouseDown;

    private IntPtr OnHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && Win32.IsButtonDown((int)wParam.ToInt64()) && _owner.IsHandleCreated && !_owner.IsDisposed)
        {
            var info = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam);
            // フックの中で時間をかけると画面全体のマウスが重くなるので、調べるのは後回し
            _owner.BeginInvoke(() =>
            {
                var hwnd = WindowFromPoint(info.pt);
                if (hwnd != IntPtr.Zero) MouseDown?.Invoke(hwnd);
            });
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
    }
}
