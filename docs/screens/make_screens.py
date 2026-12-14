"""ttmux の画面イメージ(SVG)を作るスクリプト。

実際のスクリーンショットではなく、src/Ttmux のフォームのコード(並び・文言・色)から起こしたイメージ図です。
画面を変えたら、このファイルの該当する関数を直して、次のように作り直します。

    python docs/screens/make_screens.py

出力は同じフォルダーの *.svg です。標準ライブラリだけで動きます。
"""

from __future__ import annotations

import os
from xml.sax.saxutils import escape

OUT = os.path.dirname(os.path.abspath(__file__))

# src/Ttmux/Ui/Theme.cs と同じ色
BACK = "#F4F5F7"
PANEL = "#FFFFFF"
LINE = "#D5D9DF"
TEXT = "#1F2328"
SUB = "#6A737D"
ACCENT = "#2F6FB8"
PREFIX = "#E08A1E"
NEUTRAL = "#7B8794"
ACTIVE = "#1A73E8"  # 選択中のペイン(AppSettings.DefaultActivePaneColor)
VIEW = "#23875A"  # PaneView.ViewColor
VIEW_IN = "#C26112"  # PaneView.ViewInputColor
SYS = "#F0F0F0"  # ツールバーとステータスバー(システムの色)
MENUBAR = "#F0F1F3"  # PaneMenuBar
CANVAS = "#E6E9ED"  # 図の外側
NOTE = "#D6336C"  # 説明の番号の色(画面の色と混ざらない色)

UI_FONT = "'Yu Gothic UI','Meiryo','Hiragino Sans','Noto Sans JP','Noto Sans CJK JP',sans-serif"
MONO_FONT = "Consolas,'BIZ UDGothic','MS Gothic','Noto Sans Mono CJK JP',monospace"
# メモとビューワーの既定の文字(MemoFont: 自動なら BIZ UDゴシック)。英数字はちょうど 0.5em。
MEMO_FONT = "'BIZ UDGothic','BIZ UDゴシック','MS Gothic','Noto Sans Mono CJK JP',monospace"

# 見本のデータ(すべて架空)
ENV = {"本番": "#3A1010", "検証": "#3A2E10", "開発": "#102A3A"}
GROUP = {"本社": "#2F6FB8", "データセンター": "#8A5CD6"}


def tw(s: str, size: float, mono: bool = False) -> float:
    """文字列のおおよその幅。日本語は 1 文字 1em、英数字は 0.5〜0.6em ほど。"""
    w = 0.0
    for ch in s:
        if ord(ch) < 0x2000:
            w += 0.5 if mono else (0.66 if ch.isupper() else 0.56)
        else:
            w += 1.0
    return w * size


class Svg:
    def __init__(self, w: int, h: int, title: str, desc: str):
        self.w, self.h = w, h
        self.title, self.desc = title, desc
        self.parts: list[str] = []
        self.defs: list[str] = []
        self._clip = 0

    def add(self, s: str) -> None:
        self.parts.append(s)

    def rect(self, x, y, w, h, fill="none", stroke=None, sw=1, rx=0, opacity=None, dash=None):
        a = f'<rect x="{x:g}" y="{y:g}" width="{max(w, 0):g}" height="{max(h, 0):g}" fill="{fill}"'
        if stroke:
            a += f' stroke="{stroke}" stroke-width="{sw:g}"'
        if rx:
            a += f' rx="{rx:g}"'
        if opacity is not None:
            a += f' opacity="{opacity:g}"'
        if dash:
            a += f' stroke-dasharray="{dash}"'
        self.add(a + "/>")

    def frame(self, x, y, w, h, color, width):
        """内側に太さ width の枠。"""
        self.rect(x + width / 2, y + width / 2, w - width, h - width, stroke=color, sw=width)

    def line(self, x1, y1, x2, y2, stroke=LINE, sw=1, dash=None):
        a = f'<line x1="{x1:g}" y1="{y1:g}" x2="{x2:g}" y2="{y2:g}" stroke="{stroke}" stroke-width="{sw:g}"'
        if dash:
            a += f' stroke-dasharray="{dash}"'
        self.add(a + "/>")

    def text(self, x, y, s, size=12, fill=TEXT, weight=None, anchor="start", mono=False, deco=None, italic=False,
             font=None, length=None):
        a = f'<text x="{x:g}" y="{y:g}" font-size="{size:g}" fill="{fill}"'
        if length:
            # 幅を決めて書く(フォントが違っても、塗った位置とずれない)
            a += f' textLength="{length:g}" lengthAdjust="spacingAndGlyphs"'
        a += f' font-family="{font or (MONO_FONT if mono else UI_FONT)}"'
        if weight:
            a += f' font-weight="{weight}"'
        if anchor != "start":
            a += f' text-anchor="{anchor}"'
        if deco:
            a += f' text-decoration="{deco}"'
        if italic:
            a += ' font-style="italic"'
        a += ' xml:space="preserve"'
        self.add(a + f">{escape(s)}</text>")

    def grid_text(self, x, y, s, size, font, fill=TEXT):
        """等幅の文字を 1 文字ずつ升目に置く(どのフォントでも、塗った位置とずれない)。"""
        xs = " ".join(f"{x + i * size * 0.5:g}" for i in range(len(s)))
        self.add(f'<text x="{xs}" y="{y:g}" font-size="{size:g}" fill="{fill}" font-family="{font}" '
                 f'xml:space="preserve">{escape(s)}</text>')

    def spans(self, x, y, items, size=12, mono=True, font=None):
        """色の違う文字を 1 行に並べる。items は (文字, 色, 太字か) の並び。"""
        inner = ""
        for s, color, bold in items:
            w = ' font-weight="bold"' if bold else ""
            inner += f'<tspan fill="{color}"{w}>{escape(s)}</tspan>'
        fam = font or (MONO_FONT if mono else UI_FONT)
        self.add(f'<text x="{x:g}" y="{y:g}" font-size="{size:g}" font-family="{fam}" xml:space="preserve">{inner}</text>')

    def begin_clip(self, x, y, w, h) -> None:
        self._clip += 1
        cid = f"c{self._clip}"
        self.defs.append(f'<clipPath id="{cid}"><rect x="{x:g}" y="{y:g}" width="{w:g}" height="{h:g}"/></clipPath>')
        self.add(f'<g clip-path="url(#{cid})">')

    def end(self) -> None:
        self.add("</g>")

    def shadow(self, x, y, w, h):
        for i, op in ((6, 0.05), (4, 0.06), (2, 0.08)):
            self.rect(x - i + 3, y - i + 5, w + i * 2, h + i * 2, fill="#000", rx=i + 2, opacity=op)

    def note(self, x, y, n):
        """説明用の番号。"""
        self.add(f'<circle cx="{x:g}" cy="{y:g}" r="11" fill="{NOTE}" stroke="#fff" stroke-width="2"/>')
        self.text(x, y + 4.5, str(n), size=13, fill="#fff", weight="bold", anchor="middle")

    def save(self, name: str) -> None:
        body = "\n".join(self.parts)
        defs = f"<defs>{''.join(self.defs)}</defs>\n" if self.defs else ""
        svg = (
            f'<svg xmlns="http://www.w3.org/2000/svg" width="{self.w}" height="{self.h}" '
            f'viewBox="0 0 {self.w} {self.h}" role="img" aria-labelledby="title desc">\n'
            f'<title id="title">{escape(self.title)}</title>\n'
            f'<desc id="desc">{escape(self.desc)}</desc>\n{defs}'
            f'<rect width="{self.w}" height="{self.h}" fill="{CANVAS}"/>\n{body}\n'
            f'<text x="{self.w - 12}" y="{self.h - 8}" font-size="11" fill="#8A929B" text-anchor="end" '
            f'font-family="{UI_FONT}">ttmux 画面イメージ(コードから起こした図・実際の画面とは細部が違います)</text>\n'
            "</svg>\n"
        )
        with open(os.path.join(OUT, name), "w", encoding="utf-8", newline="\n") as f:
            f.write(svg)
        print("wrote", name)


# ---------------------------------------------------------------- 部品


def chevron(s: Svg, cx, cy, direction="down", color=SUB, size=4.0, sw=1.3):
    """⌄ › ▾ などの記号は、フォントによって出ないので線で描く。"""
    k = size
    pts = {
        "down": [(cx - k, cy - k / 2), (cx, cy + k / 2), (cx + k, cy - k / 2)],
        "right": [(cx - k / 2, cy - k), (cx + k / 2, cy), (cx - k / 2, cy + k)],
        "up": [(cx - k, cy + k / 2), (cx, cy - k / 2), (cx + k, cy + k / 2)],
    }[direction]
    s.add('<polyline points="' + " ".join(f"{a:g},{b:g}" for a, b in pts)
          + f'" fill="none" stroke="{color}" stroke-width="{sw:g}" stroke-linecap="round" stroke-linejoin="round"/>')


def caret(s: Svg, cx, cy, color=SUB):
    """ドロップダウンの ▾。"""
    s.add(f'<polygon points="{cx - 3.5:g},{cy - 2:g} {cx + 3.5:g},{cy - 2:g} {cx:g},{cy + 2.5:g}" fill="{color}"/>')


def cross(s: Svg, cx, cy, color=TEXT, k=4.5, sw=1.1):
    s.line(cx - k, cy - k, cx + k, cy + k, stroke=color, sw=sw)
    s.line(cx - k, cy + k, cx + k, cy - k, stroke=color, sw=sw)


