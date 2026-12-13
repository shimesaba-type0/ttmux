namespace Ttmux.Core.Terminal;

/// <summary>
/// 端末の画面の写し。文字と飾りを桁 × 行のマスで持ち、カーソルや書ける範囲(スクロール領域)を管理する。
/// エスケープシーケンスの解釈は <see cref="VtParser"/> が行い、ここの操作を呼ぶ。
/// 画面の外の行(スクロールバック)は持たない。
/// </summary>
public sealed class VtScreen
{
    public const int MaxCols = 1000;
    public const int MaxRows = 500;

    private VtCell[][] _main;
    private VtCell[][] _alt;
    private bool[] _tabs = Array.Empty<bool>();
    private SavedCursor _savedMain;
    private SavedCursor _savedAlt;

    public VtScreen(int cols = 80, int rows = 24, bool ambiguousWide = false)
    {
        Cols = Math.Clamp(cols, 1, MaxCols);
        Rows = Math.Clamp(rows, 1, MaxRows);
        AmbiguousWide = ambiguousWide;
        _main = NewBuffer(Cols, Rows, VtAttr.Default);
        _alt = NewBuffer(Cols, Rows, VtAttr.Default);
        ResetTabs();
        ScrollBottom = Rows - 1;
        _savedMain = _savedAlt = new SavedCursor(0, 0, VtAttr.Default, false, false);
    }

    public int Cols { get; private set; }
    public int Rows { get; private set; }

    /// <summary>幅があいまいな文字(罫線や ○ など)を全角として扱うか。</summary>
    public bool AmbiguousWide { get; set; }

    public int CursorX { get; private set; }
    public int CursorY { get; private set; }

    /// <summary>最後の桁に書いた直後で、次の文字で折り返す状態。</summary>
    public bool WrapPending { get; private set; }

    public VtAttr Pen { get; set; } = VtAttr.Default;
    public int ScrollTop { get; private set; }
    public int ScrollBottom { get; private set; }
    public bool AutoWrap { get; set; } = true;
    public bool OriginMode { get; private set; }
    public bool InsertMode { get; set; }
    public bool CursorVisible { get; set; } = true;
    public bool AltScreen { get; private set; }

    /// <summary>G0 が DEC の線画用の文字(罫線)になっているか。</summary>
    public bool G0LineDrawing { get; set; }

    /// <summary>G1 が DEC の線画用の文字になっているか。</summary>
    public bool G1LineDrawing { get; set; }

    /// <summary>SO で G1 を使っているか。</summary>
    public bool ShiftOut { get; set; }

    /// <summary>OSC 0/2 で付いた題名。</summary>
    public string Title { get; set; } = "";

    /// <summary>中身が変わるたびに増える番号。描き直すかどうかの目安に使う。</summary>
    public long Version { get; private set; }

    private VtCell[][] Buffer => AltScreen ? _alt : _main;

    public VtCell this[int x, int y] => Buffer[y][x];

    /// <summary>主画面(代替画面に切り替わっていても主画面のほう)のマス。</summary>
    public VtCell MainCell(int x, int y) => _main[y][x];

    /// <summary>1 行を文字列で返す(行末の空白は除く)。</summary>
    public string RowText(int y) => RowTextOf(Buffer[y]);

    public string MainRowText(int y) => RowTextOf(_main[y]);

    private static string RowTextOf(VtCell[] row)
    {
        var sb = new System.Text.StringBuilder();
        foreach (var c in row) sb.Append(c.Display);
        return sb.ToString().TrimEnd(' ');
    }

    /// <summary>画面全体の文字(行末の空白を除き、改行でつなぐ)。</summary>
    public string Text() => string.Join("\n", Enumerable.Range(0, Rows).Select(RowText));

    private void Touch() => Version++;

    // ---- 文字を置く ----

