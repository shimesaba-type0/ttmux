# ttmux-view/0.1

ttmux 本体と view ウィンドウの間の通信の約束です。
view は、本体のペインを別のウィンドウ(セカンドモニターなど)に映して、横にいる人が見るためのものです。
同じ約束で、ttmux 以外のプログラムを view として作ることもできます。

この版は 0.1 です。使いながら変えることがあります。変えるときは版を上げます。

## 全体の形

- 本体が待ち受け、view がつなぎに行きます。
- 通信は WebSocket(RFC 6455)です。パスは `/ttmux-view` です。
- 制御のメッセージは、テキストの WebSocket メッセージ 1 つに JSON を 1 つ入れます。
- 画面の絵や端末の出力は、バイナリの WebSocket メッセージで送ります(形は「バイナリのメッセージ」を見てください)。
- 流れは 3 つに分かれます。
  - 表示の流れ(本体 → view): ペインが増えた・消えた、ペインの画面、大きさや見出しの変化
  - 入力の流れ(view → 本体): view で打ったキー。本体がそのペインで許したときだけ届けます(既定は許さない)
  - 管理の流れ: あいさつ、生存確認、一時停止、取りこぼしたときの送り直し

## 待ち受けるアドレスとポート

- 既定では、本体は `127.0.0.1` で待ち、ポートは起動のたびに OS に空いている番号を選ばせます(ポート 0 で待ちます)。
  選ばれた番号と合言葉は、本体が view を起動するときに渡します。hosts への登録は要りません。
- 設定で、待ち受ける IP とポートを両方自分で決めることもできます。
  `127.0.0.1` 以外(`0.0.0.0` や LAN 側のアドレス)を指定すると、同じネットワークの他の PC からもつなげます。
  通信は暗号化されないので、設定画面で警告します。
- どちらの場合も合言葉は必須です。

## つなぎ始め

1. view は WebSocket で `ws://<アドレス>:<ポート>/ttmux-view` につなぎます。
   - `Origin` 見出しの付いたリクエストは断ります(403)。ブラウザーの中のページからつながれないようにするためです。
2. view は最初に `hello` を送ります。
3. 本体は版と合言葉を確かめ、表示の形式を 1 つ選んで `welcome` を返します。
   - 合わないときは `bye` を送って切ります。
   - 5 秒以内に `hello` が来ないときも切ります。
4. ここから先、本体は表示の流れを送り始めます。

```
view                                 本体
 | --- WebSocket Upgrade ----------> |
 | <-- 101 Switching Protocols ----- |
 | --- hello {proto, token, formats} |
 | <-- welcome {session, format} --- |
 | <-- pane.added ------------------ |
 | <-- pane.frame (バイナリ) ------- |
```

## 合言葉

- 本体が起動のたびに作る推測できない文字列です(32 バイトの乱数を URL で使える Base64 にしたもの)。
- view は `hello` の `token` に入れて送ります。
- 合わなければ本体は `bye {reason: "bad-token"}` を送って切ります。
- ログには合言葉を出しません。

## 表示の形式

view は `hello` の `formats` に、自分が描ける形式を並べます。本体は自分の優先順で、view も描けるものを 1 つ選び、`welcome` の `format` で知らせます。本体の優先順は `vt/1`、`capture/1` です。

`welcome` で `vt/1` を選んだ接続では、ペインごとに形式が違います。

- 文字の流れは Tera Term のログから作るので、`vt/1` で送るのはログを取っているペインだけです。ログを取っていないペインは `capture/1` の絵で送ります。
- そのため `vt/1` の view は `capture/1` も描けなければなりません(`formats` に両方を並べます)。
- `pane.added` の `format` が、そのペインの最初の形式です(無ければ `capture/1`)。
- あとからログを取り始めた・やめたときは、本体が `pane.format` で知らせます。

`capture/1` を選んだ接続には、すべてのペインを絵で送ります。

| 形式 | 中身 | 状態 |
|---|---|---|
| `capture/1` | ペインの画面を絵(PNG)で送る。`pane.frame` が届くたびに絵を差し替える | 最初に作る |
| `vt/1` | 端末の文字の流れ(エスケープシーケンスを含む)を送る。view が端末として描く。Tera Term がログを取っているペインだけ。ほかのペインは `capture/1` で送る | 作った |