def refresh_icon(s: Svg, cx, cy, color=TEXT):
    s.add(f'<path d="M {cx + 4.5:g} {cy - 2:g} A 5 5 0 1 0 {cx + 4:g} {cy + 3:g}" fill="none" stroke="{color}" stroke-width="1.3"/>')
    s.add(f'<polygon points="{cx + 2:g},{cy - 3.5:g} {cx + 6.5:g},{cy - 4.5:g} {cx + 5.5:g},{cy:g}" fill="{color}"/>')


def check_mark(s: Svg, x, y, color=TEXT):
    s.add(f'<polyline points="{x:g},{y:g} {x + 3:g},{y + 3:g} {x + 8:g},{y - 3:g}" fill="none" stroke="{color}" stroke-width="1.4"/>')


def app_icon(s: Svg, x, y, size=16):
    """assets/icon/ttmux-small.svg と同じ絵。"""
    k = size / 16
    s.add(
        f'<g transform="translate({x:g},{y:g}) scale({k:g})">'
        '<rect x="0.5" y="0.5" width="15" height="15" rx="3.5" fill="#1e2a4a" stroke="#4a62a0"/>'
        '<polyline points="3.5,4.5 6.5,8 3.5,11.5" fill="none" stroke="#5eead4" stroke-width="2" stroke-linejoin="round"/>'
        '<rect x="8" y="4" width="5" height="2" rx="1" fill="#ffffff"/>'
        '<rect x="8" y="7" width="5" height="2" rx="1" fill="#f5b84b"/>'
        '<rect x="8" y="10" width="5" height="2" rx="1" fill="#ff8a65"/></g>'
    )


def window(s: Svg, x, y, w, h, title, tool=False, icon=True, dark=False):
    """Windows 11 風のウィンドウ枠。中身の左上と大きさを返す。"""
    th = 26 if tool else 32
    s.shadow(x, y, w, h)
    s.rect(x, y, w, h, fill=("#15181C" if dark else PANEL), stroke="#9AA3AD", rx=6)
    s.rect(x + 1, y + 1, w - 2, th, fill=("#202328" if dark else "#F3F3F3"), rx=5)
    s.rect(x + 1, y + th - 4, w - 2, 5, fill=("#202328" if dark else "#F3F3F3"))
    ink = "#E6E8EB" if dark else TEXT
    tx = x + 12
    if icon and not tool:
        app_icon(s, x + 10, y + (th - 16) / 2)
        tx = x + 34
    s.text(tx, y + th / 2 + 4.5, title, size=12, fill=ink)
    my = y + th / 2
    if tool:
        cross(s, x + w - 16, my, ink, k=4)
    else:
        s.line(x + w - 115 - 5, my, x + w - 115 + 5, my, stroke=ink)
        s.rect(x + w - 69 - 5, my - 5, 10, 10, stroke=ink)
        cross(s, x + w - 23, my, ink)
    return x + 1, y + th + 1, w - 2, h - th - 2


def button(s: Svg, x, y, label, size=12, w=None, primary=False, h=24, checked=False):
    bw = w if w else tw(label, size) + 22
    fill = "#E5F1FB" if checked else ("#2F6FB8" if primary else "#FDFDFD")
    stroke = "#0078D4" if (primary or checked) else "#BFC5CC"
    s.rect(x, y, bw, h, fill=fill, stroke=stroke, rx=3)
    s.text(x + bw / 2, y + h / 2 + size * 0.38, label, size=size, fill=("#fff" if primary else TEXT), anchor="middle")
    return bw


def textbox(s: Svg, x, y, w, value="", placeholder="", size=12, h=24, mono=False, focus=False):
    s.rect(x, y, w, h, fill="#fff", stroke=("#0078D4" if focus else "#BFC5CC"), rx=2)
    if focus:
        s.line(x + 1, y + h - 1, x + w - 1, y + h - 1, stroke="#0078D4", sw=2)
    if value:
        s.text(x + 6, y + h / 2 + size * 0.38, value, size=size, mono=mono)
    elif placeholder:
        s.text(x + 6, y + h / 2 + size * 0.38, placeholder, size=size, fill="#9AA0A6")


def combo(s: Svg, x, y, w, value, size=12, h=24):
    s.rect(x, y, w, h, fill="#fff", stroke="#BFC5CC", rx=2)
    s.text(x + 6, y + h / 2 + size * 0.38, value, size=size)
    chevron(s, x + w - 12, y + h / 2, "down", size=3.5)


def checkbox(s: Svg, x, y, label, checked=True, size=12, radio=False):
    if radio:
        s.add(f'<circle cx="{x + 7:g}" cy="{y + 7:g}" r="6.5" fill="#fff" stroke="{"#0078D4" if checked else "#7A828B"}"/>')
        if checked:
            s.add(f'<circle cx="{x + 7:g}" cy="{y + 7:g}" r="3.5" fill="#0078D4"/>')
    else:
        s.rect(x, y, 14, 14, fill=("#0078D4" if checked else "#fff"), stroke=("#0078D4" if checked else "#7A828B"), rx=2)
        if checked:
            s.add(f'<polyline points="{x + 3:g},{y + 7:g} {x + 6:g},{y + 10:g} {x + 11:g},{y + 4:g}" fill="none" stroke="#fff" stroke-width="1.8"/>')
    s.text(x + 20, y + 11.5, label, size=size)
    return 20 + tw(label, size)


def toolbar(s: Svg, x, y, w, items, right=(), h=26):
    """WinForms の ToolStrip(System の描き方)。items は文字列か "|"(区切り)。末尾が ▾ ならドロップダウン。"""
    s.rect(x, y, w, h, fill=SYS)
    s.line(x, y + h - 0.5, x + w, y + h - 0.5, stroke="#DADADA")
    cx = x + 6
    pos = {}
    for it in items:
        if it == "|":
            s.line(cx + 3, y + 5, cx + 3, y + h - 5, stroke="#BDBDBD")
            cx += 8
            continue
        label = it.rstrip(" ▾")
        drop = it.endswith("▾")
        lw = tw(label, 12) + (22 if drop else 12)
        s.text(cx + 6, y + h / 2 + 4.5, label, size=12)
        if drop:
            caret(s, cx + lw - 9, y + h / 2)
        pos[label] = (cx, lw)
        cx += lw + 2
    rx = x + w - 6
    for it in right:
        label = it.rstrip(" ▾")
        drop = it.endswith("▾")
        lw = tw(label, 12) + (22 if drop else 12)
        rx -= lw + 2
        s.text(rx + 6, y + h / 2 + 4.5, label, size=12)
        if drop:
            caret(s, rx + lw - 9, y + h / 2)
        pos[label] = (rx, lw)
    return pos


def statusbar(s: Svg, x, y, w, cells, h=22):
    s.rect(x, y, w, h, fill=SYS)
    s.line(x, y + 0.5, x + w, y + 0.5, stroke="#DADADA")
    cx = x + 6
    for text, color, back in cells:
        cw = tw(text, 11.5) + 12
        if back:
            s.rect(cx, y + 2, cw, h - 4, fill=back)
        s.text(cx + 6, y + h / 2 + 4.2, text, size=11.5, fill=color)
        cx += cw + 8


def tabbar(s: Svg, x, y, w, tabs, h=32):
    """Ui/TabBar.cs。tabs は (題, 色, 選択中か, view の点)。"""
    s.rect(x, y, w, h, fill=BACK)
    cx = x + 6
    for i, (title, color, selected, dot) in enumerate(tabs):
        label = f"{i + 1}  {title}"
        tw_ = tw(label, 12) + 28 + 16
        r = (cx, y + 4, tw_, h - 4)
        s.rect(*r, fill=(PANEL if selected else BACK))
        if selected:
            s.line(r[0], r[1], r[0], r[1] + r[3], stroke=LINE)
            s.line(r[0] + r[2], r[1], r[0] + r[2], r[1] + r[3], stroke=LINE)
        s.rect(r[0], r[1], r[2], 3 if selected else 2, fill=color)
        if dot:
            s.add(f'<circle cx="{r[0] + 7:g}" cy="{r[1] + r[3] / 2:g}" r="3" fill="{VIEW}"/>')
        s.text(r[0] + 12, r[1] + r[3] / 2 + 4.5, label, size=12, fill=(TEXT if selected else SUB),
               weight=("bold" if selected else None))
        s.text(r[0] + r[2] - 13, r[1] + r[3] / 2 + 4.5, "×", size=12, fill=SUB, anchor="middle")
        cx += tw_ + 1
    s.line(x, y + h - 0.5, x + w, y + h - 0.5, stroke=LINE)


TT_MENU = ["ファイル(F)", "編集(E)", "設定(S)", "コントロール(O)", "ウィンドウ(W)", "ヘルプ(H)"]


def terminal(s: Svg, x, y, w, h, lines, bg="#000000", fg="#FFFFFF", size=11.5, scrollbar=True):
    """Tera Term の端末の面。lines は文字列か spans 用の並び。"""
    s.rect(x, y, w, h, fill=bg)
    s.begin_clip(x, y, w - (12 if scrollbar else 0), h)
    lh = size * 1.32
    ty = y + 4 + size
    for ln in lines:
        if ty > y + h:
            break
        if isinstance(ln, str):
            s.text(x + 5, ty, ln, size=size, fill=fg, mono=True)
        else:
            s.spans(x + 5, ty, [(t, c or fg, b) for t, c, b in ln], size=size)
        ty += lh
    s.end()
    if scrollbar:
        s.rect(x + w - 12, y, 12, h, fill="#EDEDED")
        s.rect(x + w - 10, y + h - 40, 8, 34, fill="#C2C2C2", rx=4)


