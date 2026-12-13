using System.Diagnostics;
using Microsoft.Web.WebView2.Core;
using Microsoft.Web.WebView2.WinForms;
using Ttmux.Core.Text;
using Ttmux.Ui;

namespace Ttmux.Memo;

/// <summary>
/// メモの Markdown を整形して見せる欄。表示は Windows の Edge WebView2 を使う。
/// ページのスクリプトは止め、本文の差し替えだけをこちらから行う。リンクは既定のブラウザーで開く。
/// </summary>
internal sealed class MarkdownPreview : UserControl
{
    /// <summary>WebView2 のキャッシュなどを置く場所(exe の横には書かない)。</summary>
    private static readonly string DataFolder = Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData), "ttmux", "WebView2");

    private readonly Label _message = new()
    {
        Dock = DockStyle.Fill,
        TextAlign = ContentAlignment.MiddleCenter,
        ForeColor = Theme.SubText,
        Text = "プレビューを準備しています…",
    };

    private WebView2? _web;
    private bool _starting;
    private bool _ready;
    private bool _pageLoaded;
    private string? _pageStyle;
    private string _markdown = "";

    public MarkdownPreview()
    {
        BackColor = TextLook.Back;
        Controls.Add(_message);
    }

    /// <summary>この Markdown を出す。はじめて呼ばれたときに WebView2 を用意する。</summary>
    public void ShowMarkdown(string markdown)
    {
        _markdown = markdown;
        if (!_ready)
        {
            _ = StartAsync();
            return;
        }
        Render();
    }

    /// <summary>フォントや色が変わったら、ページを作り直す。</summary>
    public void ApplyLook()
    {
        BackColor = TextLook.Back;
        if (_ready) Render();
    }

    private async Task StartAsync()
    {
        if (_starting || IsDisposed) return;
        _starting = true;
        try
        {
            CoreWebView2Environment.GetAvailableBrowserVersionString(); // ランタイムが無ければここで例外
            Directory.CreateDirectory(DataFolder);
            var env = await CoreWebView2Environment.CreateAsync(null, DataFolder);
            if (IsDisposed) return;
            var web = new WebView2 { Dock = DockStyle.Fill, DefaultBackgroundColor = TextLook.Back };
            Controls.Add(web);
            await web.EnsureCoreWebView2Async(env);
            if (IsDisposed) return;
            var core = web.CoreWebView2;
            var s = core.Settings;
            s.IsScriptEnabled = false; // ページのスクリプトは動かさない(本文の差し替えは ExecuteScriptAsync で行う)
            s.IsWebMessageEnabled = false;
            s.AreHostObjectsAllowed = false;
            s.AreDevToolsEnabled = false;
            s.IsStatusBarEnabled = true;
            s.IsGeneralAutofillEnabled = false;
            s.IsPasswordAutosaveEnabled = false;
            core.NavigationStarting += OnNavigationStarting;
            core.NewWindowRequested += (_, e) =>
            {
                e.Handled = true;
                if (e.IsUserInitiated) OpenLink(e.Uri);
            };
            core.NavigationCompleted += (_, _) =>
            {
                _pageLoaded = true;
                _ = PushBodyAsync();
            };
            _web = web;
            _ready = true;
            _message.Visible = false;
            web.BringToFront();
            Render();
        }
        catch (WebView2RuntimeNotFoundException)
        {
            ShowProblem("プレビューには Microsoft Edge WebView2 ランタイムが要ります。\r\nWindows 11 には最初から入っています。Windows 10 では Microsoft のサイトから入れられます。\r\n\r\nMarkdown は、プレビューなしでも書けます。");
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or InvalidOperationException or System.Runtime.InteropServices.COMException or ArgumentException)
        {
            ShowProblem($"プレビューを開けませんでした。\r\n{ex.Message}");
        }
        finally
        {
            _starting = false;
        }
    }

    private void ShowProblem(string text)
    {
        if (IsDisposed) return;
        _message.Text = text;
        _message.Visible = true;
        _message.BringToFront();
    }

    /// <summary>色やフォントが変わったときだけページを読み込み直し、ふだんは本文だけ差し替える(読んでいる位置がずれない)。</summary>
    private void Render()
    {
        if (_web?.CoreWebView2 == null) return;
        var style = new MarkdownStyle(TextLook.FontName, TextLook.Font.SizeInPoints, TextLook.ToRgb(TextLook.Fore), TextLook.ToRgb(TextLook.Back));
        var key = style.ToString();
        if (key != _pageStyle)
        {
            _pageStyle = key;
            _pageLoaded = false;
            _web.DefaultBackgroundColor = TextLook.Back;
            _web.CoreWebView2.NavigateToString(MarkdownHtml.Page("", style));
            return; // 読み終わったら NavigationCompleted で本文を入れる
        }
        if (_pageLoaded) _ = PushBodyAsync();
    }

    private async Task PushBodyAsync()
    {
        if (_web?.CoreWebView2 == null || !_pageLoaded) return;
        var html = MarkdownHtml.Body(_markdown);
        try
        {
            await _web.CoreWebView2.ExecuteScriptAsync($"document.body.innerHTML = {MarkdownHtml.JsString(html)};");
        }
        catch (Exception ex) when (ex is InvalidOperationException or System.Runtime.InteropServices.COMException)
        {
            // 閉じている途中など。次の書き換えでもう一度出す
        }
    }

    /// <summary>このページ自身の読み込み(data: と about:blank)だけ通し、リンクは既定のブラウザーで開く。</summary>
    private void OnNavigationStarting(object? sender, CoreWebView2NavigationStartingEventArgs e)
    {
        if (e.Uri.StartsWith("data:", StringComparison.OrdinalIgnoreCase) || e.Uri == "about:blank") return;
        e.Cancel = true;
        if (e.IsUserInitiated) OpenLink(e.Uri);
    }

    private void OpenLink(string uri)
    {
        if (!MarkdownHtml.IsOpenableLink(uri)) return;
        try
        {
            Process.Start(new ProcessStartInfo(uri) { UseShellExecute = true })?.Dispose();
        }
        catch (Exception ex) when (ex is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            MessageBox.Show(this, $"リンクを開けませんでした。\r\n{ex.Message}", "プレビュー", MessageBoxButtons.OK, MessageBoxIcon.Information);
        }
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing) _web?.Dispose();
        base.Dispose(disposing);
    }
}