## メッセージ

どのメッセージにも `type` があります。使わない項目は送りません。知らない項目は無視してください。知らない `type` も無視してください。

### 管理

| type | 向き | 項目 | 意味 |
|---|---|---|---|
| `hello` | view → 本体 | `proto`(`"ttmux-view/0.1"`)、`token`、`formats`、`client`(名前。任意) | 最初のあいさつ |
| `welcome` | 本体 → view | `proto`、`session`(接続の番号)、`format`(選んだ表示の形式)、`allowed`(入力を受け付けるペインがあるか。最初は `false`) | あいさつの返事 |
| `bye` | どちらも | `reason` | 切る前に送る |
| `ping` | どちらも | `time`(ミリ秒) | 生存確認 |
| `pong` | どちらも | `time`(`ping` の値をそのまま) | 生存確認の返事。本体は `ping` に自分で答えます |
| `view.paused` | 本体 → view | なし | 本体が送るのを止めた。view は最後の画面のまま止まっていることを表示する |
| `view.resumed` | 本体 → view | なし | 再開。本体は続けてすべてのペインの画面全体を送り直す |
| `view.spotlight` | 本体 → view | `pane`(無ければ元に戻す) | そのペインだけ大きく表示してほしい |
| `resync` | view → 本体 | `pane` | 取りこぼした、または画面が壊れた。本体はそのペインの画面全体を送り直す |

`bye` の `reason`:

| reason | 意味 |
|---|---|
| `bad-token` | 合言葉が合わない |
| `unsupported-protocol` | 版が合わない |
| `no-common-format` | 本体が送れて view が描ける形式がない |
| `protocol-error` | 約束どおりでないメッセージが来た(最初が `hello` でない、JSON として読めない、大きすぎる など) |
| `closing` | 本体が終了する |

### 表示(本体 → view)

`pane` はペインの番号です。本体が付け、接続の間は変わりません。

| type | 項目 | 意味 |
|---|---|---|
| `pane.added` | `pane`、`name`(ホスト名など)、`tab`(本体側のタブ名)、`color`(見出しの色 `#rrggbb`)、`width`、`height`、`format`(`vt/1` の接続だけ) | view に出すペインが増えた |
| `pane.format` | `pane`、`format` | そのペインの形式が変わった(`vt/1` の接続だけ)。`vt/1` になったときは続けて `pane.snapshot` が来る。`capture/1` に戻ったときは続けて `pane.frame` が来る |
| `pane.removed` | `pane` | view から外した |
| `pane.resize` | `pane`、`width`、`height` | 大きさが変わった |
| `pane.style` | `pane`、`name`、`tab`、`color`(変わったものだけ) | 見出しが変わった |
| `pane.frame` | `pane`、`seq`、`format`(`capture/1`)、`codec`(`png`)、`width`、`height` + 中身は絵 | ペインの画面(バイナリ) |
| `pane.output` | `pane`、`seq`、`format`(`vt/1`) + 中身は端末の出力(UTF-8) | 端末の文字の流れ(バイナリ) |
| `pane.snapshot` | `pane`、`seq`、`format`(`vt/1`)、`width`、`height`、`ambiguousWide`(幅があいまいな文字を 2 桁で数えるとき `true`。無ければ 1 桁) + 中身は画面全体を描くエスケープシーケンス(UTF-8) | 画面全体。view は画面を消して、この大きさで中身を描き直す(バイナリ) |

`pane.added` と `pane.resize` の `width` と `height` は、ペインのピクセルの大きさです(並べ方に使います)。`pane.frame` ではピクセル、`pane.snapshot` では端末の桁数と行数です。端末の桁数と行数が変わったときは、本体が `pane.snapshot` を送り直します。

`pane.snapshot` の中身は、画面を消した端末に流すと同じ画面になるエスケープシーケンスです。主画面と代替画面(全画面のエディターなど)、カーソルの位置、スクロールの範囲、色、行末で折り返すかどうか、題名を含みます。

### 入力