def pane(s: Svg, x, y, w, h, num, name, *, focused=False, group=NEUTRAL, lines=(), bg="#000", fg="#fff",
         menubar=True, view=None, floating=False, border=4):
    """Panes/PaneView.cs の描き方。view は None / "send" / "input"。"""
    hh = 22
    if focused:
        s.rect(x, y, w, h, fill=ACTIVE)
    elif view:
        s.rect(x, y, w, h, fill=(VIEW_IN if view == "input" else VIEW))
    else:
        s.rect(x, y, w, h, fill=BACK)
        s.rect(x + 0.5, y + 0.5, w - 1, h - 1, stroke=LINE)
    head = ACTIVE if focused else BACK
    s.rect(x, y, w, hh, fill=head)
    s.rect(x, y, 4, hh, fill=group)
    btn = {None: "view へ", "send": "● view に表示中", "input": "● view 表示中・view 入力可"}[view]
    bw = tw(btn, 11) + 12
    bx = x + w - bw - 6
    if view:
        s.rect(bx, y + 3, bw, hh - 6, fill=(VIEW_IN if view == "input" else VIEW))
        s.text(bx + bw / 2, y + hh / 2 + 4, btn, size=11, fill="#fff", anchor="middle")
    else:
        s.rect(bx + 0.5, y + 3.5, bw - 1, hh - 7, fill=PANEL, stroke=LINE)
        s.text(bx + bw / 2, y + hh / 2 + 4, btn, size=11, fill=SUB, anchor="middle")
    label = ("▶ " if focused else "") + f"#{num}  {name}" + ("   ・浮かせ中" if floating else "")
    s.text(x + 10, y + hh / 2 + 4.5, label, size=12, fill=("#fff" if focused else SUB), weight=("bold" if focused else None))
    top = y + hh
    if menubar:
        s.rect(x + border, top, w - border * 2, 20, fill=MENUBAR)
        mx = x + border + 4
        for m in TT_MENU:
            s.text(mx + 5, top + 14, m, size=11)
            mx += tw(m, 11) + 12
        top += 20
    terminal(s, x + border, top, w - border * 2, y + h - border - top, lines, bg=bg, fg=fg)


def context_menu(s: Svg, x, y, items, w=None, hot=None):
    """ContextMenuStrip。items は (文字, キー, 有効か, 下に続くか, 印) か "-"、見出しは ("#", 文字)。"""
    rows = []
    for it in items:
        rows.append(it)
    ih, sh = 22, 7
    height = sum(sh if r == "-" else ih for r in rows) + 6
    if w is None:
        w = 0
        for r in rows:
            if r == "-" or r[0] == "#":
                continue
            w = max(w, tw(r[0], 12) + tw(r[1], 12) + 70)
    s.shadow(x, y, w, height)
    s.rect(x, y, w, height, fill="#FBFBFB", stroke="#CCCCCC")
    cy = y + 3
    for i, r in enumerate(rows):
        if r == "-":
            s.line(x + 8, cy + 3.5, x + w - 8, cy + 3.5, stroke="#D7D7D7")
            cy += sh
            continue
        if r[0] == "#":
            s.text(x + 12, cy + 15, r[1], size=12, weight="bold")
            cy += ih
            continue
        defaults = [None, "", True, False, False]
        label, key, enabled, sub, mark = list(r) + defaults[len(r):]
        if hot == i:
            s.rect(x + 3, cy, w - 6, ih, fill="#DDE8F6", stroke="#9CC0EA", rx=2)
        ink = TEXT if enabled else "#A0A4A8"
        if mark:
            check_mark(s, x + 9, cy + 12, ink)
        s.text(x + 24, cy + 15, label, size=12, fill=ink)
        if key:
            s.text(x + w - 26, cy + 15, key, size=11.5, fill=(SUB if enabled else "#B8BCC0"), anchor="end")
        if sub:
            chevron(s, x + w - 12, cy + 11, "right", ink, size=3.5)
        cy += ih
    return w, height


# ---------------------------------------------------------------- 端末の中身(見本)

W1 = [
    "Last login: Mon Dec 14 09:12:03 2026 from 10.0.0.5",
    [("[admin@web01-prod ~]$ ", "#7EE787", False), ("systemctl status nginx", None, False)],
    [("● ", "#7EE787", False), ("nginx.service - The nginx HTTP and reverse proxy server", None, False)],
    "     Loaded: loaded (/usr/lib/systemd/system/nginx.service; enabled)",
    [("     Active: ", None, False), ("active (running)", "#7EE787", True), (" since Mon 2026-12-14 08:58:41 JST", None, False)],
    "   Main PID: 1123 (nginx)",
    "      Tasks: 5 (limit: 23060)",
    "     Memory: 9.8M",
    [("[admin@web01-prod ~]$ ", "#7EE787", False), ("tail -f /var/log/nginx/access.log", None, False)],
    '10.0.2.15 - - [14/Dec/2026:09:13:02 +0900] "GET / HTTP/1.1" 200 612',
    '10.0.2.15 - - [14/Dec/2026:09:13:04 +0900] "GET /api/health HTTP/1.1" 200 2',
    '10.0.3.21 - - [14/Dec/2026:09:13:09 +0900] "GET /login HTTP/1.1" 200 3184',
    '10.0.3.21 - - [14/Dec/2026:09:13:10 +0900] "POST /login HTTP/1.1" 302 0',
    '10.0.3.21 - - [14/Dec/2026:09:13:10 +0900] "GET /dashboard HTTP/1.1" 200 15520',
    '10.0.2.15 - - [14/Dec/2026:09:13:14 +0900] "GET /api/health HTTP/1.1" 200 2',
    '10.0.4.40 - - [14/Dec/2026:09:13:18 +0900] "GET /static/app.js HTTP/1.1" 304 0',
    '10.0.2.15 - - [14/Dec/2026:09:13:24 +0900] "GET /api/health HTTP/1.1" 200 2',
    '10.0.4.40 - - [14/Dec/2026:09:13:31 +0900] "GET /api/items?page=2 HTTP/1.1" 200 8812',
    '10.0.3.21 - - [14/Dec/2026:09:13:33 +0900] "GET /api/items/41 HTTP/1.1" 404 153',
    '10.0.2.15 - - [14/Dec/2026:09:13:34 +0900] "GET /api/health HTTP/1.1" 200 2',
    "",
]

DB1 = [
    [("[postgres@db01-prod ~]$ ", "#7EE787", False), ("psql -c 'select now(), pg_is_in_recovery();'", None, False)],
    "              now              | pg_is_in_recovery",
    "-------------------------------+-------------------",
    " 2026-12-14 09:13:40.218+09    | f",
    "(1 row)",
    "",
    [("[postgres@db01-prod ~]$ ", "#7EE787", False), ("df -h /var/lib/pgsql", None, False)],
    "Filesystem      Size  Used Avail Use% Mounted on",
    "/dev/sdb1       500G  212G  288G  43% /var/lib/pgsql",
    [("[postgres@db01-prod ~]$ ", "#7EE787", False), ("", None, False)],
]

SW1 = [
    "core-sw01#show ip interface brief",
    "Interface              IP-Address      OK? Method Status  Protocol",
    "Vlan1                  unassigned      YES NVRAM  admin down down",
    "Vlan10                 10.0.10.1       YES NVRAM  up      up",
    "Vlan20                 10.0.20.1       YES NVRAM  up      up",
    "GigabitEthernet1/0/1   unassigned      YES unset  up      up",
    "GigabitEthernet1/0/2   unassigned      YES unset  up      up",
    "GigabitEthernet1/0/3   unassigned      YES unset  down    down",
    "core-sw01#",
]

STG = [
    [("[admin@web01-stg ~]$ ", "#7EE787", False), ("sudo dnf check-update | head -4", None, False)],
    "Last metadata expiration check: 0:12:44 ago.",
    "kernel.x86_64          5.14.0-611.el9      baseos",
    "nginx.x86_64           1:1.26.3-1.el9      appstream",
    "openssl.x86_64         1:3.5.1-4.el9       baseos",
    [("[admin@web01-stg ~]$ ", "#7EE787", False), ("", None, False)],
]

# ---------------------------------------------------------------- 左の一覧


