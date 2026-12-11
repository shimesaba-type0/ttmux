using System.Runtime.InteropServices;

namespace Ttmux.Native;

/// <summary>
/// どのウィンドウにキーボードフォーカスが移ったかを、別プロセスのものも含めて知らせる。
/// 埋め込んだ Tera Term を直接クリックしたときに、選択中のペインを合わせるために使う。
/// </summary>
internal sealed class FocusWatcher : IDisposable
{
    private const uint EVENT_OBJECT_FOCUS = 0x8005;
    private const uint EVENT_SYSTEM_FOREGROUND = 0x0003;
    private const uint WINEVENT_OUTOFCONTEXT = 0x0000;

    private delegate void WinEventDelegate(IntPtr hWinEventHook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint dwEventThread, uint dwmsEventTime);

    [DllImport("user32.dll")]
    private static extern IntPtr SetWinEventHook(uint eventMin, uint eventMax, IntPtr hmodWinEventProc, WinEventDelegate lpfnWinEventProc, uint idProcess, uint idThread, uint dwFlags);

    [DllImport("user32.dll")]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static extern bool UnhookWinEvent(IntPtr hWinEventHook);

    private readonly WinEventDelegate _proc;
    private readonly IntPtr _focusHook;
    private readonly IntPtr _foregroundHook;

    public FocusWatcher()
    {
        _proc = OnEvent;
        _focusHook = SetWinEventHook(EVENT_OBJECT_FOCUS, EVENT_OBJECT_FOCUS, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
        _foregroundHook = SetWinEventHook(EVENT_SYSTEM_FOREGROUND, EVENT_SYSTEM_FOREGROUND, IntPtr.Zero, _proc, 0, 0, WINEVENT_OUTOFCONTEXT);
    }

    /// <summary>フォーカスを受け取ったウィンドウ。</summary>
    public event Action<IntPtr>? FocusChanged;

    private void OnEvent(IntPtr hook, uint eventType, IntPtr hwnd, int idObject, int idChild, uint thread, uint time)
    {
        if (hwnd != IntPtr.Zero) FocusChanged?.Invoke(hwnd);
    }

    public void Dispose()
    {
        if (_focusHook != IntPtr.Zero) UnhookWinEvent(_focusHook);
        if (_foregroundHook != IntPtr.Zero) UnhookWinEvent(_foregroundHook);
    }
}