| type | 向き | 項目 | 意味 |
|---|---|---|---|
| `input.allowed` | 本体 → view | `pane`、`allowed` | そのペインへの入力を許す・許さないが変わった |
| `input` | view → 本体 | `pane`、`text`(打った文字)または `key`(`Enter`、`Up`、`Ctrl+C` など文字にならないキー) | view で打ったキー |

本体は、許していないペインへの `input` を捨てます。view も、許されていないペインではキーを送らないでください。

- 入力は既定で全部のペインで許していません。許す・許さないを決めるのは本体だけです。view がつながったときは、許しているペインの `input.allowed` も送ります。
- 本体は一時停止中の `input` も捨てます。`text` と `key` の両方がある、どちらもない `input` も捨てます。
- `text` には文字にならない制御文字を入れません(入っていれば本体が捨てます)。Enter などは `key` で送ってください。
- `key` に書ける名前: `Enter`、`Tab`、`Backspace`、`Escape`、`Up`、`Down`、`Left`、`Right`、`Home`、`End`、`PageUp`、`PageDown`、`Insert`、`Delete`、`F1`〜`F12`、`Ctrl+A`〜`Ctrl+Z`。大文字小文字は区別しません。これ以外の名前は本体が捨てます。

## 通し番号(seq)

- 表示のメッセージ(`pane.frame`、`pane.output`、`pane.snapshot`)には、ペインごとの通し番号 `seq` が付きます。1 から始まり、1 ずつ増えます。
- `pane.frame` は画面全体なので、番号が飛んでいてもそのまま描き、その番号から数え直します。もう見た番号のものは捨てます。
- `pane.snapshot` は番号を使いません。`seq` は、その画面に含まれている最後の `pane.output` の番号です(まだ無ければ 0)。view は `pane.snapshot` をいつでも受け取って描き、次は `seq` + 1 の `pane.output` を待ちます。
- `pane.output` は前からの続きなので、前の番号 + 1 でないものを受け取ったら、取りこぼしたとみなして捨て、`resync {pane}` を送ります。
- `pane.frame` と `pane.output` の番号は別々に数えます。
- `capture/1` の本体は、画面が前と変わっていなければ `pane.frame` を送りません。view がつながったとき、一時停止から再開したときは、変わっていなくても各ペインの画面を 1 枚ずつ送ります。
- 本体は `resync` を受け取ったら、そのペインの画面全体を送り直します(`capture/1` では次の `pane.frame`、`vt/1` では `resync` を送ってきた view にだけ `pane.snapshot`)。
- view がつながったとき、一時停止から再開したときも、`vt/1` のペインは `pane.snapshot` を送ります。一時停止中も本体は画面の写しを進めておき、再開のときにいまの画面を送ります。

## バイナリのメッセージ

```
+----------------+------------------------+----------------------+
| 見出しの長さ    | 見出し(JSON, UTF-8)    | 中身                  |
| 4 バイト        | 見出しの長さ分          | 残り全部              |
| ビッグエンディアン |                       |                      |
+----------------+------------------------+----------------------+
```

見出しは制御メッセージと同じ形の JSON で、`type` を含みます。

## 大きさの上限

| もの | 上限 |
|---|---|
| つなぎ始めのリクエストの見出し | 8 KB |
| 制御メッセージ(JSON) | 64 KB |
| バイナリのメッセージ全体 | 16 MB |
| バイナリの見出し | 16 KB |

上限を超えたら `bye {reason: "protocol-error"}` を送って切ります。

## 例

```json
{"type":"hello","proto":"ttmux-view/0.1","token":"…","formats":["capture/1"],"client":"ttmux --view"}
{"type":"welcome","proto":"ttmux-view/0.1","session":"3f9a1c2e","format":"capture/1","allowed":false}
{"type":"pane.added","pane":"p1","name":"web01","tab":"作業","color":"#2f6fb8","width":960,"height":540}
{"type":"input.allowed","pane":"p1","allowed":true}
{"type":"input","pane":"p1","text":"ls -l"}
{"type":"input","pane":"p1","key":"Enter"}
{"type":"view.paused"}
{"type":"bye","reason":"closing"}
```

`pane.frame` の見出しの例(この後ろに PNG が続きます):

```json
{"type":"pane.frame","pane":"p1","seq":42,"format":"capture/1","codec":"png","width":960,"height":540}
```