def sidebar(s: Svg, x, y, w, h, hot=None):
    """MainForm.Sidebar.cs の木。"""
    s.rect(x, y, w, h, fill=BACK)
    s.text(x + 6, y + 18, "ホスト", size=12, fill=SUB)
    s.text(x + w - 42, y + 19, "＋", size=13, anchor="middle")
    refresh_icon(s, x + w - 14, y + 14)
    rows = [
        # (段, 種類, 文字, 色, 補足, 開いているか)
        (0, "sec", "ホスト(接続)", ACCENT, "", True),
        (1, "grp", "本社", GROUP["本社"], "", True),
        (2, "sub", "Web", None, "", True),
        (3, "host", "web01-prod", ENV["本番"], "本番 #nginx", None),
        (3, "host", "web02-prod", ENV["本番"], "本番 #nginx", None),
        (3, "host", "web01-stg", ENV["検証"], "検証 #nginx", None),
        (3, "add", "＋ ホストを登録…", None, "", None),
        (2, "sub", "DB", None, "", True),
        (3, "host", "db01-prod", ENV["本番"], "本番 #postgres", None),
        (3, "add", "＋ ホストを登録…", None, "", None),
        (2, "add", "＋ ホストを登録…", None, "", None),
        (1, "grp", "データセンター", GROUP["データセンター"], "", True),
        (2, "host", "core-sw01", ENV["本番"], "本番 #cisco", None),
        (2, "host", "core-sw02", ENV["本番"], "本番 #cisco", None),
        (2, "add", "＋ ホストを登録…", None, "", None),
        (1, "add", "＋ ホストを登録…(グループなし)", None, "", None),
        (1, "add", "＋ グループを作る…", None, "", None),
        (0, "sec", "マクロ(自動化)", ACCENT, "", True),
        (1, "grp", "データセンター", GROUP["データセンター"], "", True),
        (2, "host", "show-run を取る", None, "#cisco", None),
        (2, "add", "＋ マクロを登録…", None, "", None),
        (1, "add", "＋ マクロを登録…(グループなし)", None, "", None),
        (0, "sec", "未登録のマクロ(フォルダー)", ACCENT, "", False),
        (0, "ws", "ワークスペース", PREFIX, "", True),
        (1, "item", "本番監視(朝)", None, "", None),
    ]
    s.begin_clip(x, y + 28, w, h - 28)
    cy = y + 28
    for i, (lv, kind, label, color, extra, opened) in enumerate(rows):
        if cy > y + h:
            break
        if hot == i:
            s.rect(x, cy, w, 24, fill=PANEL)
        ix = x + 4 + lv * 16
        if opened is not None:
            chevron(s, ix + 5, cy + 12, "down" if opened else "right", size=3.5)
        tx = ix + 16
        bold = kind in ("sec", "grp", "ws")
        if kind in ("sec", "grp", "ws"):
            s.rect(tx, cy + 4, 4, 16, fill=color)
            tx += 10
        elif kind == "host" and color:
            s.rect(tx + 0.5, cy + 7.5, 10, 10, fill=color, stroke=LINE)
            tx += 16
        ink = ACCENT if kind == "add" else TEXT
        s.text(tx, cy + 16, label, size=12, fill=ink, weight=("bold" if bold else None))
        if extra:
            s.text(tx + tw(label, 12) + 5, cy + 16, extra, size=12, fill=SUB)
        cy += 24
    s.end()


# ---------------------------------------------------------------- 図


def main_window(s: Svg, X, Y, W, H, notes=True):
    cx, cy, cw, ch = window(s, X, Y, W, H, "ttmux")
    pos = toolbar(
        s, cx, cy, cw,
        ["トリガー", "ランチャー", "マクロから開く…", "＋ 空のタブ", "＋ メモ", "登録 ▾", "|",
         "並べ方: メイン+サブ ▾", "番号", "探す", "一時最大化", "|", "view ▾"],
        right=["設定", "ロック ▾"],
    )
    tabbar(s, cx, cy + 26, cw, [("メイン", ACCENT, True, False), ("検証環境", GROUP["本社"], False, False),
                                ("メモ", NEUTRAL, False, False)])
    top = cy + 58
    bottom = cy + ch - 22
    sidebar(s, cx, top, 220, bottom - top)
    s.rect(cx + 220, top, 4, bottom - top, fill=BACK)
    ax, aw = cx + 224, cw - 224
    s.rect(ax, top, aw, bottom - top, fill=BACK)
    g = 4
    mw = int((aw - g * 3) * 0.6)
    lh = bottom - top - g * 2
    pane(s, ax + g, top + g, mw, lh, 1, "web01-prod", focused=True, group=GROUP["本社"], lines=W1, bg=ENV["本番"])
    rx = ax + g * 2 + mw
    rw = aw - mw - g * 3
    rh = (lh - g) // 2
    pane(s, rx, top + g, rw, rh, 2, "db01-prod", group=GROUP["本社"], lines=DB1, bg=ENV["本番"])
    pane(s, rx, top + g * 2 + rh, rw, lh - rh - g, 3, "core-sw01", group=GROUP["データセンター"], lines=SW1, bg=ENV["本番"])
    statusbar(s, cx, bottom, cw, [("トリガー: Ctrl+G を 500ms 以内に 2 回", TEXT, None),
                                   ("メモに貼って、上の欄に語を入れて Enter で絞り込めます。", SUB, None)])
    if notes:
        s.note(cx + 880, cy + 13, 1)
        s.note(cx + 350, cy + 42, 2)
        s.note(cx + 120, top + 14, 3)
        s.note(ax + 175, top + 15, 4)
        s.note(ax + 470, top + 36, 5)
        s.note(ax + g + mw - 70, top + 15, 6)
        s.note(cx + cw - 220, bottom + 11, 7)
        x0, lw0 = pos["並べ方: メイン+サブ"]
        s.note(x0 + lw0 / 2, cy + 42, 8)
    return ax, top, aw, bottom - top


def fig_main():
    s = Svg(1320, 868, "ttmux のメイン画面",
            "左にホストとマクロの一覧、上にツールバーとタブ、中央に Tera Term のペインを 3 枚「メイン+サブ」で並べた画面。"
            "選択中のペイン #1 は青い太枠と、▶ の付いた青い見出しで示す。")
    main_window(s, 20, 20, 1280, 820)
    s.save("01-main.svg")


def fig_pane_menu():
    s = Svg(1120, 780, "ペインの右クリックメニュー",
            "ペインの見出しを右クリックしたときのメニュー。移動・入れ替え・タブ・浮かせる・並べ方・view・マクロ・色・閉じるが並び、"
            "右にトリガーのあとのキーが出る。")
    X, Y = 20, 20
    cx, cy, cw, ch = window(s, X, Y, 1080, 732, "ttmux")
    toolbar(s, cx, cy, cw, ["トリガー", "ランチャー", "マクロから開く…", "＋ 空のタブ", "＋ メモ", "登録 ▾", "|",
                            "並べ方: 横に並べる ▾", "番号", "探す", "一時最大化", "|", "view ▾"], right=["設定", "ロック ▾"])
    tabbar(s, cx, cy + 26, cw, [("メイン", ACCENT, True, False), ("検証環境", GROUP["本社"], False, False)])
    top = cy + 58
    bottom = cy + ch - 22
    s.rect(cx, top, cw, bottom - top, fill=BACK)
    g = 4
    pw = (cw - g * 3) // 2
    pane(s, cx + g, top + g, pw, bottom - top - g * 2, 1, "web01-prod", focused=True, group=GROUP["本社"], lines=W1, bg=ENV["本番"])
    pane(s, cx + g * 2 + pw, top + g, pw, bottom - top - g * 2, 2, "web02-prod", group=GROUP["本社"], lines=W1[8:], bg=ENV["本番"])
    statusbar(s, cx, bottom, cw, [("トリガー: Ctrl+G を 500ms 以内に 2 回", TEXT, None)])
    k = "Ctrl+G×2  "
    items = [
        ("#", "web01-prod"), "-",
        ("左のペインへ", k + "←"), ("右のペインへ", k + "→"), ("上のペインへ", k + "↑"), ("下のペインへ", k + "↓"),
        ("入れ替える", "", True, True), "-",
        ("ほかのタブへ移す", "", True, True), ("新しいタブへ移す", k + "N"), ("別ウィンドウへ切り離す", k + "D"),
        ("浮かせる(重ねて置く)", k + "O"), "-",
        ("一時最大化", k + "Z"), ("並べ方", k + "Space", True, True), ("番号を出す", k + "Q"), ("ウィンドウを探す", k + "W"), "-",
        ("view に送る", k + "S"), ("view でこのペインだけ大きく", "", False), ("view からの入力を許可", k + "I", False),
        ("view に送るログを指定…", "", False), ("view を一時停止", k + "Shift+S", False), "-",
        ("マクロ", "", True, True), ("ログをメモへ", "", True, True), ("色を変える…", k + "K"), ("Tera Term のメニュー", k + "T"),
        ("Tera Term のメニューバーを出す", "", True, False, True), "-",
        ("閉じる", k + "X"),
    ]
    mx, my = cx + 230, top + 14
    mw, _ = context_menu(s, mx, my, items, hot=6)
    # 入れ替えるの下の段
    context_menu(s, mx + mw - 4, my + 3 + 22 + 7 + 22 * 4, [
        ("左と入れ替える", k + "Shift+←"), ("右と入れ替える", k + "Shift+→"),
        ("上と入れ替える", k + "Shift+↑"), ("下と入れ替える", k + "Shift+↓")], hot=1)
    s.save("02-pane-menu.svg")


