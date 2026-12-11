# ttmux
Tera Term のウィンドウを束ねて並べる、Windows 向けのウィンドウマネージャー

## 名前の由来

ttmux は Tera Term + mux です。
mux は multiplexer(多重化装置)の略で、tmux(terminal multiplexer)へのリスペクトを込めています。
いくつもの Tera Term を 1 つの枠に束ねて並べる道具なので、「Tera Term の多重化」という意味でこの名前にしました。
読みは「ティーティーマックス」です。

## いまの状態

作っている途中です。機能ごとの予定は [issue](https://github.com/shimesaba-type0/ttmux/issues) にあります。

## 動かし方

1. [Actions](https://github.com/shimesaba-type0/ttmux/actions/workflows/build.yml) の最新の成功した実行を開き、成果物 `ttmux-win-x64` をダウンロードする
2. 展開した `ttmux.exe` を起動する(.NET を別に入れる必要はありません)
3. 「設定」で Tera Term(`ttermpro.exe`)の場所と、マクロ(.ttl)のフォルダーを指定する

設定は `%APPDATA%\ttmux\settings.json` に保存されます。

## 構成

| 場所 | 中身 |
| --- | --- |
| `src/Ttmux` | 本体(C# / .NET 8 / WinForms)。Tera Term のウィンドウを自分の枠に埋め込んで並べる |
| `src/Ttmux.Core` | 画面に依存しない処理(設定、トリガー判定、レイアウト計算、絞り込みなど) |
| `tests/Ttmux.Core.Tests` | `Ttmux.Core` のテスト(xUnit) |

ビルドとテストは GitHub Actions(windows-latest)で行います。
