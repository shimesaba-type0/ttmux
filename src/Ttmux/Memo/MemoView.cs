using System.Text;
using Ttmux.Core.Logs;
using Ttmux.Core.Macro;
using Ttmux.Core.Memo;
using Ttmux.Native;
using Ttmux.Ui;

namespace Ttmux.Memo;

/// <summary>
/// メモのタブの中身。ふだんはただのメモ帳で、上の欄に語を入れると多段で絞り込む。
/// 使い方の基本は「端末で全選択してコピー → ここに貼る → 絞り込む」。内容は自動で保存する。
/// </summary>
internal sealed class MemoView : UserControl
{
    /// <summary>段の色。濃い色(枠・ミニマップ)と薄い色(一致したところの塗り)。</summary>
    private static readonly (Color Strong, Color Light)[] Palette =
    {
        (Color.FromArgb(0xD9, 0x9E, 0x00), Color.FromArgb(0xFF, 0xE0, 0x66)),
        (Color.FromArgb(0x1E, 0x9F, 0xD6), Color.FromArgb(0x9C, 0xE3, 0xFF)),
        (Color.FromArgb(0xE0, 0x50, 0x8A), Color.FromArgb(0xFF, 0xB8, 0xD4)),
        (Color.FromArgb(0x3F, 0xA3, 0x4D), Color.FromArgb(0xB8, 0xF0, 0xA8)),
        (Color.FromArgb(0xE0, 0x7A, 0x1E), Color.FromArgb(0xFF, 0xCC, 0x92)),
        (Color.FromArgb(0x8A, 0x5C, 0xD6), Color.FromArgb(0xD8, 0xC2, 0xFF)),
    };

    private readonly RichTextBox _edit = NewText(readOnly: false);
    private readonly RichTextBox _view = NewText(readOnly: true);
    private readonly FlowLayoutPanel _chips = new() { Dock = DockStyle.Fill, AutoSize = true, WrapContents = true, Padding = new Padding(0) };
    private readonly TextBox _input = new() { Width = 220, PlaceholderText = "絞り込む語を入れて Enter", Margin = new Padding(0, 3, 6, 3) };
    private readonly CheckBox _onlyHits = new() { Text = "一致した行だけ", Checked = true, AutoSize = true, Margin = new Padding(0, 6, 6, 0) };
    private readonly Button _editToggle = new() { Text = "編集する", AutoSize = true, Margin = new Padding(0, 2, 6, 0) };
    private readonly Label _count = new() { AutoSize = true, ForeColor = Theme.SubText, Margin = new Padding(0, 7, 0, 0) };
    private readonly Label _note = new() { AutoSize = true, ForeColor = Theme.SubText, Dock = DockStyle.Top, Padding = new Padding(6, 0, 0, 4), Visible = false };
    private readonly MiniMap _map = new();
    private readonly List<FilterChip> _stages = new();
    private readonly System.Windows.Forms.Timer _saveTimer = new() { Interval = 1000 };
    private readonly System.Windows.Forms.Timer _filterTimer = new() { Interval = 200 };
    private string[] _lines = Array.Empty<string>();
    private FilterResult? _result;
    private int[] _shown = Array.Empty<int>();
    private bool _paused;
    private bool _dirty;
    private readonly LogFollower? _follow;
    private readonly System.Windows.Forms.Timer? _followTimer;