def fig_floating():
    s = Svg(1120, 700, "浮かせたペイン",
            "同じタブの中で、タイルに並べた 2 枚の上に、浮かせたペイン #3 を重ねて置いた画面。浮かせたペインの見出しには「・浮かせ中」が付く。"
            "数字の大きな番号は、トリガーのあと q で出るペインの番号。")
    X, Y = 20, 20
    cx, cy, cw, ch = window(s, X, Y, 1080, 652, "ttmux")
    toolbar(s, cx, cy, cw, ["トリガー", "ランチャー", "マクロから開く…", "＋ 空のタブ", "＋ メモ", "登録 ▾", "|",
                            "並べ方: 縦に積む ▾", "番号", "探す", "一時最大化", "|", "view ▾"], right=["設定", "ロック ▾"])
    tabbar(s, cx, cy + 26, cw, [("メイン", ACCENT, True, False)])
    top = cy + 58
    bottom = cy + ch - 22
    s.rect(cx, top, cw, bottom - top, fill=BACK)
    g = 4
    ph = (bottom - top - g * 3) // 2
    pane(s, cx + g, top + g, cw - g * 2, ph, 1, "web01-prod", group=GROUP["本社"], lines=W1[8:], bg=ENV["本番"])
    pane(s, cx + g, top + g * 2 + ph, cw - g * 2, ph, 2, "db01-prod", group=GROUP["本社"], lines=DB1, bg=ENV["本番"])
    fx, fy, fw, fh = cx + 520, top + 120, 470, 300
    s.shadow(fx, fy, fw, fh)
    pane(s, fx, fy, fw, fh, 3, "web01-stg", focused=True, group=GROUP["本社"], lines=STG, bg=ENV["検証"], floating=True)
    # 大きな番号(トリガーのあと q)
    for n, (nx, ny) in enumerate(((cx + 300, top + 130), (cx + 300, top + 130 + ph + g), (fx + fw / 2, fy + fh / 2 + 20)), 1):
        s.rect(nx - 34, ny - 46, 68, 76, fill="#000", rx=10, opacity=0.55)
        s.text(nx, ny + 18, str(n), size=58, fill="#fff", weight="bold", anchor="middle")
    s.text(fx + fw - 6, fy + fh + 16, "縁や角をドラッグで大きさ、見出しをドラッグで移動", size=11.5, fill=SUB, anchor="end")
    statusbar(s, cx, bottom, cw, [("トリガー: Ctrl+G を 500ms 以内に 2 回", TEXT, None),
                                   ("数字を押すとそのペインへ移ります。", SUB, None)])
    s.save("03-floating.svg")


def fig_launcher():
    s = Svg(640, 520, "ランチャー",
            "名前を打つと候補がその場で絞り込まれる。#タグでも絞れる。左の帯はグループの色、右の札は環境。")
    x, y, w, h = window(s, 40, 30, 560, 448, "ランチャー", tool=True)
    p = 8
    textbox(s, x + p, y + p, w - p * 2, value="web #nginx", size=15, h=30, focus=True)
    s.add(f'<line x1="{x + p + 6 + tw("web #nginx", 15) + 1:g}" y1="{y + p + 6:g}" x2="{x + p + 6 + tw("web #nginx", 15) + 1:g}" '
          f'y2="{y + p + 24:g}" stroke="{TEXT}" stroke-width="1"/>')
    items = [
        ("web01-prod", "本社 › Web   #nginx   web01.ttl", "本番", True),
        ("web02-prod", "本社 › Web   #nginx   web02.ttl", "本番", False),
        ("web01-stg", "本社 › Web   #nginx   web01-stg.ttl", "検証", False),
    ]
    ly = y + p + 30 + 6
    for name, sub, env, sel in items:
        s.rect(x + p, ly, w - p * 2, 40, fill=("#E3EEFA" if sel else PANEL))
        s.rect(x + p, ly + 4, 4, 32, fill=GROUP["本社"])
        s.text(x + p + 12, ly + 18, name, size=13, weight="bold")
        s.text(x + p + 12, ly + 34, sub, size=11, fill=SUB)
        ew = tw(env, 11) + 8
        s.rect(x + w - p - ew - 16, ly + 11, ew, 18, fill=ENV[env])
        s.text(x + w - p - 16 - ew / 2, ly + 24, env, size=11, fill="#fff", anchor="middle")
        ly += 40
    s.text(x + p, y + h - 10, "↑↓ で選ぶ、Enter で接続、Shift+Enter で新しいタブに、Esc で閉じる。#タグ で絞れる",
           size=11.5, fill=SUB)
    s.save("04-launcher.svg")


MEMO_LINES = [
    "core-sw01#show logging",
    "Syslog logging: enabled (0 messages dropped, 2 flushes)",
    "Log Buffer (65536 bytes):",
    "Dec 14 08:41:02: %LINK-3-UPDOWN: Interface GigabitEthernet1/0/3, changed state to down",
    "Dec 14 08:41:03: %LINEPROTO-5-UPDOWN: Line protocol on Interface GigabitEthernet1/0/3, changed state to down",
    "Dec 14 08:52:17: %SYS-5-CONFIG_I: Configured from console by admin on vty0",
    "Dec 14 09:02:44: %LINK-3-UPDOWN: Interface GigabitEthernet1/0/7, changed state to up",
    "Dec 14 09:02:45: %LINEPROTO-5-UPDOWN: Line protocol on Interface GigabitEthernet1/0/7, changed state to up",
    "Dec 14 09:05:11: %LINK-3-UPDOWN: Interface GigabitEthernet1/0/3, changed state to up",
    "Dec 14 09:05:12: %LINEPROTO-5-UPDOWN: Line protocol on Interface GigabitEthernet1/0/3, changed state to up",
    "Dec 14 09:07:30: %LINK-3-UPDOWN: Interface GigabitEthernet1/0/3, changed state to down",
    "Dec 14 09:07:31: %LINEPROTO-5-UPDOWN: Line protocol on Interface GigabitEthernet1/0/3, changed state to down",
]


def memo_toolbar(s, x, y, w, query="", count="", markdown=False, preview=False):
    s.rect(x, y, w, 32, fill=BACK)
    textbox(s, x + 6, y + 4, 220, value=query, placeholder="絞り込む語を入れて Enter", size=12)
    bx = x + 232
    bx += checkbox(s, bx, y + 9, "一致した行だけ", checked=True) + 14
    bx += button(s, bx, y + 4, "編集する") + 8
    if count:
        s.text(bx, y + 21, count, size=12, fill=SUB)
        bx += tw(count, 12) + 14
    bx += checkbox(s, bx, y + 9, "Markdown", checked=markdown) + 18
    if markdown:
        checkbox(s, bx, y + 9, "プレビュー", checked=preview)


STAGE = [("#D99E00", "#FFE066"), ("#1E9FD6", "#9CE3FF"), ("#E0508A", "#FFB8D4")]


def chip(s, x, y, label, color, exclude=False, regex=False, case=False):
    lw = tw(label, 12) * 1.08 + 2
    w = 6 + 10 + 4 + lw + 6 + 3 * 28 + 24
    s.rect(x, y, w, 26, fill=PANEL)
    s.rect(x + 1, y + 1, w - 2, 24, stroke=color, sw=2)
    s.rect(x + 7, y + 8, 10, 10, fill=color)
    s.text(x + 21, y + 17.5, label, size=12, fill=(SUB if exclude else TEXT), deco=("line-through" if exclude else None))
    tx = x + 21 + lw + 6
    for t, on in (("除外", exclude), (".*", regex), ("Aa", case)):
        bw = max(26, tw(t, 11) + 8)
        s.rect(tx, y + 3, bw, 20, fill=("#CCE4F7" if on else PANEL), stroke=("#0078D4" if on else "#BFC5CC"))
        s.text(tx + bw / 2, y + 17, t, size=11, anchor="middle")
        tx += bw + 1
    s.text(tx + 11, y + 18, "×", size=13, fill=SUB, anchor="middle")
    return tx + 22 - x


def fig_memo():
    s = Svg(1120, 640, "メモのタブ(多段の絞り込み)",
            "装置の出力を貼ったメモを、3 段で絞り込んだ画面。1 段目 GigabitEthernet1/0/3、2 段目 changed state、3 段目 LINEPROTO を除外。"
            "段ごとの色で一致したところを塗り、右のミニマップにも同じ色で出す。")
    X, Y = 20, 20
    cx, cy, cw, ch = window(s, X, Y, 1080, 592, "ttmux")
    toolbar(s, cx, cy, cw, ["トリガー", "ランチャー", "マクロから開く…", "＋ 空のタブ", "＋ メモ", "登録 ▾", "|",
                            "並べ方: メイン+サブ ▾", "番号", "探す", "一時最大化", "|", "view ▾"], right=["設定", "ロック ▾"])
    tabbar(s, cx, cy + 26, cw, [("メイン", ACCENT, True and False, False), ("検証環境", GROUP["本社"], False, False),
                                ("メモ", NEUTRAL, True, False)])
    top = cy + 58
    bottom = cy + ch - 22
    memo_toolbar(s, cx, top, cw, count="3 / 12 行")
    s.note(cx + cw - 30, top + 16, 1)
    # 段のチップ
    s.rect(cx, top + 32, cw, 32, fill=BACK)
    chx = cx + 6
    chx += chip(s, chx, top + 35, "GigabitEthernet1/0/3", STAGE[0][0]) + 6
    chx += chip(s, chx, top + 35, "changed state", STAGE[1][0]) + 6
    chip(s, chx, top + 35, "LINEPROTO", STAGE[2][0], exclude=True)
    s.note(cx + cw - 30, top + 48, 2)
    s.text(cx + 6, top + 80, "絞り込み中は読み取り専用です。書き直すときは「編集する」。", size=12, fill=SUB)
    body = top + 88
    # 行番号、本文、ミニマップ
    s.rect(cx, body, cw, bottom - body, fill="#FFFFFF")
    s.rect(cx, body, 44, bottom - body, fill="#F6F7F9")
    shown = [3, 8, 10]
    fs = 13
    ly = body + 20
    for n in shown:
        line = MEMO_LINES[n]
        s.text(cx + 36, ly, str(n + 1), size=fs, fill="#9AA0A6", anchor="end", font=MEMO_FONT)
        # 一致したところを段の色で塗る(文字の幅は 0.5em で数える)
        for st, word in ((0, "GigabitEthernet1/0/3"), (1, "changed state")):
            i = line.find(word)
            if i >= 0:
                s.rect(cx + 52 + i * fs * 0.5, ly - fs + 1, len(word) * fs * 0.5, fs + 4, fill=STAGE[st][1])
        s.grid_text(cx + 52, ly, line, fs, MEMO_FONT)
        ly += 22
    s.note(cx + 52 + 92 * fs * 0.5 + 24, body + 15, 3)
    # ミニマップ(MiniMap.cs: 幅 72。全部の行を縮めて並べ、通った段の数だけ横に伸びる。全部通った行は濃い色)
    mx = cx + cw - 72
    s.rect(mx, body, 72, bottom - body, fill="#FFFFFF")
    s.line(mx, body, mx, bottom)
    passed = [0, 0, 0, 2, 2, 0, 0, 0, 3, 2, 3, 2]  # 行ごとに通った段の数(3 段目は除外なので LINEPROTO の行は 2 で止まる)
    for i, p_ in enumerate(passed):
        if not p_:
            continue
        y = body + 8 + i * 7
        if p_ == 3:
            s.rect(mx + 4, y, 64, 3, fill="#1F2328")
        else:
            s.rect(mx + 4, y, 64 * p_ / 3, 3, fill=STAGE[p_ - 1][0], opacity=0.67)
    s.rect(mx + 1, body + 1, 70, 98, fill=ACCENT, opacity=0.16)
    s.rect(mx + 1.5, body + 1.5, 69, 97, stroke=ACCENT)
    s.note(mx - 16, body + 50, 4)
    statusbar(s, cx, bottom, cw, [("トリガー: Ctrl+G を 500ms 以内に 2 回", TEXT, None),
                                   ("メモに貼って、上の欄に語を入れて Enter で絞り込めます。内容は自動で保存します。", SUB, None)])
    s.save("05-memo.svg")