    /// <summary>1 文字(サロゲートペアは 2 つの char で 1 文字)を今のカーソルに置く。</summary>
    public void Print(string ch)
    {
        var cp = char.ConvertToUtf32(ch, 0);
        if (ShiftOut ? G1LineDrawing : G0LineDrawing) ch = LineDrawing.Map(ch);
        var width = CharWidth.Of(cp, AmbiguousWide);
        if (width == 0)
        {
            AttachToPrevious(ch);
            return;
        }
        if (width > Cols) width = 1;

        if (WrapPending)
        {
            WrapPending = false;
            if (AutoWrap)
            {
                CursorX = 0;
                LineFeed();
            }
        }
        if (CursorX + width > Cols)
        {
            if (AutoWrap)
            {
                // 全角が最後の桁に入らないときは、そこを空けて次の行へ
                Erase(CursorY, CursorX, Cols);
                CursorX = 0;
                LineFeed();
            }
            else
            {
                CursorX = Cols - width;
            }
        }
        var row = Buffer[CursorY];
        if (InsertMode) ShiftRight(row, CursorX, width);
        ClearWide(row, CursorX);
        if (width == 2) ClearWide(row, CursorX + 1);
        row[CursorX] = new VtCell(ch == " " ? null : ch, Pen, (byte)width);
        if (width == 2) row[CursorX + 1] = new VtCell(null, Pen, 0);
        CursorX += width;
        if (CursorX >= Cols)
        {
            CursorX = Cols - 1;
            WrapPending = AutoWrap;
        }
        Touch();
    }

    /// <summary>結合文字を前のマスの文字に足す。</summary>
    private void AttachToPrevious(string ch)
    {
        int x;
        if (WrapPending) x = CursorX;
        else if (CursorX > 0) x = CursorX - 1;
        else return;
        var row = Buffer[CursorY];
        if (row[x].IsContinuation && x > 0) x--;
        if (row[x].Text == null) return;
        row[x] = row[x] with { Text = row[x].Text + ch };
        Touch();
    }

    /// <summary>全角文字の片側だけを書き換えるとき、もう片側を空白にする。</summary>
    private void ClearWide(VtCell[] row, int x)
    {
        if (x < 0 || x >= row.Length) return;
        if (row[x].IsContinuation && x > 0)
            row[x - 1] = VtCell.Blank(row[x - 1].Attr);
        else if (row[x].Width == 2 && x + 1 < row.Length)
            row[x + 1] = VtCell.Blank(row[x + 1].Attr);
    }

    private void ShiftRight(VtCell[] row, int x, int n)
    {
        for (var i = row.Length - 1; i >= x + n; i--) row[i] = row[i - n];
        for (var i = x; i < Math.Min(x + n, row.Length); i++) row[i] = VtCell.Blank(EraseAttr);
        FixRowEdges(row);
    }

    /// <summary>行の端で全角が半分に切れていたら空白にする。</summary>
    private static void FixRowEdges(VtCell[] row)
    {
        if (row.Length > 0 && row[0].IsContinuation) row[0] = VtCell.Blank(row[0].Attr);
        if (row.Length > 0 && row[^1].Width == 2) row[^1] = VtCell.Blank(row[^1].Attr);
        for (var i = 1; i < row.Length; i++)
            if (row[i].IsContinuation && row[i - 1].Width != 2) row[i] = VtCell.Blank(row[i].Attr);
        for (var i = 0; i + 1 < row.Length; i++)
            if (row[i].Width == 2 && !row[i + 1].IsContinuation) row[i] = VtCell.Blank(row[i].Attr);
    }

    /// <summary>消したマスに使う飾り。背景色だけ今の色を引き継ぐ(xterm と同じ)。</summary>
    private VtAttr EraseAttr => new(VtColor.Default, Pen.Bg, VtStyle.None);

    // ---- カーソルの動き ----

    public void CarriageReturn()
    {
        CursorX = 0;
        WrapPending = false;
    }

    /// <summary>LF。スクロール領域の下端ならその中をスクロールする。</summary>
    public void LineFeed()
    {
        WrapPending = false;
        if (CursorY == ScrollBottom) ScrollUp(1);
        else if (CursorY < Rows - 1) CursorY++;
    }

    /// <summary>RI(ESC M)。スクロール領域の上端なら下へスクロールする。</summary>
    public void ReverseIndex()
    {
        WrapPending = false;
        if (CursorY == ScrollTop) ScrollDown(1);
        else if (CursorY > 0) CursorY--;
    }

