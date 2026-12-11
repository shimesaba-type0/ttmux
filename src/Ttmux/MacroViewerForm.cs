using Ttmux.Core.Macro;
using Ttmux.Native;
using Ttmux.Ui;

namespace Ttmux;

/// <summary>
/// マクロビューワー。TTL を読み取り専用で色付き表示し、外のエディタで保存されるたびに表示し直す。
/// </summary>
internal sealed class MacroViewerForm : Form
{
    private readonly string _path;
    private readonly RichTextBox _text = new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = true,
        BorderStyle = BorderStyle.None,
        BackColor = Color.White,
        WordWrap = false,
        DetectUrls = false,
        ScrollBars = RichTextBoxScrollBars.Both,
    };
    private readonly Label _state = new() { AutoSize = true, ForeColor = Theme.SubText, Anchor = AnchorStyles.Right, Margin = new Padding(12, 8, 0, 0) };
    private readonly FileSystemWatcher? _watcher;
    private readonly System.Windows.Forms.Timer _reload = new() { Interval = 250 };

    public MacroViewerForm(string path, Action<string> openInEditor, Action openHelp)
    {
        _path = path;
        Text = $"{Path.GetFileName(path)} - マクロビューワー";
        Font = Theme.UiFont();
        BackColor = Theme.Back;
        Size = new Size(820, 640);
        StartPosition = FormStartPosition.CenterParent;
        ShowInTaskbar = false;
        KeyPreview = true;

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 4, 6, 4), WrapContents = false };
        var edit = new Button { Text = "エディタで開く", AutoSize = true };
        edit.Click += (_, _) => openInEditor(_path);
        var help = new Button { Text = "マクロのヘルプ", AutoSize = true };
        help.Click += (_, _) => openHelp();
        bar.Controls.Add(edit);
        bar.Controls.Add(help);
        bar.Controls.Add(new Label { Text = path, AutoSize = true, ForeColor = Theme.SubText, Margin = new Padding(12, 8, 0, 0) });
        bar.Controls.Add(_state);

        Controls.Add(_text);
        Controls.Add(bar);

        _reload.Tick += (_, _) =>
        {
            _reload.Stop();
            LoadFile();
        };
        try
        {
            _watcher = new FileSystemWatcher(Path.GetDirectoryName(path)!, Path.GetFileName(path))
            {
                NotifyFilter = NotifyFilters.LastWrite | NotifyFilters.FileName | NotifyFilters.Size,
                SynchronizingObject = this,
                EnableRaisingEvents = true,
            };
            // 保存のしかたはエディタによって違う(上書き / 一時ファイルから名前を変える)ので、どれでも読み直す
            _watcher.Changed += (_, _) => ScheduleReload();
            _watcher.Created += (_, _) => ScheduleReload();
            _watcher.Renamed += (_, _) => ScheduleReload();
        }
        catch (Exception ex) when (ex is IOException or ArgumentException or UnauthorizedAccessException)
        {
            _watcher = null;
        }
        LoadFile();
    }

    private void ScheduleReload()
    {
        _reload.Stop();
        _reload.Start();
    }

    private void LoadFile()
    {
        string text;
        try
        {
            text = MacroText.Decode(File.ReadAllBytes(_path));
        }
        catch (FileNotFoundException)
        {
            _state.Text = "ファイルが見つかりません";
            return;
        }
        catch (IOException)
        {
            ScheduleReload(); // エディタが書いている途中。少し待って読み直す
            return;
        }
        catch (UnauthorizedAccessException)
        {
            _state.Text = "ファイルを読めません";
            return;
        }

        var lines = MacroText.SplitLines(text);
        var first = _text.IsHandleCreated ? Win32.SendMessage(_text.Handle, Win32.EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero).ToInt32() : 0;
        _text.SuspendLayout();
        _text.Rtf = TtlRtf.Build(lines);
        _text.SelectionStart = 0;
        if (first > 0 && _text.IsHandleCreated)
            Win32.SendMessage(_text.Handle, Win32.EM_LINESCROLL, IntPtr.Zero, new IntPtr(first));
        _text.ResumeLayout();
        _state.Text = $"{lines.Length} 行  {DateTime.Now:HH:mm:ss} に読み込み" + (_watcher == null ? "(自動の読み直しはできません)" : "");
    }

    protected override bool ProcessCmdKey(ref Message msg, Keys keyData)
    {
        if (keyData == Keys.Escape)
        {
            Close();
            return true;
        }
        if (keyData == Keys.F5)
        {
            LoadFile();
            return true;
        }
        return base.ProcessCmdKey(ref msg, keyData);
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            _watcher?.Dispose();
            _reload.Dispose();
        }
        base.Dispose(disposing);
    }
}
