using System.Text;
using Ttmux.Core.View;

namespace Ttmux.Core.Tests.View;

public class ViewCodecTests
{
    [Fact]
    public void 制御メッセージは使う項目だけの_JSON()
    {
        var bytes = ViewCodec.EncodeText(new ViewMessage { Type = ViewMessageTypes.PaneRemoved, Pane = "p1" });
        Assert.Equal("{\"type\":\"pane.removed\",\"pane\":\"p1\"}", Encoding.UTF8.GetString(bytes));
    }

    [Fact]
    public void 制御メッセージを読み戻せる()
    {
        var m = new ViewMessage
        {
            Type = ViewMessageTypes.PaneAdded, Pane = "p2", Name = "web01", Tab = "作業", Color = "#2f6fb8", Width = 800, Height = 480,
        };
        var r = ViewCodec.DecodeText(ViewCodec.EncodeText(m));
        Assert.Equal("pane.added", r.Type);
        Assert.Equal("web01", r.Name);
        Assert.Equal("作業", r.Tab);
        Assert.Equal(800, r.Width);
        Assert.Null(r.Seq);
    }

    [Fact]
    public void バイナリは見出しと中身に分かれる()
    {
        var payload = new byte[] { 0x89, 0x50, 0x4E, 0x47, 1, 2, 3 };
        var header = new ViewMessage { Type = ViewMessageTypes.PaneFrame, Pane = "p1", Seq = 7, Format = ViewFormats.Capture1, Codec = "png", Width = 2, Height = 2 };
        var data = ViewCodec.EncodeBinary(header, payload);
        var (h, p) = ViewCodec.DecodeBinary(data);
        Assert.Equal("pane.frame", h.Type);
        Assert.Equal(7, h.Seq);
        Assert.Equal(payload, p.ToArray());
    }

    [Fact]
    public void 見出しの長さがおかしいバイナリは断る()
    {
        Assert.Throws<ViewProtocolException>(() => ViewCodec.DecodeBinary(new byte[] { 0, 0, 0, 99, 1 }));
        Assert.Throws<ViewProtocolException>(() => ViewCodec.DecodeBinary(new byte[] { 0, 0 }));
    }

    [Fact]
    public void type_の無いものや壊れた_JSON_は断る()
    {
        Assert.Throws<ViewProtocolException>(() => ViewCodec.DecodeText("{\"pane\":\"p1\"}"u8));
        Assert.Throws<ViewProtocolException>(() => ViewCodec.DecodeText("{type:"u8));
    }

    [Fact]
    public void ログ用の表示では合言葉を伏せる()
    {
        var text = ViewCodec.Describe(new ViewMessage { Type = ViewMessageTypes.Hello, Token = "secret-token" });
        Assert.DoesNotContain("secret-token", text);
        Assert.Contains("***", text);
    }
}
