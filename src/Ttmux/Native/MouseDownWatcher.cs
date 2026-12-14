using System.Runtime.InteropServices;

namespace Ttmux.Native;

/// <summary>
/// マウスのボタンが押された場所のウィンドウを知らせる(画面全体の低レベルフック)。
/// 埋め込んだ Tera Term は別プロセスの子ウィンドウで、クリックが ttmux へ来ないことがあるため、
/// WM_PARENTNOTIFY などで拾えなかったときの控えとして使う。
/// フックは専用のスレッドで動かす。UI スレッドが Tera Term とのやりとりで待たされても、
/// 画面全体のマウスが重くならないようにするため。フックの中では位置を UI スレッドへ送るだけ。
/// </summary>
internal sealed class MouseDownWatcher : IDisposable
{
    private const int WH_MOUSE_LL = 14;
    private const uint WM_QUIT = 0x0012;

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

    [StructLayout(LayoutKind.Sequential)]
    private struct MSG
    {
        public IntPtr hwnd;
        public uint message;
        public IntPtr wParam, lParam;
        public uint time;
        public POINT pt;
        public uint lPrivate;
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

    [DllImport("user32.dll")]
    private static extern int GetMessage(out MSG lpMsg, IntPtr hWnd, uint wMsgFilterMin, uint wMsgFilterMax);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool PostThreadMessage(uint idThread, uint msg, IntPtr wParam, IntPtr lParam);

    [DllImport("kernel32.dll")]
    private static extern uint GetCurrentThreadId();

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    private readonly HookProc _proc;
    private readonly Control _owner;
    private readonly Thread _thread;
    private readonly ManualResetEventSlim _started = new();
    private IntPtr _hook;
    private uint _threadId;

    /// <param name="owner">知らせを受け取る UI スレッドのコントロール。</param>
    public MouseDownWatcher(Control owner)
    {
        _owner = owner;
        _proc = OnHook;
        _thread = new Thread(Run) { IsBackground = true, Name = "ttmux mouse hook" };
        _thread.Start();
        _started.Wait(TimeSpan.FromSeconds(2));
    }

    /// <summary>ボタンが押された場所にあるウィンドウ(UI スレッドで呼ぶ)。</summary>
    public event Action<IntPtr>? MouseDown;

    private void Run()
    {
        _threadId = GetCurrentThreadId();
        _hook = SetWindowsHookEx(WH_MOUSE_LL, _proc, GetModuleHandle(null), 0);
        _started.Set();
        if (_hook == IntPtr.Zero) return;
        // 低レベルフックは、入れたスレッドがメッセージを回していないと呼ばれない
        while (GetMessage(out _, IntPtr.Zero, 0, 0) > 0) { }
        UnhookWindowsHookEx(_hook);
        _hook = IntPtr.Zero;
    }

    private IntPtr OnHook(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && Win32.IsButtonDown((int)wParam.ToInt64()))
        {
            var pt = Marshal.PtrToStructure<MSLLHOOKSTRUCT>(lParam).pt;
            try
            {
                if (_owner.IsHandleCreated && !_owner.IsDisposed)
                {
                    _owner.BeginInvoke(() =>
                    {
                        var hwnd = WindowFromPoint(pt);
                        if (hwnd != IntPtr.Zero) MouseDown?.Invoke(hwnd);
                    });
                }
            }
            catch (InvalidOperationException)
            {
                // 閉じる途中でハンドルが無くなった
            }
        }
        return CallNextHookEx(IntPtr.Zero, nCode, wParam, lParam);
    }

    public void Dispose()
    {
        if (_threadId != 0) PostThreadMessage(_threadId, WM_QUIT, IntPtr.Zero, IntPtr.Zero);
        _thread.Join(TimeSpan.FromSeconds(1));
        _started.Dispose();
    }
}
