using System.Text;
using Ttmux.Core.Logs;
using Ttmux.Core.Macro;
using Ttmux.Core.Memo;
using Ttmux.Core.Text;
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

    private readonly MemoTextBox _edit = new(readOnly: false);
    private readonly MemoTextBox _view = new(readOnly: true);
    private readonly LineGutter _gutter = new();
    private readonly CheckBox _markdownToggle = new() { Text = "Markdown", AutoSize = true, Margin = new Padding(6, 6, 6, 0) };
    private readonly CheckBox _previewToggle = new() { Text = "プレビュー", AutoSize = true, Checked = true, Margin = new Padding(0, 6, 6, 0), Visible = false };
    private readonly Splitter _previewSplit = new() { Dock = DockStyle.Right, Width = 5, Visible = false, BackColor = Theme.Line };
    private MarkdownPreview? _preview;
    private bool _previewSized;
    private Panel? _body;
    private readonly System.Windows.Forms.Timer _previewTimer = new() { Interval = 300 };
    private readonly System.Windows.Forms.Timer _scrollWatch = new() { Interval = 100 };
    private (bool View, int First) _lastScroll = (false, -1);
    private int[] _viewStarts = { 0 };
    private int[] _editStarts = { 0 };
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
        bar.Controls.Add(_markdownToggle);
        bar.Controls.Add(_previewToggle);
        var chipRow = new Panel { Dock = DockStyle.Top, AutoSize = true, Padding = new Padding(6, 0, 6, 2) };
        chipRow.Controls.Add(_chips);

        var body = new Panel { Dock = DockStyle.Fill };
        body.Controls.Add(_view);
        body.Controls.Add(_edit);
        body.Controls.Add(_map);
        body.Controls.Add(_gutter);
        body.Controls.Add(_previewSplit);
        _body = body;
        body.Resize += (_, _) =>
        {
            // 見えないうちに作ったプレビューは、はじめて広さが決まったときに半分にする
            if (_preview == null || _previewSized || body.Width < 400) return;
            _previewSized = true;
            _preview.Width = body.Width / 2;
        };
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
            if (_edit.WordWrap) _editStarts = Starts(_edit.Text);
            UpdateGutter();
            _dirty = true;
            _saveTimer.Stop();
            _saveTimer.Start();
            _filterTimer.Stop();
            _filterTimer.Start();
            if (_preview is { Visible: true })
            {
                _previewTimer.Stop();
                _previewTimer.Start();
            }
        };
        _previewTimer.Tick += (_, _) =>
        {
            _previewTimer.Stop();
            _preview?.ShowMarkdown(_edit.Text);
        };
        _markdownToggle.CheckedChanged += (_, _) => SetMarkdown(_markdownToggle.Checked);
        _previewToggle.CheckedChanged += (_, _) => UpdatePreview();
        _edit.KeyDown += OnEditKeyDown;
        _edit.VScroll += (_, _) => UpdateMapView();
        _view.VScroll += (_, _) => UpdateMapView();
        _edit.Resize += (_, _) => UpdateMapView();
        _view.Resize += (_, _) => UpdateMapView();
        _edit.SelectionChanged += (_, _) => _gutter.Invalidate();
        _edit.ContextMenuStrip = EditMenu(_edit);
        _view.ContextMenuStrip = EditMenu(_view);
        _gutter.NumberAt = GutterNumber;
        _scrollWatch.Tick += (_, _) => WatchScroll();
        _scrollWatch.Start();
        TextLook.Changed += ApplyLook;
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
            _markdownToggle.Visible = false;
            _edit.ReadOnly = true;
            _followTimer = new System.Windows.Forms.Timer { Interval = 1000 };
            _followTimer.Tick += (_, _) => ReadLog();
            ReadLog();
            _followTimer.Start();
        }
        else
        {
            LoadFile();
            if (IsMarkdownPath(FilePath)) _markdownToggle.Checked = true; // .md のメモは Markdown で開く
        }
        ApplyLook();
    }

    /// <summary>フォント・色・行番号・折り返しの設定を反映する。</summary>
    private void ApplyLook()
    {
        var first = FirstVisible(Active);
        _edit.ApplyLook();
        _view.ApplyLook();
        _edit.WordWrap = _view.WordWrap = TextLook.WordWrap;
        if (_edit.WordWrap) _editStarts = Starts(_edit.Text);
        _gutter.Font = TextLook.Font;
        _gutter.Visible = TextLook.LineNumbers;
        _preview?.ApplyLook();
        if (_view.Visible) Render();
        ScrollTo(Active, first);
        UpdateGutter();
        UpdateMapView();
    }

    private RichTextBox Active => _view.Visible ? _view : _edit;

    private static int[] Starts(string text)
    {
        var list = new List<int> { 0 };
        for (var i = 0; i < text.Length; i++)
            if (text[i] == '\n') list.Add(i + 1);
        return list.ToArray();
    }

    /// <summary>折り返さないメモの欄は、表示の行がそのまま元の行。</summary>
    private bool UsesDisplayLines(RichTextBox box) => box == _edit && !_edit.WordWrap;

    /// <summary>文字の位置が、元の何行目(0 から)か。絞り込み中は見えている順の何行目か。</summary>
    private int LogicalAt(RichTextBox box, int charIndex)
    {
        if (UsesDisplayLines(box)) return box.GetLineFromCharIndex(charIndex);
        var starts = box == _view ? _viewStarts : _editStarts;
        var i = Array.BinarySearch(starts, charIndex);
        return i >= 0 ? i : Math.Max(0, ~i - 1);
    }

    /// <summary>元の行の頭の文字の位置。</summary>
    private int StartOf(RichTextBox box, int logical)
    {
        if (UsesDisplayLines(box))
        {
            var ci = box.GetFirstCharIndexFromLine(Math.Max(0, logical));
            return ci < 0 ? box.TextLength : ci;
        }
        var starts = box == _view ? _viewStarts : _editStarts;
        return starts[Math.Clamp(logical, 0, starts.Length - 1)];
    }

    private int LogicalCount(RichTextBox box) =>
        UsesDisplayLines(box) ? box.GetLineFromCharIndex(box.TextLength) + 1 : (box == _view ? _viewStarts : _editStarts).Length;

    private (int Number, bool LineStart) GutterNumber(int charIndex)
    {
        var box = Active;
        var k = LogicalAt(box, charIndex);
        var start = StartOf(box, k) == charIndex;
        if (box == _view) return (k < _shown.Length ? _shown[k] + 1 : 0, start);
        return (k + 1, start);
    }

    private void UpdateGutter()
    {
        if (!_gutter.Visible) return;
        _gutter.Target = Active;
        _gutter.SetMaxNumber(_view.Visible ? _lines.Length : LogicalCount(_edit));
    }

    /// <summary>スクロールしたら行番号を描き直す(キーやスクロールバーではスクロールの通知が来ないことがあるので見張る)。</summary>
    private void WatchScroll()
    {
        if (!Visible || !_gutter.Visible) return;
        var box = Active;
        if (!box.IsHandleCreated) return;
        var now = (box == _view, Win32.SendMessage(box.Handle, Win32.EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero).ToInt32());
        if (now == _lastScroll) return;
        _lastScroll = now;
        _gutter.Invalidate();
        UpdateMapView();
    }

    /// <summary>保存先のファイル。ログを追っているときは null。Markdown にすると拡張子が .md になる。</summary>
    public string? FilePath { get; private set; }

    /// <summary>Markdown として書いているか。</summary>
    public bool IsMarkdown => _markdownToggle.Checked;

    private static bool IsMarkdownPath(string? path) =>
        path != null && string.Equals(Path.GetExtension(path), ".md", StringComparison.OrdinalIgnoreCase);

    /// <summary>
    /// Markdown モードを切り替える。保存先の拡張子を .md / .txt に変えて、次に開いたときも同じモードになるようにする。
    /// </summary>
    private void SetMarkdown(bool on)
    {
        if (_markdownToggle.Checked != on)
        {
            _markdownToggle.Checked = on; // CheckedChanged からもう一度呼ばれる
            return;
        }
        if (FilePath != null && IsMarkdownPath(FilePath) != on)
        {
            _dirty = true;
            Save();
            var target = FreePath(Path.ChangeExtension(FilePath, on ? ".md" : ".txt"));
            try
            {
                if (File.Exists(FilePath)) File.Move(FilePath, target);
                FilePath = target;
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException)
            {
                _note.Text = $"保存先の名前を変えられませんでした(モードは次に開いたときに戻ります): {ex.Message}";
                _note.Visible = true;
            }
        }
        _previewToggle.Visible = on;
        UpdatePreview();
    }

    private static string FreePath(string path)
    {
        var stem = Path.Combine(Path.GetDirectoryName(path)!, Path.GetFileNameWithoutExtension(path));
        var ext = Path.GetExtension(path);
        for (var i = 2; File.Exists(path); i++) path = $"{stem}-{i}{ext}";
        return path;
    }

    /// <summary>Markdown でプレビューを出すときは右に並べる。</summary>
    private void UpdatePreview()
    {
        var show = _markdownToggle.Checked && _previewToggle.Checked;
        if (show && _preview == null && _body != null)
        {
            _previewSized = _body.Width >= 400;
            _preview = new MarkdownPreview { Dock = DockStyle.Right, Width = Math.Max(200, _body.Width / 2) };
            _body.Controls.Add(_preview); // 最後に足したものが一番外側(右端)に付く
        }
        if (_preview != null)
        {
            _preview.Visible = show;
            if (show && _body != null && _body.Width > 0 && _preview.Width > _body.Width - 120) _preview.Width = Math.Max(120, _body.Width / 2);
        }
        _previewSplit.Visible = show;
        if (show) _preview!.ShowMarkdown(_edit.Text);
    }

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
        return FirstDisplayLine(box) + rows >= last;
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
            _viewStarts = Starts(_view.Text);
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
        UpdateGutter();
        UpdateMapView();
    }

    private string BuildRtf()
    {
        var sb = new StringBuilder(_shown.Sum(i => _lines[i].Length) * 2 + 512);
        // 色表: 1 = 文字、2 = 一致しなかった行(薄く)、3 = 塗ったところの文字(塗りの上で読めるように濃く)、4 から = 段の塗り
        sb.Append(RtfText.Header(TextLook.FontName));
        sb.Append(@"{\colortbl ;");
        sb.Append(RtfText.ColorEntry(TextLook.ToRgb(TextLook.Fore)));
        sb.Append(RtfText.ColorEntry(TextLook.ToRgb(TextLook.Mix(TextLook.Back, TextLook.Fore, 0.45))));
        sb.Append(RtfText.ColorEntry(TextLook.ToRgb(Theme.Text)));
        foreach (var (_, light) in Palette) sb.Append(RtfText.ColorEntry(TextLook.ToRgb(light)));
        sb.Append('}').Append(RtfText.FontSize(TextLook.Font.SizeInPoints));
        foreach (var n in _shown)
        {
            var line = _lines[n];
            var dim = !_onlyHits.Checked && !_result!.Lines[n].PassedAll;
            var plain = dim ? @"\cf2 " : @"\cf1 ";
            sb.Append(@"\highlight0").Append(plain);
            var pos = 0;
            foreach (var hit in NonOverlapping(_result!.Lines[n].Hits))
            {
                if (hit.Start > pos) RtfText.Escape(sb, line[pos..hit.Start]);
                sb.Append($@"\highlight{4 + hit.Stage % Palette.Length}\cf3 ");
                RtfText.Escape(sb, line.Substring(hit.Start, hit.Length));
                sb.Append(@"\highlight0").Append(plain);
                pos = hit.Start + hit.Length;
            }
            if (pos < line.Length) RtfText.Escape(sb, line[pos..]);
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

    /// <summary>元の行(絞り込み中は見えている順の行)を一番上に出す。</summary>
    private void ScrollTo(RichTextBox box, int logical)
    {
        if (!box.IsHandleCreated) return;
        var target = box.GetLineFromCharIndex(StartOf(box, logical));
        Win32.SendMessage(box.Handle, Win32.EM_LINESCROLL, IntPtr.Zero, new IntPtr(target - FirstDisplayLine(box)));
        _gutter.Invalidate();
    }

    private static int FirstDisplayLine(RichTextBox box) =>
        box.IsHandleCreated ? Win32.SendMessage(box.Handle, Win32.EM_GETFIRSTVISIBLELINE, IntPtr.Zero, IntPtr.Zero).ToInt32() : 0;

    /// <summary>一番上に見えている元の行(絞り込み中は見えている順の行)。</summary>
    private int FirstVisible(RichTextBox box)
    {
        if (!box.IsHandleCreated) return 0;
        var ci = box.GetFirstCharIndexFromLine(FirstDisplayLine(box));
        return ci < 0 ? 0 : LogicalAt(box, ci);
    }

    /// <summary>一番下に見えている元の行。</summary>
    private int LastVisible(RichTextBox box)
    {
        if (!box.IsHandleCreated) return 0;
        var ci = box.GetCharIndexFromPosition(new Point(1, Math.Max(0, box.ClientSize.Height - 2)));
        return LogicalAt(box, ci);
    }

    private void UpdateMapView()
    {
        var box = Active;
        var first = FirstVisible(box);
        var last = Math.Max(first, LastVisible(box));
        if (_view.Visible && _shown.Length > 0)
        {
            var a = _shown[Math.Clamp(first, 0, _shown.Length - 1)];
            var b = _shown[Math.Clamp(last, 0, _shown.Length - 1)];
            _map.SetView(a, b - a + 1);
        }
        else
        {
            _map.SetView(first, last - first + 1);
        }
        _gutter.Invalidate();
    }

    private static ContextMenuStrip EditMenu(RichTextBox box)
    {
        var m = new ContextMenuStrip();
        var cut = new ToolStripMenuItem("切り取り", null, (_, _) => box.Cut());
        var paste = new ToolStripMenuItem("貼り付け", null, (_, _) => PastePlain(box));
        m.Items.Add(cut);
        m.Items.Add("コピー", null, (_, _) => box.Copy());
        m.Items.Add(paste);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add("すべて選択", null, (_, _) => box.SelectAll());
        m.Items.Add(new ToolStripSeparator());
        var markdown = new ToolStripMenuItem("Markdown モード");
        var preview = new ToolStripMenuItem("Markdown のプレビューを出す");
        var numbers = new ToolStripMenuItem("行番号を出す", null, (_, _) => TextLook.Update?.Invoke(s => s.MemoLineNumbers = !s.MemoLineNumbers));
        var wrap = new ToolStripMenuItem("右端で折り返す", null, (_, _) => TextLook.Update?.Invoke(s => s.MemoWordWrap = !s.MemoWordWrap));
        m.Items.Add(numbers);
        m.Items.Add(wrap);
        m.Items.Add(new ToolStripSeparator());
        m.Items.Add(markdown);
        m.Items.Add(preview);
        m.Opening += (_, _) =>
        {
            cut.Visible = paste.Visible = !box.ReadOnly;
            numbers.Checked = TextLook.LineNumbers;
            wrap.Checked = TextLook.WordWrap;
            numbers.Enabled = wrap.Enabled = TextLook.Update != null;
            var owner = box.Parent?.Parent as MemoView;
            markdown.Visible = preview.Visible = owner is { _follow: null };
            markdown.Checked = owner?._markdownToggle.Checked == true;
            preview.Checked = owner?._previewToggle.Checked == true;
            preview.Enabled = markdown.Checked;
        };
        markdown.Click += (_, _) => { if (box.Parent?.Parent is MemoView v) v._markdownToggle.Checked = !v._markdownToggle.Checked; };
        preview.Click += (_, _) => { if (box.Parent?.Parent is MemoView v) v._previewToggle.Checked = !v._previewToggle.Checked; };
        return m;
    }

    protected override void Dispose(bool disposing)
    {
        if (disposing)
        {
            Save();
            TextLook.Changed -= ApplyLook;
            _previewTimer.Dispose();
            _scrollWatch.Dispose();
            _followTimer?.Dispose();
            _saveTimer.Dispose();
            _filterTimer.Dispose();
        }
        base.Dispose(disposing);
    }
}
