using System.Drawing.Imaging;
using System.Runtime.InteropServices;
using System.Security.Cryptography;
using Ttmux.Core.View;
using Ttmux.Native;
using Ttmux.Panes;

namespace Ttmux;

/// <summary>
/// view に送っているペインの画面を取り込んで、PNG の pane.frame(capture/1)で送る。
/// 中身が変わったときだけ送り、一時停止中と、つながっている view がないときは取り込まない。
/// 文字の流れ(vt/1)で受け取っている view には送らない(MainForm.ViewVt.cs)。
/// </summary>
internal sealed partial class MainForm
{
    private readonly ViewFrameGate _viewFrames = new();
    private readonly System.Windows.Forms.Timer _captureTimer = new() { Interval = 250 };
    private bool _capturing;

    partial void OnViewSetup()
    {
        _captureTimer.Tick += (_, _) => CaptureViewFrames();
        _captureTimer.Start();
        FormClosed += (_, _) => _captureTimer.Stop();
        SetupVt();
    }

    partial void OnViewResumed()
    {
        _viewFrames.Force(SentPaneIds());
        ResendVtSnapshots();
    }

    partial void OnViewSessionGreeted(ViewSession session)
    {
        _viewFrames.Force(SentPaneIds());
        SendVtSnapshots(session, _viewShare.Panes);
    }

    partial void OnViewResync(ViewSession session, PaneView pane)
    {
        if (_viewShare.IdOf(pane) is not { } id) return;
        if (IsVtFor(session, id)) SendVtSnapshots(session, new[] { pane });
        else _viewFrames.Force(id);
    }

    partial void OnViewPaneRemoving(string id)
    {
        _viewFrames.Forget(id);
        ForgetVt(id);
    }

    private List<string> SentPaneIds() =>
        _viewShare.Panes.Select(p => _viewShare.IdOf(p)).OfType<string>().ToList();

    /// <summary>
    /// 見えているペインを取り込む。ウィンドウごとに 1 回 PrintWindow で描かせ、ペインの場所を切り出す。
    /// 他のウィンドウに隠れていても取れる。裏のタブや最小化中のペインは取れないので、view は最後の画面のまま。
    /// </summary>
    private void CaptureViewFrames()
    {
        if (_capturing || _viewServer is not { } server || server.Sessions.Count == 0) return;
        if (_viewShare.Paused || _viewShare.Count == 0) return;

        var shots = new List<(string Id, Bitmap Image)>();
        var visible = _viewShare.Panes.Where(p => !p.IsDisposed && p.Host.Visible && p.Host.Width > 0 && p.Host.Height > 0);
        foreach (var group in visible.GroupBy(p => p.FindForm()))
        {
            var form = group.Key;
            if (form == null || !form.Visible || form.WindowState == FormWindowState.Minimized) continue;
            using var window = CaptureWindow(form.Handle, out var origin);
            if (window == null) continue;
            foreach (var pane in group)
            {
                if (_viewShare.IdOf(pane) is not { } id || !AnyCaptureViewFor(id)) continue;
                var r = pane.Host.RectangleToScreen(pane.Host.ClientRectangle);
                r.Offset(-origin.X, -origin.Y);
                r.Intersect(new Rectangle(Point.Empty, window.Size));
                if (r.Width <= 0 || r.Height <= 0) continue;
                var crop = new Bitmap(r.Width, r.Height, PixelFormat.Format24bppRgb);
                using (var g = Graphics.FromImage(crop))
                    g.DrawImage(window, new Rectangle(Point.Empty, r.Size), r, GraphicsUnit.Pixel);
                shots.Add((id, crop));
            }
        }
        if (shots.Count == 0) return;

        _capturing = true;
        Task.Run(() => EncodeAndSendAsync(server, shots))
            .ContinueWith(_ => BeginInvokeSafe(() => _capturing = false), TaskScheduler.Default);
    }

    /// <summary>変わったペインだけ PNG にして送る。送り終わるまで次の取り込みはしない。</summary>
    private async Task EncodeAndSendAsync(ViewServer server, List<(string Id, Bitmap Image)> shots)
    {
        var sends = new List<Task>();
        foreach (var (id, image) in shots)
        {
            using (image)
            {
                if (!_viewFrames.ShouldSend(id, image.Width, image.Height, HashOf(image))) continue;
                byte[] png;
                using (var ms = new MemoryStream())
                {
                    image.Save(ms, ImageFormat.Png);
                    png = ms.ToArray();
                }
                if (png.Length > ViewProtocol.MaxBinaryBytes) continue;
                var header = _viewFrames.Header(id, image.Width, image.Height);
                sends.Add(QueueView(() => server.BroadcastBinaryAsync(header, png, s => !IsVtFor(s, id))));
            }
        }
        await Task.WhenAll(sends);
    }

    /// <summary>ウィンドウ全体の画面。左上の画面座標も返す。取れなければ null。</summary>
    private static Bitmap? CaptureWindow(IntPtr hwnd, out Point origin)
    {
        origin = Point.Empty;
        if (!Win32.GetWindowRect(hwnd, out var rect)) return null;
        var width = rect.Right - rect.Left;
        var height = rect.Bottom - rect.Top;
        if (width <= 0 || height <= 0) return null;
        origin = new Point(rect.Left, rect.Top);
        var bmp = new Bitmap(width, height, PixelFormat.Format32bppRgb);
        using var g = Graphics.FromImage(bmp);
        var hdc = g.GetHdc();
        bool ok;
        try
        {
            ok = Win32.PrintWindow(hwnd, hdc, Win32.PW_RENDERFULLCONTENT);
        }
        finally
        {
            g.ReleaseHdc(hdc);
        }
        if (!ok)
        {
            // 描かせられないときは、画面に見えているものをそのまま写す
            try
            {
                g.CopyFromScreen(rect.Left, rect.Top, 0, 0, new Size(width, height));
            }
            catch (System.ComponentModel.Win32Exception)
            {
                bmp.Dispose();
                return null;
            }
        }
        return bmp;
    }

    /// <summary>画素の中身から作る短い値。前の画面と同じかを見るのに使う。</summary>
    private static string HashOf(Bitmap image)
    {
        var data = image.LockBits(new Rectangle(Point.Empty, image.Size), ImageLockMode.ReadOnly, image.PixelFormat);
        try
        {
            using var hash = IncrementalHash.CreateHash(HashAlgorithmName.SHA1);
            var rowBytes = Math.Abs(data.Stride);
            var row = new byte[rowBytes];
            for (var y = 0; y < data.Height; y++)
            {
                Marshal.Copy(data.Scan0 + y * data.Stride, row, 0, rowBytes);
                hash.AppendData(row);
            }
            return Convert.ToHexString(hash.GetHashAndReset());
        }
        finally
        {
            image.UnlockBits(data);
        }
    }
}
