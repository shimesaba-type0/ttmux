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

1. [リリース](https://github.com/shimesaba-type0/ttmux/releases) から `ttmux-<バージョン>-win-x64.zip`(例: `ttmux-0.1.0-win-x64.zip`)をダウンロードして展開する。リリースがまだ無いときや最新の main を試すときは、[Actions](https://github.com/shimesaba-type0/ttmux/actions/workflows/build.yml) の最新の成功した実行を開き、成果物 `ttmux-<バージョン>-win-x64` をダウンロードする
2. 展開した `ttmux.exe` を起動する(.NET を別に入れる必要はありません)
3. 「設定」で Tera Term(`ttermpro.exe`)の場所と、マクロ(.ttl)のフォルダーを指定する

設定は `%APPDATA%\ttmux\settings.json` に保存されます。

トリガー(既定は Ctrl+G を 2 回)のあとに押すキーは、「設定」の「キーの一覧と変更…」で全部変えられます。変えたい行を選んで、割り当てたいキーをそのまま押してください。ほかの操作で使っているキーなら、付け替えるか聞きます。

同じタブの中でペインを重ねて置きたいときは、ペインの右クリックの「浮かせる(重ねて置く)」か、トリガーのあと `o` を押します。浮かせたペインはタイルから外れ、見出しをドラッグすると動き、縁や角をドラッグすると大きさが変わります。クリックしたペインが前に出ます。重なり順はトリガーのあと `+` で前へ、`-` で後ろへ動かせます。もう一度 `o` を押すとタイルへ戻ります。

## ホスト一覧(hosts.json)

「ホスト一覧を編集」を押すと `%APPDATA%\ttmux\hosts.json` の見本ができ、エディタで開きます。保存すると左のホスト一覧にすぐ出ます。

```jsonc
{
  "groups": [
    { "name": "データセンター", "color": "#2F6FB8", "subs": ["Web", "DB"] }
  ],
  "environments": [
    { "name": "本番", "fg": "#FFFFFF", "bg": "#3A1010" }
  ],
  "hosts": [
    { "name": "web01-prod", "macro": "web01.ttl", "group": "データセンター", "sub": "Web", "env": "本番", "tags": ["nginx"] }
  ]
}
```

- `group` / `sub`: 2 段までのグループ。グループの色はペインの見出しの色になる
- `env`: 本番・検証・開発など。環境の文字色・背景色で Tera Term を開く(ホストに `fg` / `bg` を書けばそちらが優先)
- `tags`: ランチャーで `#タグ` と打つと絞り込める

色は、Tera Term の設定ファイル(TERATERM.INI)を写して色だけ変えたものを `/F` で渡しています。元の設定ファイルは書き換えません。

## ワークスペース(.wm)

左の一覧の「ワークスペース」を右クリックして「新しく作る…」を選ぶと、`%APPDATA%\ttmux\workspaces` に見本ができます。ダブルクリックで、書いた順にタブとペインを開きます。

```
tab    本番監視(朝)    # tab を書くたびに新しいタブ
mode   順番            # 順番(1 つずつ) / 一度に
layout メイン+サブ     # 横に並べる / 縦に積む / 田の字 / メイン+サブ
size   65 35           # 比率
open   web01-prod      # ホスト一覧の名前、またはマクロのフォルダーの .ttl の名前
macro  show-run-all.ttl
```

書き方の間違いや見つからない名前があるときは、何も開かずに行番号つきで知らせます。

## view ウィンドウ(作っている途中)

本体のペインを別のウィンドウに映して、セカンドモニターなどで横の人に見てもらうための機能です。本体と view は WebSocket でつなぎ、約束は [docs/ttmux-view-0.1.md](docs/ttmux-view-0.1.md) に公開しています。

- 本体は既定で `127.0.0.1` の空いているポートで待ちます。設定の「view との通信」で、IP とポートを自分で決めることもできます。
- `127.0.0.1` 以外を指定すると他の PC からもつなげるようになり、通信は暗号化されないので、設定画面で警告します。
- どちらの場合も、本体が起動のたびに作る合言葉が合わない相手は切ります。
- view ウィンドウは同じ `ttmux.exe` を `--view` で起動したものです。画面が 2 枚あれば、主でない画面に最大化して出ます。見るだけの画面で、キーやクリックは端末に届けません。並べ方(自動 / 横並び / 縦並び)は view の中だけで変えられます。
- `ttmux.exe --view` だけで起動すると、つなぎ先と合言葉を入れる画面が出ます(IP とポートを自分で決めているとき用)。

## 構成

| 場所 | 中身 |
| --- | --- |
| `src/Ttmux` | 本体(C# / .NET 8 / WinForms)。Tera Term のウィンドウを自分の枠に埋め込んで並べる |
| `src/Ttmux.Core` | 画面に依存しない処理(設定、トリガー判定、レイアウト計算、絞り込みなど) |
| `tests/Ttmux.Core.Tests` | `Ttmux.Core` のテスト(xUnit) |
| `docs/ttmux-view-0.1.md` | 本体と view ウィンドウの間の通信の約束(ttmux-view/0.1) |

ビルドとテストは GitHub Actions(windows-latest)で行います。

## リリースの作り方

`v0.1.0` のような `v` で始まるタグを main に付けて push すると、Actions がビルドとテストをして、`ttmux.exe`・LICENSE・README を入れた zip をリリースに添付します。`v0.2.0-beta.1` のように `-` の付くタグはプレリリースになります。zip の名前はタグから `v` を除いたバージョンで `ttmux-0.1.0-win-x64.zip` のようになります。Actions の成果物の名前は `Directory.Build.props` の `Version` から付くので、タグを付ける前にここも上げておくとそろいます。

```
git tag v0.1.0
git push origin v0.1.0
```

