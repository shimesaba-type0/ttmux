using Ttmux.Native;

namespace Ttmux.Panes;

/// <summary>埋め込んだ Tera Term のメニュー(設定など)を、こちらから出したり選んだりする。</summary>
internal static class TeraTermMenu
{
    /// <summary>Tera Term のメニューを、指定した場所にポップアップで出す。選ばれた項目は Tera Term に送る。</summary>
    public static bool ShowPopup(WindowHost host, IWin32Window owner, Point screen)
    {
        if (!host.HasChild || host.Menu == IntPtr.Zero || !Win32.IsMenu(host.Menu)) return false;
        var id = Win32.TrackPopupMenuEx(host.Menu, Win32.TPM_RETURNCMD | Win32.TPM_NONOTIFY | Win32.TPM_RIGHTBUTTON,
            screen.X, screen.Y, owner.Handle, IntPtr.Zero);
        if (id != 0) Send(host, (uint)id);
        return true;
    }

    /// <summary>「設定 › ウィンドウ」(文字と背景の色を決める画面)を開く。見つからなければ false。</summary>
    public static bool OpenWindowSetup(WindowHost host)
    {
        var id = Find(host.Menu, new[] { "設定", "Setup" }, new[] { "ウィンドウ", "Window" });
        if (id == 0 || !host.HasChild) return false;
        Send(host, id);
        return true;
    }

    /// <summary>「ファイル › ログ」(ログを始める画面)を開く。見つからなければ false。</summary>
    public static bool OpenLogStart(WindowHost host)
    {
        var id = Find(host.Menu, new[] { "ファイル", "File" }, new[] { "ログ", "Log" });
        if (id == 0 || !host.HasChild) return false;
        Send(host, id);
        return true;
    }

    private static void Send(WindowHost host, uint id)
    {
        Win32.FocusForeignWindow(host.Child);
        Win32.PostMessage(host.Child, Win32.WM_COMMAND, new IntPtr(id), IntPtr.Zero);
    }

    /// <summary>上の段の名前と項目の名前(どちらも部分一致)からコマンドの番号を探す。</summary>
    private static uint Find(IntPtr menu, string[] parentWords, string[] itemWords)
    {
        if (menu == IntPtr.Zero || !Win32.IsMenu(menu)) return 0;
        for (var i = 0; i < Win32.GetMenuItemCount(menu); i++)
        {
            var sub = Win32.GetSubMenu(menu, i);
            if (sub == IntPtr.Zero || !Matches(Win32.MenuText(menu, i), parentWords)) continue;
            for (var j = 0; j < Win32.GetMenuItemCount(sub); j++)
            {
                if (Win32.GetSubMenu(sub, j) != IntPtr.Zero) continue;
                if (!Matches(Win32.MenuText(sub, j), itemWords)) continue;
                var id = Win32.GetMenuItemID(sub, j);
                if (id != 0 && id != uint.MaxValue) return id;
            }
        }
        return 0;
    }

    private static bool Matches(string text, string[] words)
    {
        var t = text.Replace("&", "");
        return words.Any(w => t.StartsWith(w, StringComparison.OrdinalIgnoreCase));
    }
}
