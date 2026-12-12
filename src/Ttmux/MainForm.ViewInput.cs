using System.Diagnostics;
using Ttmux.Core.View;
using Ttmux.Native;
using Ttmux.Panes;

namespace Ttmux;

/// <summary>
/// view からの入力。既定は全部のペインで禁止。本体で許したペインにだけ、view で打ったキーを渡す。
/// 許していないペイン宛てや一時停止中の入力は捨てて、数をステータスバーに出す。
/// </summary>
internal sealed partial class MainForm
{
    private int _viewInputDropped;

    private void ToggleViewInput(PaneView pane)
    {
        var allow = !_viewShare.IsInputAllowed(pane);
        if (_viewShare.SetInputAllowed(pane, allow) is not { } m)
        {
            SetHint("view に送っていないペインです。先に view に送ってください。");
            return;
        }
        QueueViewMessages(new[] { m });
        UpdateViewMarks();
        SetHint(allow
            ? $"view から {pane.PaneName} への入力を許可しました。view で打ったキーがこのペインに届きます。もう一度押すと禁止します。"
            : $"view から {pane.PaneName} への入力を禁止しました。");
    }

    partial void OnMoreViewMessage(ViewSession session, ViewFrame frame)
    {
        var m = frame.Message;
        var verdict = _viewShare.CheckInput(m, out var pane);
        if (verdict == ViewInputVerdict.NotInput) return;
        if (verdict != ViewInputVerdict.Accepted || pane == null || !DeliverViewInput(pane, m))
        {
            _viewInputDropped++;
            Trace.WriteLine($"ttmux view: input を捨てました({verdict}, pane={m.Pane}, session={session.Id})");
            UpdateViewStatus();
        }
    }

    /// <summary>Tera Term のウィンドウに、打ったのと同じように文字やキーを送る。送れたら true。</summary>
    private static bool DeliverViewInput(PaneView pane, ViewMessage m)
    {
        if (!pane.Host.HasChild) return false;
        var hwnd = pane.Host.Child;
        IEnumerable<ViewKeyStroke> strokes;
        if (m.Text != null)
        {
            strokes = ViewInputKeys.FromText(m.Text);
        }
        else if (ViewInputKeys.TryTranslate(m.Key, out var key))
        {
            strokes = new[] { key };
        }
        else
        {
            return false;
        }

        var any = false;
        foreach (var s in strokes)
        {
            any = true;
            if (s.Kind == ViewStrokeKind.Char)
            {
                Win32.PostMessageW(hwnd, Win32.WM_CHAR, new IntPtr(s.Code), new IntPtr(1));
            }
            else
            {
                var scan = Win32.MapVirtualKey((uint)s.Code, Win32.MAPVK_VK_TO_VSC);
                var extended = s.Code is >= 0x21 and <= 0x2E ? 1L << 24 : 0;
                var down = 1L | ((long)scan << 16) | extended;
                var up = down | (1L << 30) | (1L << 31);
                Win32.PostMessageW(hwnd, Win32.WM_KEYDOWN, new IntPtr(s.Code), new IntPtr(down));
                Win32.PostMessageW(hwnd, Win32.WM_KEYUP, new IntPtr(s.Code), new IntPtr(up));
            }
        }
        return any;
    }
}