    public void Backspace()
    {
        if (WrapPending)
        {
            WrapPending = false;
            return;
        }
        if (CursorX > 0) CursorX--;
    }

    public void Tab(int count = 1)
    {
        WrapPending = false;
        for (var n = 0; n < count; n++)
        {
            var x = CursorX + 1;
            while (x < Cols - 1 && !_tabs[x]) x++;
            CursorX = Math.Min(x, Cols - 1);
        }
    }

    public void BackTab(int count = 1)
    {
        WrapPending = false;
        for (var n = 0; n < count; n++)
        {
            var x = CursorX - 1;
            while (x > 0 && !_tabs[x]) x--;
            CursorX = Math.Max(x, 0);
        }
    }

    public void SetTabStop() => _tabs[CursorX] = true;

    public void ClearTabStop(bool all)
    {
        if (all) Array.Clear(_tabs);
        else _tabs[CursorX] = false;
    }

    private void ResetTabs()
    {
        _tabs = new bool[Cols];
        for (var i = 8; i < Cols; i += 8) _tabs[i] = true;
    }

    /// <summary>カーソルを (x, y) に置く(0 始まり)。原点モードではスクロール領域の中の位置。</summary>
    public void MoveTo(int x, int y)
    {
        WrapPending = false;
        if (OriginMode)
        {
            y += ScrollTop;
            CursorY = Math.Clamp(y, ScrollTop, ScrollBottom);
        }
        else
        {
            CursorY = Math.Clamp(y, 0, Rows - 1);
        }
        CursorX = Math.Clamp(x, 0, Cols - 1);
    }

    /// <summary>上下に動かす。スクロール領域の中から出ない(外にいたら画面の端まで)。</summary>
    public void MoveVertical(int dy)
    {
        WrapPending = false;
        int top = 0, bottom = Rows - 1;
        if (CursorY >= ScrollTop && CursorY <= ScrollBottom)
        {
            top = ScrollTop;
            bottom = ScrollBottom;
        }
        CursorY = Math.Clamp(CursorY + dy, top, bottom);
    }

    public void MoveHorizontal(int dx)
    {
        WrapPending = false;
        CursorX = Math.Clamp(CursorX + dx, 0, Cols - 1);
    }

    public void SetColumn(int x)
    {
        WrapPending = false;
        CursorX = Math.Clamp(x, 0, Cols - 1);
    }

    public void SetRow(int y) => MoveTo(CursorX, y);

    // ---- 消す ----

    /// <summary>ED。0 = カーソルから後ろ、1 = 先頭からカーソルまで、2 と 3 = 全部。</summary>
    public void EraseInDisplay(int mode)
    {
        switch (mode)
        {
            case 0:
                Erase(CursorY, CursorX, Cols);
                for (var y = CursorY + 1; y < Rows; y++) Erase(y, 0, Cols);
                break;
            case 1:
                for (var y = 0; y < CursorY; y++) Erase(y, 0, Cols);
                Erase(CursorY, 0, CursorX + 1);
                break;
            case 2:
            case 3:
                for (var y = 0; y < Rows; y++) Erase(y, 0, Cols);
                break;
        }
        WrapPending = false;
        Touch();
    }

    /// <summary>EL。0 = カーソルから行末、1 = 行頭からカーソル、2 = 行全体。</summary>
    public void EraseInLine(int mode)
    {
        switch (mode)
        {
            case 0: Erase(CursorY, CursorX, Cols); break;
            case 1: Erase(CursorY, 0, CursorX + 1); break;
            case 2: Erase(CursorY, 0, Cols); break;
        }
        WrapPending = false;
        Touch();
    }

    /// <summary>ECH。カーソルから n マスを空白にする(ずらさない)。</summary>
    public void EraseChars(int n)
    {
        Erase(CursorY, CursorX, Math.Min(Cols, CursorX + Math.Max(1, n)));
        WrapPending = false;
        Touch();
    }

    private void Erase(int y, int from, int to)
    {
        var row = Buffer[y];
        from = Math.Clamp(from, 0, Cols);
        to = Math.Clamp(to, 0, Cols);
        if (from >= to) return;
        ClearWide(row, from);
        ClearWide(row, to - 1);
        var blank = VtCell.Blank(EraseAttr);
        for (var x = from; x < to; x++) row[x] = blank;
        Touch();
    }