MD_SRC = [
    "# 障害メモ 2026-12-14",
    "",
    "## 起きたこと",
    "- 08:41 core-sw01 の **Gi1/0/3** が down",
    "- 09:05 いったん up、09:07 また down",
    "",
    "## 見たもの",
    "```",
    "show interfaces Gi1/0/3 counters errors",
    "```",
    "",
    "## 次にやること",
    "1. ケーブルを差し直す",
    "2. 対向の web01-prod 側の NIC を確認",
]


def fig_markdown():
    s = Svg(1120, 600, "メモの Markdown モード",
            "メモの上の「Markdown」に印を付けると、左で書いた Markdown が右に整形したプレビューとして並ぶ。")
    X, Y = 20, 20
    cx, cy, cw, ch = window(s, X, Y, 1080, 552, "ttmux")
    toolbar(s, cx, cy, cw, ["トリガー", "ランチャー", "マクロから開く…", "＋ 空のタブ", "＋ メモ", "登録 ▾", "|",
                            "並べ方: メイン+サブ ▾", "番号", "探す", "一時最大化", "|", "view ▾"], right=["設定", "ロック ▾"])
    tabbar(s, cx, cy + 26, cw, [("メイン", ACCENT, False, False), ("障害メモ", NEUTRAL, True, False)])
    top = cy + 58
    bottom = cy + ch - 22
    memo_toolbar(s, cx, top, cw, count="14 行", markdown=True, preview=True)
    body = top + 34
    half = (cw - 5) // 2
    s.rect(cx, body, half, bottom - body, fill="#fff")
    s.rect(cx, body, 36, bottom - body, fill="#F6F7F9")
    ly = body + 20
    for i, t in enumerate(MD_SRC, 1):
        s.text(cx + 28, ly, str(i), size=13, fill="#9AA0A6", anchor="end", font=MEMO_FONT)
        s.text(cx + 44, ly, t, size=13, font=MEMO_FONT)
        ly += 21
    s.rect(cx + half - 72, body, 72, bottom - body, fill="#fff")
    s.line(cx + half - 72, body, cx + half - 72, bottom)
    s.rect(cx + half - 71, body + 1, 70, 120, fill=ACCENT, opacity=0.16)
    s.rect(cx + half, body, 5, bottom - body, fill=LINE)
    px = cx + half + 5
    pw = cw - half - 5
    s.rect(px, body, pw, bottom - body, fill="#fff")
    tx = px + 24
    y = body + 40
    s.text(tx, y, "障害メモ 2026-12-14", size=24, weight="bold")
    s.line(tx, y + 10, px + pw - 24, y + 10, stroke="#E1E4E8")
    y += 44
    s.text(tx, y, "起きたこと", size=18, weight="bold")
    y += 28
    s.spans(tx, y, [("•  08:41 core-sw01 の ", TEXT, False), ("Gi1/0/3", TEXT, True), (" が down", TEXT, False)], size=13.5, mono=False)
    y += 22
    s.text(tx, y, "•  09:05 いったん up、09:07 また down", size=13.5)
    y += 38
    s.text(tx, y, "見たもの", size=18, weight="bold")
    y += 14
    s.rect(tx, y, pw - 48, 34, fill="#F6F8FA", rx=4)
    s.text(tx + 12, y + 22, "show interfaces Gi1/0/3 counters errors", size=12.5, mono=True)
    y += 66
    s.text(tx, y, "次にやること", size=18, weight="bold")
    y += 28
    s.text(tx, y, "1.  ケーブルを差し直す", size=13.5)
    y += 22
    s.text(tx, y, "2.  対向の web01-prod 側の NIC を確認", size=13.5)
    statusbar(s, cx, bottom, cw, [("トリガー: Ctrl+G を 500ms 以内に 2 回", TEXT, None),
                                   ("メモは保存してあります: …\\ttmux\\memos\\障害メモ.md", SUB, None)])
    s.save("06-memo-markdown.svg")


TTL = [
    [("; web01-prod へ ssh でつなぐ", "#3C8A3C", False)],
    [("hostname", "#005280", False), (" = ", "#555B63", False), ("'web01-prod.example.local'", "#A31515", False)],
    [("username", "#005280", False), (" = ", "#555B63", False), ("'admin'", "#A31515", False)],
    [],
    [("msg", "#005280", False), (" = ", "#555B63", False), ("hostname", "#005280", False)],
    [("strconcat", "#7A3E9D", True), (" msg ", None, False), ("':22 /ssh /2 /auth=publickey /user='", "#A31515", False)],
    [("strconcat", "#7A3E9D", True), (" msg username", None, False)],
    [("connect", "#7A3E9D", True), (" msg", None, False)],
    [],
    [("wait", "#7A3E9D", True), (" ", None, False), ("'$ '", "#A31515", False)],
    [("if", "#0033CC", True), (" result ", None, False), ("=", "#555B63", False), (" 0 ", None, False), ("then", "#0033CC", True)],
    [("    messagebox", "#7A3E9D", True), (" ", None, False), ("'プロンプトが出ません'", "#A31515", False), (" ", None, False),
     ("'web01-prod'", "#A31515", False)],
    [("    end", "#7A3E9D", True)],
    [("endif", "#0033CC", True)],
    [("sendln", "#7A3E9D", True), (" ", None, False), ("'cd /var/log/nginx'", "#A31515", False)],
    [(":done", "#C03030", True)],
]


def fig_viewer():
    s = Svg(860, 560, "マクロビューワー",
            "マクロ(.ttl)を色分けして見せる画面。ファイルが書き換わると自動で読み直す。上にエディタで開く・マクロのヘルプのボタン。")
    x, y, w, h = window(s, 20, 20, 820, 512, "web01.ttl - マクロビューワー")
    s.rect(x, y, w, 34, fill=BACK)
    bx = x + 6
    bx += button(s, bx, y + 5, "エディタで開く") + 6
    bx += button(s, bx, y + 5, "マクロのヘルプ") + 12
    s.text(bx, y + 22, "C:\\ttmux\\macros\\web01.ttl", size=12, fill=SUB)
    s.text(x + w - 10, y + 22, "16 行  09:14:02 に読み込み", size=12, fill=SUB, anchor="end")
    s.rect(x, y + 34, w, h - 34, fill="#fff")
    ly = y + 58
    for i, ln in enumerate(TTL, 1):
        s.text(x + 30, ly, str(i), size=13, fill="#A8ADB3", anchor="end", font=MEMO_FONT)
        if ln:
            s.spans(x + 44, ly, [(t, c or TEXT, b) for t, c, b in ln], size=13, font=MEMO_FONT)
        ly += 21
    s.save("07-macro-viewer.svg")