    /// <summary>
    /// filePath にメモを保存する。follow を渡すと、そのログを読み取り専用で追い続ける(保存はしない、元のログも変えない)。
    /// </summary>
    public MemoView(string? filePath, LogFollower? follow = null)
    {
        FilePath = filePath;
        _follow = follow;
        BackColor = Theme.Back;
        Font = Theme.UiFont();

        var bar = new FlowLayoutPanel { Dock = DockStyle.Top, AutoSize = true, WrapContents = false, Padding = new Padding(6, 4, 6, 2) };
        bar.Controls.Add(_input);
        bar.Controls.Add(_onlyHits);
        bar.Controls.Add(_editToggle);
        bar.Controls.Add(_count);
        var chipRow = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 0, 6, 2) };
        chipRow.Controls.Add(_chips);

        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(_view);
        body.Controls.Add(_edit);
        body.Controls.Add(_map);
        _view.Visible = false;

        Controls.Add(body);
        Controls.Add(_note);
        Controls.Add(chipRow);
        Controls.Add(bar);

        _input.KeyDown += OnInputKeyDown;
        _onlyHits.CheckedChanged += (_, _) => Render();
        _editToggle.Click += (_, _) =>
        {
            _paused = !_paused;
            Render();
            if (_paused) _edit.Focus();
        };
        _edit.TextChanged += (_, _) =>
        {
            _dirty = true;
            _saveTimer.Stop();
            _saveTimer.Start();
            _filterTimer.Stop();
            _filterTimer.Start();
        };
        _edit.KeyDown += OnEditKeyDown;
        _edit.VScroll += (_, _) => UpdateMapView();
        _view.VScroll += (_, _) => UpdateMapView();
        _edit.Resize += (_, _) => UpdateMapView();
        _view.Resize += (_, _) => UpdateMapView();
        _edit.ContextMenuStrip = EditMenu(_edit);
        _view.ContextMenuStrip = EditMenu(_view);
        _saveTimer.Tick += (_, _) => Save();
        _filterTimer.Tick += (_, _) =>
        {
            _filterTimer.Stop();
            Render();
        };
        _map.LineClicked += GoToLine;
        _map.IsActive = s => s < _stages.Count && _result != null && s < _result.Errors.Count && _result.Errors[s] == null && _stages[s].Stage.Text.Length > 0;

        if (_follow != null)
        {
            _edit.ReadOnly = true;
            _edit.BackColor = Color.White;
            _followTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _followTimer.Tick += (_, _) => ReadLog();
            ReadLog();
            _followTimer.Start();
        }
        else
        {
            LoadFile();
        }
    }

    /// <summary>保存先のファイル。ログを追っているときは null。</summary>
    public string? FilePath { get; }

    /// <summary>追っているログ(あれば)。</summary>
    public string? FollowingLog => _follow?.Path;

    private bool _followError;

    private void ReadLog()
    {
        string text;
        try
        {
            text = LogText.Clean(_follow!.ReadNew());
            _followError = false;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
        {
            if (!_followError) _note.Text = $"ログを読めません: {ex.Message}";
            _note.Visible = _followError = true;
            return;
        }
        if (text.Length == 0) return;
        var box = _view.Visible ? _view : _edit;
        var atEnd = IsAtEnd(box);
        var first = FirstVisible(_edit);
        var (selStart, selLength) = (_edit.SelectionStart, _edit.SelectionLength);
        _edit.AppendText(text);
        if (atEnd)
        {
            _stickToEnd = true;
            if (_edit.Visible) _edit.ScrollToCaret();
        }
        else
        {
            // 上のほうを読んでいるときは、その場所のままにする
            _edit.Select(selStart, selLength);
            ScrollTo(_edit, first);
        }
    }

    private bool _stickToEnd;

    private static bool IsAtEnd(RichTextBox box)
    {
        if (!box.IsHandleCreated || box.TextLength == 0) return true;
        var rows = Math.Max(1, box.ClientSize.Height / Math.Max(1, box.Font.Height));
        var last = box.GetLineFromCharIndex(box.TextLength);
        return FirstVisible(box) + rows >= last;
    }

    /// <summary>キーボードを打てる場所へフォーカスを移す。</summary>
    public void FocusEditor()
    {
        if (_edit.Visible) _edit.Focus();
        else _input.Focus();
    }

    /// <summary>端末などから持ってきた文字を末尾に足す。</summary>
    public void AppendText(string text)
    {
        if (_edit.TextLength > 0 && !_edit.Text.EndsWith('\n')) _edit.AppendText("\n");
        _edit.AppendText(text.Replace("\r\n", "\n"));
    }

    public void Save()
    {
        _saveTimer.Stop();
        if (!_dirty || FilePath == null) return;
        try
        {
            Directory.CreateDirectory(Path.GetDirectoryName(FilePath)!);
            var tmp = FilePath + ".tmp";
            File.WriteAllText(tmp, _edit.Text.Replace("\n", "\r\n"), new UTF8Encoding(false));
            File.Move(tmp, FilePath, overwrite: true);
            _dirty = false;
        }
        catch (IOException)
        {
            _saveTimer.Start(); // あとでもう一度
        }
    }

    private void LoadFile()
    {
        if (!File.Exists(FilePath)) return;
        try
        {
            _edit.Text = MacroText.Decode(File.ReadAllBytes(FilePath)).Replace("\r\n", "\n");
            _dirty = false;
        }
        catch (IOException)
        {
        }
    }

    private void OnInputKeyDown(object? sender, KeyEventArgs e)
    {
        if (e.KeyCode == Keys.Enter && _input.Text.Length > 0)
        {
            e.SuppressKeyPress = true;
            AddStage(new FilterStage { Text = _input.Text });
            _input.Clear();
        }
        else if (e.KeyCode == Keys.Back && _input.TextLength == 0 && _stages.Count > 0)
        {
            e.SuppressKeyPress = true;
            RemoveStage(_stages[^1]);
        }
        else if (e.KeyCode == Keys.Escape && _stages.Count > 0)
        {
            e.SuppressKeyPress = true;
            foreach (var c in _stages.ToList()) RemoveStage(c, render: false);
            Render();
        }
    }

    private void OnEditKeyDown(object? sender, KeyEventArgs e)
    {
        // 端末からの貼り付けは文字だけにする(書式は持ってこない)
        if ((e.Control && e.KeyCode == Keys.V) || (e.Shift && e.KeyCode == Keys.Insert))
        {
            e.SuppressKeyPress = true;
            PastePlain(_edit);
        }
    }

    private static void PastePlain(RichTextBox box)
    {
        if (!Clipboard.ContainsText()) return;
        box.SelectedText = Clipboard.GetText().Replace("\r\n", "\n");
    }

    private void AddStage(FilterStage stage)
    {
        var colors = Palette[_stages.Count % Palette.Length];
        var chip = new FilterChip(stage, colors.Strong);
        chip.Changed += (_, _) => Render();
        chip.RemoveRequested += (_, _) => RemoveStage(chip);
        _stages.Add(chip);
        _chips.Controls.Add(chip);
        _paused = false;
        Render();
    }

    private void RemoveStage(FilterChip chip, bool render = true)
    {
        _stages.Remove(chip);
        _chips.Controls.Remove(chip);
        chip.Dispose();
        if (render) Render();
        _input.Focus();
    }

    /// <summary>絞り込みをやり直して表示する。</summary>
    private void Render()
    {
        _lines = MacroText.SplitLines(_edit.Text);
        var stages = _stages.Select(c => c.Stage).ToList();
        _result = MemoFilter.Run(_lines, stages);
        for (var i = 0; i < _stages.Count; i++) _stages[i].SetError(_result.Errors[i]);

        var filtering = _result.ActiveStages > 0 && !_paused;
        _onlyHits.Enabled = filtering;
        _editToggle.Visible = _result.ActiveStages > 0;
        _editToggle.Text = _paused ? "絞り込みに戻す" : _follow != null ? "絞り込みを外す" : "編集する";
        if (!_followError)
        {
            _note.Visible = filtering || _follow != null;
            _note.Text = _follow != null
                ? $"ログを読み取り専用で追っています: {_follow.Path}(元のファイルは変えません)"
                : "絞り込み中は読み取り専用です。書き直すときは「編集する」。";
        }
        _count.Text = _result.ActiveStages > 0 ? $"{_result.PassedCount} / {_lines.Length} 行" : $"{_lines.Length} 行";

        _map.SetData(_lines.Length, _result, _stages.Select(c => c.StageColor).ToList());
        if (filtering)
        {
            var first = FirstVisible(_view);
            var keepOriginal = first < _shown.Length ? _shown[first] : 0;
            _shown = _onlyHits.Checked
                ? Enumerable.Range(0, _lines.Length).Where(i => _result.Lines[i].PassedAll).ToArray()
                : Enumerable.Range(0, _lines.Length).ToArray();
            _view.Rtf = BuildRtf();
            _view.Visible = true;
            _edit.Visible = false;
            if (_stickToEnd) ScrollTo(_view, Math.Max(0, _shown.Length - 1));
            else ScrollTo(_view, Math.Max(0, Array.FindIndex(_shown, l => l >= keepOriginal)));
        }
        else
        {
            _shown = Array.Empty<int>();
            _edit.Visible = true;
            _view.Visible = false;
            if (_stickToEnd) _edit.ScrollToCaret();
        }
        _stickToEnd = false;
        UpdateMapView();
    }

    private string BuildRtf()
    {
        var sb = new StringBuilder(_shown.Sum(i => _lines[i].Length) * 2 + 512);
        sb.Append(@"{\rtf1\ansi\deff0{\fonttbl{\f0\fmodern\fcharset0 Consolas;}{\f1\fnil\fcharset128 MS Gothic;}}");
        sb.Append(@"{\colortbl ;\red31\green35\blue40;\red160\green166\blue173;\red255\green255\blue255;");
        foreach (var (_, light) in Palette) sb.Append($@"\red{light.R}\green{light.G}\blue{light.B};");
        sb.Append(@"}\f0\fs20 ");
        var width = _lines.Length.ToString().Length;
        foreach (var n in _shown)
        {
            var line = _lines[n];
            var dim = !_onlyHits.Checked && !_result!.Lines[n].PassedAll;
            sb.Append(@"\cf2\highlight0 ");
            Escape(sb, (n + 1).ToString().PadLeft(width) + "  ");
            sb.Append(dim ? @"\cf2 " : @"\cf1 ");
            var pos = 0;
            foreach (var hit in NonOverlapping(_result!.Lines[n].Hits))
            {
                if (hit.Start > pos) Escape(sb, line[pos..hit.Start]);
                sb.Append($@"\highlight{4 + hit.Stage % Palette.Length} ");
                Escape(sb, line.Substring(hit.Start, hit.Length));
                sb.Append(@"\highlight0 ");
                pos = hit.Start + hit.Length;
            }
            if (pos < line.Length) Escape(sb, line[pos..]);
            sb.Append(@"\par").Append('\n');
        }
        sb.Append('}');
        return sb.ToString();
    }

    private static IEnumerable<FilterHit> NonOverlapping(IReadOnlyList<FilterHit> hits)
    {
        var end = 0;
        foreach (var h in hits.OrderBy(h => h.Start).ThenByDescending(h => h.Length))
        {
            if (h.Start < end) continue;
            yield return h;
            end = h.Start + h.Length;
        }
    }

    private static void Escape(StringBuilder sb, string text)
    {
        foreach (var ch in text)
        {
            switch (ch)
            {
                case '\\': sb.Append(@"\\"); break;
                case '{': sb.Append(@"\{"); break;
                case '}': sb.Append(@"\}"); break;
                case '\t': sb.Append(@"\tab "); break;
                default:
                    if (ch < 0x20) break;
                    if (ch < 0x80) sb.Append(ch);
                    else sb.Append(@"\u").Append((short)ch).Append('?');
                    break;
            }
        }
    }

    private void GoToLine(int original)
    {
        if (_view.Visible)
        {
            var i = Array.FindIndex(_shown, l => l >= original);
            ScrollTo(_view, i < 0 ? Math.Max(0, _shown.Length - 1) : i);
        }
        else
        {
            ScrollTo(_edit, original);
        }
        UpdateMapView();
    }

    private static void ScrollTo(RichTextBox box, int line)
    {
        if (!box.IsHandleCreated) return;
        var current = FirstVisible(box);
        Win32.SendMessage(box.Handle, Win32.EM_LINESCROLL, IntPtr.Zero, new IntPtr(line - current));
    }

    private static int FirstVisible(RichTextBox box) =>
        box.IsHandleCreated ? Win32.SendMessage(box.Handle, Win32.EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero).ToInt32() : 0;

    private void UpdateMapView()
    {
        var box = _view.Visible ? _view : _edit;
        var first = FirstVisible(box);
        var rows = Math.Max(1, box.ClientSize.Height / Math.Max(1, box.Font.Height));
        if (_view.Visible && _shown.Length > 0)
        {
            var a = _shown[Math.Clamp(first, 0, _shown.Length - 1)];
            var b = _shown[Math.Clamp(first + rows - 1, 0, _shown.Length - 1)];
            _map.SetView(a, b - a + 1);
        }
        else
        {
            _map.SetView(first, rows);
        }
    }

    private static RichTextBox NewText(bool readOnly) => new()
    {
        Dock = DockStyle.Fill,
        ReadOnly = readOnly,
        BorderStyle = BorderStyle.None,
        BackColor = Color.White,
        Font = new Font("Consolas", 10f),
        WordWrap = false,
        DetectUrls = false,
        HideSelection = false,
        AcceptsTab = true,
        ScrollBars = RichTextBoxScrollBars.Both,
        LanguageOption = RichTextBoxLanguageOptions.UIFonts,
    };

    private static ContextMenuStrip EditMenu(RichTextBox box)
    {
        var m = new ContextMenuStrip();
        if (!box.ReadOnly) m.Items.Add("切り取り", null, (_, _) => box.Cut());
        m.Items.Add("コピー", null, (_, _) => box.Copy());
        if (!box.ReadOnly) m.Items.Add("貼り付け", null, (_, _) => PastePlain(box));
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("すべて選択", null, (_, _) => box.SelectAll());
        return m;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Save();
            _followTimer?.Dispose();
            _saveTimer.Dispose();
            _filterTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
