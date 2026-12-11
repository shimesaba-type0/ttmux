using System.Diagnostics;
using Ttmux.Native;

namespace Ttmux.Panes;

/// <summary>Tera Term を起動して、そのウィンドウを見つける。</summary>
internal static class TeraTermLauncher
{
    /// <summary>Tera Term のメインウィンドウのクラス名。</summary>
    public const string WindowClass = "VTWin32";

    /// <summary>
    /// Tera Term を起動する。マクロがあれば <c>/M=</c> で渡し、Tera Term がそのマクロで接続する。
    /// 認証(TTSSH + Pageant / 鍵 / パスワード)は Tera Term 側の設定のまま。
    /// </summary>
    public static Process Start(string teraTermPath, string? macroPath, string? host, string? extraArgs, string? iniPath)
    {
        if (string.IsNullOrEmpty(teraTermPath) || !File.Exists(teraTermPath))
            throw new FileNotFoundException("Tera Term(ttermpro.exe)が見つかりません。設定で場所を指定してください。", teraTermPath);

        var args = new List<string>();
        if (!string.IsNullOrEmpty(host)) args.Add(host);
        if (!string.IsNullOrEmpty(iniPath)) args.Add($"/F=\"{iniPath}\"");
        if (!string.IsNullOrEmpty(macroPath)) args.Add($"/M=\"{macroPath}\"");
        if (!string.IsNullOrEmpty(extraArgs)) args.Add(extraArgs);

        var psi = new ProcessStartInfo(teraTermPath, string.Join(' ', args))
        {
            UseShellExecute = false,
            WorkingDirectory = !string.IsNullOrEmpty(macroPath) ? Path.GetDirectoryName(macroPath)! : Path.GetDirectoryName(teraTermPath)!,
        };
        var p = Process.Start(psi) ?? throw new InvalidOperationException("Tera Term を起動できませんでした。");
        p.EnableRaisingEvents = true;
        return p;
    }

    /// <summary>起動した Tera Term のウィンドウが出るまで待つ。見つからなければ IntPtr.Zero。</summary>
    public static async Task<IntPtr> WaitForWindowAsync(Process process, TimeSpan timeout)
    {
        var sw = Stopwatch.StartNew();
        while (sw.Elapsed < timeout)
        {
            if (process.HasExited) return IntPtr.Zero;
            var h = Win32.FindTopLevelWindow(process.Id, WindowClass);
            if (h != IntPtr.Zero) return h;
            await Task.Delay(100);
        }
        return IntPtr.Zero;
    }
}