def fig_colors():
    s = Svg(500, 500, "ペインの色のパネル",
            "ペインの文字色と背景色を変える画面。上に見本、色見本とマイ配色、赤・緑・青のスライダー(16 段)。"
            "選んだ色はその場でペインに反映され、画面の外をクリックするか Esc で決まる。")
    x, y, w, h = window(s, 40, 20, 420, 450, "色: web01-prod", tool=True)
    p = 12
    px, pw = x + p, w - p * 2
    # 見本
    s.rect(px, y + p, pw, 64, fill=ENV["本番"])
    s.text(px + 8, y + p + 20, "user@web01:~$ ls -l", size=13, fill="#fff", mono=True)
    s.text(px + 8, y + p + 38, "drwxr-xr-x 2 user user 4096 logs", size=13, fill="#fff", mono=True)
    s.text(px + pw - 6, y + p + 58, "文字 #FFFFFF  背景 #3A1010", size=10.5, fill="#fff", anchor="end")
    yy = y + p + 64 + 22
    s.text(px, yy, "色見本", size=12, fill=SUB)
    yy += 8
    presets = [("#FFFFFF", "#3A1010"), ("#FFFFFF", "#3A2E10"), ("#FFFFFF", "#102A3A"),
               ("#FFFFFF", "#000000"), ("#C0C0C0", "#000000"), ("#000000", "#FFFFFF"), ("#00FF00", "#000000"),
               ("#FFFFFF", "#103A20"), ("#FFFFFF", "#2A1040"), ("#F0F0F0", "#202020"),
               ("#E0E0E0", "#102040"), ("#202020", "#F0E8D0")]
    sx, sy = px, yy
    for i, (fg, bg) in enumerate(presets):
        if sx + 42 > px + pw:
            sx = px
            sy += 30
        s.rect(sx, sy, 42, 26, fill=bg)
        s.text(sx + 21, sy + 17.5, "Aa", size=12, fill=fg, anchor="middle", mono=True)
        cur = i == 0
        s.rect(sx + (1 if cur else 0.5), sy + (1 if cur else 0.5), 42 - (2 if cur else 1), 26 - (2 if cur else 1),
               stroke=(PREFIX if cur else LINE), sw=(2 if cur else 1))
        sx += 46
    yy = sy + 30 + 22
    s.text(px, yy, "マイ配色(右クリックで消す)", size=12, fill=SUB)
    yy += 8
    for i, (fg, bg) in enumerate((("#FFE8A3", "#1B2433"), ("#D7F5E3", "#0F2A1E"))):
        s.rect(px + i * 46, yy, 42, 26, fill=bg)
        s.text(px + i * 46 + 21, yy + 17.5, "Aa", size=12, fill=fg, anchor="middle", mono=True)
        s.rect(px + i * 46 + 0.5, yy + 0.5, 41, 25, stroke=LINE)
    yy += 26 + 14
    s.text(px, yy + 12, "変える色:", size=12)
    rx = px + 62
    rx += checkbox(s, rx, yy + 1, "文字", checked=False, radio=True) + 10
    rx += checkbox(s, rx, yy + 1, "背景", checked=True, radio=True) + 10
    rx += button(s, rx, yy - 4, "入れ替え") + 6
    button(s, rx, yy - 4, "直接選ぶ…")
    yy += 30
    vals = (("赤", 3.6, "3A"), ("緑", 1, "10"), ("青", 1, "10"))
    for name, v, hx in vals:
        s.text(px, yy + 19, name, size=12)
        tx0, tx1 = px + 24, px + pw - 50
        s.rect(tx0, yy + 13, tx1 - tx0, 4, fill="#C9CED4", rx=2)
        kx = tx0 + (tx1 - tx0) * v / 16
        s.rect(tx0, yy + 13, kx - tx0, 4, fill="#0078D4", rx=2)
        for t in range(17):
            tx = tx0 + (tx1 - tx0) * t / 16
            s.line(tx, yy + 23, tx, yy + 27, stroke="#9AA0A6")
        s.rect(kx - 4, yy + 5, 8, 20, fill="#0078D4", rx=4)
        s.text(px + pw - 40, yy + 20, f"{int(hx, 16):3d}", size=11.5, fill=SUB, mono=True)
        yy += 32
    yy += 4
    bx = px
    for label in ("マイ配色に保存", "開いたときの色に戻す", "Tera Term の色設定…"):
        bx += button(s, bx, yy, label, size=11.5) + 6
    yy += 24 + 20
    s.text(px, yy, "この画面の外をクリックするか Esc で確定します。", size=12, fill=SUB)
    s.save("08-colors.svg")


def form_row(s, x, y, label, lw=150):
    s.text(x, y + 16, label, size=12)
    return x + lw


def fig_register():
    s = Svg(1120, 480, "ホストの登録とグループ",
            "左は「ホストを登録」の画面。種類、マクロのファイル、名前、グループ › サブグループ、タグ、環境を入れて登録する。"
            "右は「グループを作る」の画面。名前、色、サブグループを決める。")
    x, y, w, h = window(s, 20, 20, 600, 430, "ホストを登録", tool=True)
    px = x + 16
    yy = y + 16
    fx = form_row(s, px, yy, "種類")
    checkbox(s, fx, yy + 3, "ホスト(ssh などへ接続するマクロ)", radio=True, checked=True)
    checkbox(s, fx, yy + 25, "マクロ(つないだあとの操作を自動化する)", radio=True, checked=False)
    yy += 52
    fx = form_row(s, px, yy, "マクロのファイル")
    textbox(s, fx, yy, 330, value="web01.ttl")
    button(s, fx + 336, yy, "参照…")
    yy += 32
    checkbox(s, fx, yy + 4, "マクロを使わず、ホスト名でつなぐ", checked=False)
    yy += 30
    fx = form_row(s, px, yy, "名前")
    textbox(s, fx, yy, 240, value="web01-prod", focus=True)
    yy += 32
    fx = form_row(s, px, yy, "グループ › サブグループ")
    combo(s, fx, yy, 160, "本社")
    chevron(s, fx + 171, yy + 12, "right", size=3.5)
    combo(s, fx + 182, yy, 160, "Web")
    yy += 32
    fx = form_row(s, px, yy, "タグ")
    textbox(s, fx, yy, 330, value="nginx")
    yy += 32
    fx = form_row(s, px, yy, "環境(Tera Term の色)")
    combo(s, fx, yy, 160, "本番")
    s.rect(fx + 168, yy + 4, 16, 16, fill=ENV["本番"], stroke=LINE)
    yy += 38
    s.text(px, yy + 12, "グループは一覧から選ぶか、新しい名前を打てばその場で作ります(サブグループは空でもかまいません)。", size=11.5, fill=SUB)
    s.text(px, yy + 30, "マクロのフォルダーの中のファイルは、フォルダーからの位置で覚えます。", size=11.5, fill=SUB)
    by = y + h - 40
    button(s, x + w - 16 - 76 - 8 - 76, by, "登録", w=76, primary=True)
    button(s, x + w - 16 - 76, by, "やめる", w=76)

    x, y, w, h = window(s, 660, 60, 440, 330, "グループを作る", tool=True)
    px = x + 16
    yy = y + 16
    fx = form_row(s, px, yy, "名前", lw=90)
    textbox(s, fx, yy, 240, value="本社")
    yy += 34
    fx = form_row(s, px, yy, "色", lw=90)
    s.rect(fx, yy, 48, 24, fill=GROUP["本社"], stroke=LINE)
    button(s, fx + 56, yy, "色…")
    yy += 34
    fx = form_row(s, px, yy, "サブグループ", lw=90)
    s.rect(fx, yy, 200, 96, fill="#fff", stroke="#BFC5CC")
    s.rect(fx + 1, yy + 1, 198, 22, fill="#CCE4F7")
    s.text(fx + 6, yy + 17, "Web", size=12)
    s.text(fx + 6, yy + 39, "DB", size=12)
    bx = fx + 208
    for i, label in enumerate(("追加…", "名前を変える…", "外す")):
        button(s, bx, yy + i * 30, label)
    yy += 108
    s.text(px, yy + 12, "サブグループを外すと、そこにいたホストとマクロは", size=11.5, fill=SUB)
    s.text(px, yy + 30, "グループの直下へ移ります。", size=11.5, fill=SUB)
    by = y + h - 40
    button(s, x + w - 16 - 76 - 8 - 76, by, "作る", w=76, primary=True)
    button(s, x + w - 16 - 76, by, "やめる", w=76)
    s.save("09-register.svg")