    // ---- 挿入と削除 ----

    /// <summary>ICH。カーソルの位置に空白を n 個入れ、右をずらす。</summary>
    public void InsertChars(int n)
    {
        ShiftRight(Buffer[CursorY], CursorX, Math.Clamp(n, 1, Cols - CursorX));
        WrapPending = false;
        Touch();
    }

    /// <summary>DCH。カーソルから n 文字を消して、右を詰める。</summary>
    public void DeleteChars(int n)
    {
        n = Math.Clamp(n, 1, Cols - CursorX);
        var row = Buffer[CursorY];
        ClearWide(row, CursorX);
        for (var x = CursorX; x < Cols; x++)
            row[x] = x + n < Cols ? row[x + n] : VtCell.Blank(EraseAttr);
        FixRowEdges(row);
        WrapPending = false;
        Touch();
    }

    /// <summary>IL。カーソルの行に空行を n 行入れる(スクロール領域の中だけ)。</summary>
    public void InsertLines(int n)
    {
        if (CursorY < ScrollTop || CursorY > ScrollBottom) return;
        Shift(CursorY, ScrollBottom, -Math.Max(1, n));
        CursorX = 0;
        WrapPending = false;
    }

    /// <summary>DL。カーソルの行から n 行消して、下を詰める。</summary>
    public void DeleteLines(int n)
    {
        if (CursorY < ScrollTop || CursorY > ScrollBottom) return;
        Shift(CursorY, ScrollBottom, Math.Max(1, n));
        CursorX = 0;
        WrapPending = false;
    }

    /// <summary>スクロール領域の中を上へ n 行ずらす(SU、LF の下端)。</summary>
    public void ScrollUp(int n) => Shift(ScrollTop, ScrollBottom, Math.Max(1, n));

    /// <summary>スクロール領域の中を下へ n 行ずらす(SD、RI の上端)。</summary>
    public void ScrollDown(int n) => Shift(ScrollTop, ScrollBottom, -Math.Max(1, n));

    /// <summary>top〜bottom の行を n 行上へ(負なら下へ)ずらし、空いた行を空白にする。</summary>
    private void Shift(int top, int bottom, int n)
    {
        var buf = Buffer;
        var height = bottom - top + 1;
        if (Math.Abs(n) >= height)
        {
            for (var y = top; y <= bottom; y++) buf[y] = NewRow(Cols, EraseAttr);
            Touch();
            return;
        }
        if (n > 0)
        {
            for (var y = top; y <= bottom - n; y++) buf[y] = buf[y + n];
            for (var y = bottom - n + 1; y <= bottom; y++) buf[y] = NewRow(Cols, EraseAttr);
        }
        else
        {
            var m = -n;
            for (var y = bottom; y >= top + m; y--) buf[y] = buf[y - m];
            for (var y = top; y < top + m; y++) buf[y] = NewRow(Cols, EraseAttr);
        }
        Touch();
    }

    // ---- 設定 ----

    /// <summary>DECSTBM。top と bottom は 0 始まり。範囲がおかしいときは画面全体。カーソルは原点へ。</summary>
    public void SetScrollRegion(int top, int bottom)
    {
        top = Math.Clamp(top, 0, Rows - 1);
        bottom = Math.Clamp(bottom, 0, Rows - 1);
        if (top >= bottom)
        {
            top = 0;
            bottom = Rows - 1;
        }
        ScrollTop = top;
        ScrollBottom = bottom;
        MoveTo(0, 0);
    }

    public void SetOriginMode(bool on)
    {
        OriginMode = on;
        MoveTo(0, 0);
    }

    /// <summary>代替画面へ切り替える。clear なら代替画面を空にしてから使う。</summary>
    public void EnterAltScreen(bool clear)
    {
        if (!AltScreen)
        {
            AltScreen = true;
            if (clear) _alt = NewBuffer(Cols, Rows, EraseAttr);
        }
        WrapPending = false;
        Touch();
    }

