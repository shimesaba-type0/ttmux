using System.Diagnostics;
using System.Runtime.InteropServices;

namespace Ttmux.Native;

/// <summary>
/// キーボードの低レベルフック。埋め込んだ Tera Term(別プロセス)にフォーカスがあってもキーを拾えるようにする。
/// ttmux のウィンドウが前面のときだけ判定し、それ以外はそのまま通す。
/// </summary>
internal sealed class KeyboardHook : IDisposable
{
    private const int WH_KEYBOARD_LL = 13;
    private const int WM_KEYDOWN = 0x0100;
    private const int WM_KEYUP = 0x0101;
    private const int WM_SYSKEYDOWN = 0x0104;
    private const int WM_SYSKEYUP = 0x0105;
    private const int VK_SHIFT = 0x10;
    private const int VK_CONTROL = 0x11;
    private const int VK_MENU = 0x12;
    private const uint LLKHF_INJECTED = 0x10;

    [StructLayout(LayoutKind.Sequential)]
    private struct KBDLLHOOKSTRUCT
    {
        public uint vkCode;
        public uint scanCode;
        public uint flags;
        public uint time;
        public IntPtr dwExtraInfo;
    }

    private delegate IntPtr LowLevelKeyboardProc(int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll", SetLastError = true)]
    private static extern IntPtr SetWindowsHookEx(int idHook, LowLevelKeyboardProc lpfn, IntPtr hMod, uint dwThreadId);

    [DllImport("user32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWindowsHookEx(IntPtr hhk);

    [DllImport("user32.dll")]
    private static extern IntPtr CallNextHookEx(IntPtr hhk, int nCode, IntPtr wParam, IntPtr lParam);

    [DllImport("user32.dll")]
    private static extern short GetAsyncKeyState(int vKey);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern IntPtr GetModuleHandle(string? lpModuleName);

    private readonly LowLevelKeyboardProc _proc;
    private readonly IntPtr _hook;
    private readonly uint _pid = (uint)Environment.ProcessId;

    public KeyboardHook()
    {
        _proc = HookProc;
        _hook = SetWindowsHookEx(WH_KEYBOARD_LL, _proc, GetModuleHandle(null), 0);
    }

    public bool Installed => _hook != IntPtr.Zero;

    /// <summary>キーが押された。true を返すとそのキーは端末へ届かない。</summary>
    public Func<Keys, bool, bool, bool, bool>? OnKeyDown { get; set; }

    /// <summary>キーが離された。true を返すとそのキーは端末へ届かない。</summary>
    public Func<Keys, bool>? OnKeyUp { get; set; }

    private IntPtr HookProc(int nCode, IntPtr wParam, IntPtr lParam)
    {
        if (nCode >= 0 && IsOurWindowInFront())
        {
            var data = Marshal.PtrToStructure<KBDLLHOOKSTRUCT>(lParam);
            if ((data.flags & LLKHF_INJECTED) == 0)
            {
                var key = (Keys)data.vkCode;
                var msg = wParam.ToInt32();
                var swallow = false;
                try
                {
                    if (msg is WM_KEYDOWN or WM_SYSKEYDOWN)
                    {
                        var ctrl = (GetAsyncKeyState(VK_CONTROL) & 0x8000) != 0;
                        var shift = (GetAsyncKeyState(VK_SHIFT) & 0x8000) != 0;
                        var alt = (GetAsyncKeyState(VK_MENU) & 0x8000) != 0;
                        swallow = OnKeyDown?.Invoke(key, ctrl, shift, alt) ?? false;
                    }
                    else if (msg is WM_KEYUP or WM_SYSKEYUP)
                    {
                        swallow = OnKeyUp?.Invoke(key) ?? false;
                    }
                }
                catch (Exception ex)
                {
                    Debug.WriteLine(ex);
                }
                if (swallow) return new IntPtr(1);
            }
        }
        return CallNextHookEx(_hook, nCode, wParam, lParam);
    }

    private bool IsOurWindowInFront()
    {
        var fg = Win32.GetForegroundWindow();
        if (fg == IntPtr.Zero) return false;
        Win32.GetWindowThreadProcessId(fg, out var pid);
        return pid == _pid;
    }

    public void Dispose()
    {
        if (_hook != IntPtr.Zero) UnhookWindowsHookEx(_hook);
    }
}