def fig_settings():
    s = Svg(1120, 700, "設定とキーの一覧",
            "左は「設定」の画面。Tera Term の場所、マクロのフォルダー、トリガーキー、選択中のペインの色と枠の太さ、view との通信、メモの文字などを決める。"
            "右は「キーの一覧と変更」の画面。トリガーのあとに押すキーを操作ごとに変えられる。")
    x, y, w, h = window(s, 20, 20, 640, 650, "設定", tool=True)
    px = x + 16
    yy = y + 14
    lw = 180
    rows = [
        ("Tera Term の場所", "C:\\Program Files (x86)\\teraterm5\\ttermpro.exe", True),
        ("Tera Term の設定ファイル", "", True),
        ("マクロのフォルダー", "C:\\ttmux\\macros", True),
        ("マクロ編集に使うエディタ", "notepad.exe", True),
    ]
    for label, value, browse in rows:
        fx = form_row(s, px, yy, label, lw)
        textbox(s, fx, yy, 340, value=value, placeholder=("空なら自動で探す" if not value else ""), size=11.5)
        if browse:
            button(s, fx + 346, yy, "参照…", size=11.5)
        yy += 32
    fx = form_row(s, px, yy, "トリガーキー(2 回押し)", lw)
    combo(s, fx, yy, 110, "Ctrl+G")
    yy += 32
    fx = form_row(s, px, yy, "2 回押しの間隔(ミリ秒)", lw)
    combo(s, fx, yy, 110, "500")
    yy += 32
    fx = form_row(s, px, yy, "トリガーのあとのキー", lw)
    bw = button(s, fx, yy, "キーの一覧と変更…")
    s.text(fx + bw + 8, yy + 16, "1 個の操作を既定から変えています", size=12, fill=SUB)
    yy += 32
    fx = form_row(s, px, yy, "メニューバー", lw)
    checkbox(s, fx, yy + 4, "ペインの中に Tera Term のメニューバーを出す")
    yy += 30
    fx = form_row(s, px, yy + 6, "選択中のペイン", lw)
    s.rect(fx, yy, 64, 36, fill=ACTIVE)
    s.rect(fx + 4, yy + 10, 56, 22, fill="#000")
    s.text(fx + 4, yy + 9, "▶ #1", size=8.5, fill="#fff")
    bx = fx + 70
    bx += button(s, bx, yy + 6, "色…") + 6
    s.text(bx + 2, yy + 22, "枠の太さ", size=12)
    bx += 56
    combo(s, bx, yy + 6, 50, "4")
    button(s, bx + 58, yy + 6, "既定に戻す")
    yy += 46
    fx = form_row(s, px, yy, "view との通信", lw)
    checkbox(s, fx, yy + 3, "自動(127.0.0.1 の空いているポート)", radio=True, checked=True)
    yy += 24
    cx_ = checkbox(s, fx, yy + 5, "IP とポートを指定する", radio=True, checked=False)
    s.text(fx + cx_ + 8, yy + 17, "IP", size=12, fill="#A0A4A8")
    textbox(s, fx + cx_ + 26, yy, 110, value="", size=11.5)
    s.text(fx + cx_ + 144, yy + 17, "ポート", size=12, fill="#A0A4A8")
    textbox(s, fx + cx_ + 184, yy, 60, value="", size=11.5)
    yy += 36
    fx = form_row(s, px, yy + 6, "メモとビューワーの文字", lw)
    s.rect(fx, yy, 110, 36, fill="#FFFFFF", stroke=LINE)
    s.text(fx + 55, yy + 23, "Aa あア 123", size=12, anchor="middle", mono=True)
    s.text(fx + 118, yy + 14, "自動(BIZ UDGothic)  10 pt", size=11.5)
    bx = fx + 118
    bx += button(s, bx, yy + 18, "フォント…", size=11, h=20) + 4
    bx += button(s, bx, yy + 18, "自動に戻す", size=11, h=20) + 4
    button(s, bx, yy + 18, "色…", size=11, h=20)
    yy += 46
    fx = form_row(s, px, yy, "メモ", lw)
    checkbox(s, fx, yy + 2, "メモの左に行番号を出す")
    checkbox(s, fx, yy + 24, "メモを右端で折り返す(折り返さないときは Shift + ホイール…)", checked=False, size=11.5)
    yy += 54
    for i, t in enumerate(("トリガーキーを 1 回だけ押したときは、ふつうに端末へ届きます。", "既定のエディタはメモ帳です。",
                           "色を付けるときは、Tera Term の設定ファイルを写して色だけ変えたものを使います(元のファイルは変えません)。")):
        s.text(px, yy + 12 + i * 18, t, size=11, fill=SUB)
    by = y + h - 40
    button(s, x + w - 16 - 76 - 8 - 76, by, "保存", w=76, primary=True)
    button(s, x + w - 16 - 76, by, "やめる", w=76)

    # キーの一覧
    x, y, w, h = window(s, 680, 60, 420, 620, "トリガーのあとのキー", tool=True)
    px = x + 12
    s.text(px, y + 22, "Ctrl+G を 2 回押したあとに押すキーです。太字は既定から変えたものです。", size=11, fill=SUB)
    s.text(px, y + 40, "行をダブルクリックするか「キーを変える…」を押して、割り当てたいキーを押してください。", size=11, fill=SUB)
    ly = y + 52
    lw_ = w - 24
    s.rect(px, ly, lw_, 418, fill="#fff", stroke="#BFC5CC")
    s.rect(px + 1, ly + 1, lw_ - 2, 22, fill="#FAFAFA")
    s.line(px + 1, ly + 23, px + lw_ - 1, ly + 23, stroke="#E1E4E8")
    s.text(px + 8, ly + 16, "操作", size=12)
    s.text(px + 250, ly + 16, "キー", size=12)
    s.line(px + 244, ly + 4, px + 244, ly + 20, stroke="#E1E4E8")
    keys = [
        ("左のペインへ移る", "←"), ("右のペインへ移る", "→"), ("上のペインへ移る", "↑"), ("下のペインへ移る", "↓"),
        ("左のペインと入れ替える", "Shift+←"), ("右のペインと入れ替える", "Shift+→"), ("ペインを大きくする / 戻す", "Z"),
        ("並べ方を切り替える", "Space"), ("ランチャーを開く", "F"), ("マクロのビューワーを開く", "V"), ("マクロを編集する", "E"),
        ("ペインの番号を出す", "Q"), ("ウィンドウを探す", "W"), ("メモのタブを作る", "M  /  J"), ("空のタブを作る", "C"),
        ("別ウィンドウへ切り離す / 戻す", "D"), ("色を変える", "K"),
    ]
    ry = ly + 24
    for i, (a, k) in enumerate(keys):
        sel = i == 13
        if sel:
            s.rect(px + 1, ry, lw_ - 2, 22, fill="#CCE4F7")
        s.text(px + 8, ry + 15, a, size=12, weight=("bold" if sel else None))
        s.text(px + 250, ry + 15, k, size=12, weight=("bold" if sel else None))
        ry += 23
    by = ly + 428
    bx = px
    for label in ("キーを変える…", "キーを足す…", "キーを外す"):
        bx += button(s, bx, by, label, size=11.5) + 5
    bx = px
    for label in ("既定に戻す", "すべて既定に戻す"):
        bx += button(s, bx, by + 30, label, size=11.5) + 5
    button(s, x + w - 12 - 76 - 8 - 76, y + h - 38, "決める", w=76, primary=True)
    button(s, x + w - 12 - 76, y + h - 38, "やめる", w=76)
    s.save("10-settings.svg")


def fig_lock():
    s = Svg(1000, 600, "起動時のロック",
            "ロック中の画面。登録したホストとマクロの一覧、タブ、ペインを隠し、中央にマスターパスワードの欄と Windows Hello のボタンを出す。")
    cx, cy, cw, ch = window(s, 20, 20, 960, 552, "ttmux(ロック中)")
    s.rect(cx, cy, cw, ch, fill=BACK)
    px = cx + cw / 2 - 215
    py = cy + ch / 2 - 110
    s.text(px, py, "ttmux はロックされています", size=19, weight="bold")
    s.text(px, py + 30, "登録したホストとマクロを開くには、ロックを開いてください。", size=12, fill=SUB)
    s.text(px, py + 66, "マスターパスワード", size=12)
    textbox(s, px, py + 74, 260, value="●●●●●●●●●●", focus=True)
    button(s, px + 266, py + 74, "開く")
    button(s, px, py + 112, "Windows Hello で開く")
    s.save("11-lock.svg")


def view_pane(s, x, y, w, h, name, tab, lines, bg, input_ok=False, vt=False):
    """ViewWindow/ViewCanvas.cs の描き方。"""
    s.rect(x, y, w, 24, fill="#23272E")
    title = f"{name}    {tab}" + ("    ・ログから文字で表示" if vt else "")
    s.text(x + 8, y + 16, title, size=12, fill="#E6E8EB")
    if input_ok:
        s.text(x + w - 8, y + 16, "操作できます(クリックして打つ)", size=11.5, fill="#2EB872", anchor="end")
    terminal(s, x, y + 24, w, h - 24, lines, bg=bg, scrollbar=False)
    if input_ok:
        s.frame(x, y, w, h, "#2EB872", 2)
    else:
        s.rect(x + 0.5, y + 0.5, w - 1, h - 1, stroke="#333941")


def fig_view():
    s = Svg(1120, 640, "view ウィンドウ",
            "本体から送ったペインを別のウィンドウに映す画面(ttmux.exe --view)。上の帯に、入力を許したペインがあることを出す。"
            "入力を許したペインは緑の枠と「操作できます」。ログを取っているペインは文字で表示する。")
    x, y, w, h = window(s, 20, 20, 1080, 592, "ttmux view: 127.0.0.1:51234", dark=True)
    s.rect(x, y, w, 26, fill=SYS)
    s.text(x + 12, y + 17, "並べ方: 自動", size=12)
    caret(s, x + 92, y + 13)
    s.text(x + 108, y + 17, "つなぎ直す", size=12, fill="#A0A4A8")
    s.rect(x, y + 26, w, 24, fill="#123A26")
    s.text(x + 10, y + 43, "緑の枠のペインは本体が操作を許しています。クリックしてから打つと、そのペインにキーが届きます。それ以外は見るだけです。",
           size=12, fill="#C8F0D8")
    top = y + 50
    bottom = y + h - 22
    s.rect(x, top, w, bottom - top, fill="#15181C")
    g = 8
    pw = (w - g * 3) // 2
    view_pane(s, x + g, top + g, pw, bottom - top - g * 2, "web01-prod", "メイン", W1, ENV["本番"], vt=True)
    rh = (bottom - top - g * 3) // 2
    view_pane(s, x + g * 2 + pw, top + g, pw, rh, "db01-prod", "メイン", DB1, ENV["本番"])
    view_pane(s, x + g * 2 + pw, top + g * 2 + rh, pw, rh, "web01-stg", "検証環境", STG, ENV["検証"], input_ok=True)
    statusbar(s, x, bottom, w, [("つながっています", TEXT, None), ("表示 3 枚", TEXT, None),
                                 ("受信 18.4 KB/秒(計 2.1 MB)", TEXT, None), ("接続先 127.0.0.1:51234", TEXT, None)])
    s.save("12-view.svg")


def main():
    fig_main()
    fig_pane_menu()
    fig_floating()
    fig_launcher()
    fig_memo()
    fig_markdown()
    fig_viewer()
    fig_colors()
    fig_register()
    fig_settings()
    fig_lock()
    fig_view()


if __name__ == "__main__":
    main()