    /// <summary>主画面へ戻る。clear なら代替画面を空にしておく。</summary>
    public void LeaveAltScreen(bool clear)
    {
        if (AltScreen)
        {
            if (clear) _alt = NewBuffer(Cols, Rows, VtAttr.Default);
            AltScreen = false;
        }
        WrapPending = false;
        Touch();
    }

    /// <summary>DECSC。今の画面(主か代替か)ごとに覚える。</summary>
    public void SaveCursor()
    {
        var s = new SavedCursor(CursorX, CursorY, Pen, OriginMode, WrapPending, G0LineDrawing, G1LineDrawing, ShiftOut);
        if (AltScreen) _savedAlt = s;
        else _savedMain = s;
    }

    /// <summary>DECRC。</summary>
    public void RestoreCursor()
    {
        var s = AltScreen ? _savedAlt : _savedMain;
        Pen = s.Pen;
        OriginMode = s.OriginMode;
        G0LineDrawing = s.G0;
        G1LineDrawing = s.G1;
        ShiftOut = s.ShiftOut;
        CursorX = Math.Clamp(s.X, 0, Cols - 1);
        CursorY = Math.Clamp(s.Y, 0, Rows - 1);
        WrapPending = s.WrapPending && CursorX == Cols - 1;
    }

    /// <summary>RIS(ESC c)。題名以外を最初の状態に戻す。</summary>
    public void Reset()
    {
        _main = NewBuffer(Cols, Rows, VtAttr.Default);
        _alt = NewBuffer(Cols, Rows, VtAttr.Default);
        AltScreen = false;
        Pen = VtAttr.Default;
        CursorX = CursorY = 0;
        WrapPending = false;
        ScrollTop = 0;
        ScrollBottom = Rows - 1;
        AutoWrap = true;
        OriginMode = false;
        InsertMode = false;
        CursorVisible = true;
        G0LineDrawing = G1LineDrawing = ShiftOut = false;
        _savedMain = _savedAlt = new SavedCursor(0, 0, VtAttr.Default, false, false);
        ResetTabs();
        Touch();
    }

    /// <summary>
    /// 大きさを変える。中身は左上を合わせて残し、はみ出す分は捨てる(行を詰め直さない)。
    /// 行が減るときは、カーソルが画面に残るよう上の行を捨てる。
    /// </summary>
    public void Resize(int cols, int rows)
    {
        cols = Math.Clamp(cols, 1, MaxCols);
        rows = Math.Clamp(rows, 1, MaxRows);
        if (cols == Cols && rows == Rows) return;
        var drop = 0;
        if (rows < Rows && CursorY >= rows) drop = CursorY - rows + 1;
        _main = Fit(_main, cols, rows, drop);
        _alt = Fit(_alt, cols, rows, drop);
        Cols = cols;
        Rows = rows;
        CursorY = Math.Clamp(CursorY - drop, 0, rows - 1);
        CursorX = Math.Clamp(CursorX, 0, cols - 1);
        WrapPending = false;
        ScrollTop = 0;
        ScrollBottom = rows - 1;
        ResetTabs();
        Touch();
    }

    private static VtCell[][] Fit(VtCell[][] buf, int cols, int rows, int drop)
    {
        var result = new VtCell[rows][];
        for (var y = 0; y < rows; y++)
        {
            var src = y + drop < buf.Length ? buf[y + drop] : null;
            var row = NewRow(cols, VtAttr.Default);
            if (src != null) Array.Copy(src, row, Math.Min(cols, src.Length));
            FixRowEdges(row);
            result[y] = row;
        }
        return result;
    }

    private static VtCell[][] NewBuffer(int cols, int rows, VtAttr attr)
    {
        var buf = new VtCell[rows][];
        for (var y = 0; y < rows; y++) buf[y] = NewRow(cols, attr);
        return buf;
    }

    private static VtCell[] NewRow(int cols, VtAttr attr)
    {
        var row = new VtCell[cols];
        Array.Fill(row, VtCell.Blank(attr));
        return row;
    }

    private readonly record struct SavedCursor(
        int X, int Y, VtAttr Pen, bool OriginMode, bool WrapPending,
        bool G0 = false, bool G1 = false, bool ShiftOut = false);
}
