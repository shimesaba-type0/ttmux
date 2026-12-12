using Ttmux.Core.View;
using Xunit;

namespace Ttmux.Core.Tests.View;

public class ViewInputTests
{
    private sealed class Pane { }

    private static ViewShare<Pane> ShareWith(out Pane pane)
    {
        var share = new ViewShare<Pane>();
        pane = new Pane();
        share.Add(pane, new ViewPaneLook("a", "t", "#000000", 1, 1));
        return share;
    }

    private static ViewMessage Input(string pane, string? text = null, string? key = null) =>
        new() { Type = ViewMessageTypes.Input, Pane = pane, Text = text, Key = key };

    [Fact]
    public void InputIsRefusedByDefault()
    {
        var share = ShareWith(out var pane);
        Assert.False(share.IsInputAllowed(pane));
        Assert.Equal(ViewInputVerdict.NotAllowed, share.CheckInput(Input("p1", "ls"), out var target));
        Assert.Null(target);
    }

    [Fact]
    public void AllowedPaneAcceptsInput()
    {
        var share = ShareWith(out var pane);
        var m = share.SetInputAllowed(pane, true);
        Assert.Equal(ViewMessageTypes.InputAllowed, m!.Type);
        Assert.Equal("p1", m.Pane);
        Assert.True(m.Allowed);
        Assert.Equal(ViewInputVerdict.Accepted, share.CheckInput(Input("p1", "ls"), out var target));
        Assert.Same(pane, target);
    }

    [Fact]
    public void SettingSameValueSendsNothing()
    {
        var share = ShareWith(out var pane);
        Assert.Null(share.SetInputAllowed(pane, false));
        share.SetInputAllowed(pane, true);
        Assert.Null(share.SetInputAllowed(pane, true));
        Assert.False(share.SetInputAllowed(pane, false)!.Allowed);
    }

    [Fact]
    public void PausedRefusesInput()
    {
        var share = ShareWith(out var pane);
        share.SetInputAllowed(pane, true);
        share.SetPaused(true);
        Assert.Equal(ViewInputVerdict.Paused, share.CheckInput(Input("p1", "ls"), out _));
    }

    [Fact]
    public void UnknownPaneAndMalformedAreRefused()
    {
        var share = ShareWith(out var pane);
        share.SetInputAllowed(pane, true);
        Assert.Equal(ViewInputVerdict.UnknownPane, share.CheckInput(Input("p9", "ls"), out _));
        Assert.Equal(ViewInputVerdict.Malformed, share.CheckInput(Input("p1"), out _));
        Assert.Equal(ViewInputVerdict.Malformed, share.CheckInput(Input("p1", "a", "Enter"), out _));
        Assert.Equal(ViewInputVerdict.NotInput, share.CheckInput(new ViewMessage { Type = ViewMessageTypes.Ping }, out _));
    }

    [Fact]
    public void RemovingPaneDropsPermission()
    {
        var share = ShareWith(out var pane);
        share.SetInputAllowed(pane, true);
        share.Remove(pane);
        share.Add(pane, new ViewPaneLook("a", "t", "#000000", 1, 1));
        Assert.False(share.IsInputAllowed(pane));
        Assert.Null(share.SetInputAllowed(new Pane(), true));
    }

    [Fact]
    public void GreetingTellsAllowedPanes()
    {
        var share = ShareWith(out var pane);
        share.Add(new Pane(), new ViewPaneLook("b", "t", "#000000", 1, 1));
        share.SetInputAllowed(pane, true);
        var allowed = share.Greeting().Where(m => m.Type == ViewMessageTypes.InputAllowed).ToList();
        Assert.Single(allowed);
        Assert.Equal("p1", allowed[0].Pane);
        Assert.True(allowed[0].Allowed);
    }

    [Theory]
    [InlineData("Enter", ViewStrokeKind.Char, 13)]
    [InlineData("enter", ViewStrokeKind.Char, 13)]
    [InlineData("Ctrl+C", ViewStrokeKind.Char, 3)]
    [InlineData("Up", ViewStrokeKind.VirtualKey, 0x26)]
    [InlineData("F12", ViewStrokeKind.VirtualKey, 0x7B)]
    [InlineData("Backspace", ViewStrokeKind.Char, 8)]
    public void KeyNamesTranslate(string name, ViewStrokeKind kind, int code)
    {
        Assert.True(ViewInputKeys.TryTranslate(name, out var s));
        Assert.Equal(new ViewKeyStroke(kind, code), s);
    }

    [Theory]
    [InlineData("Win")]
    [InlineData("Alt+F4")]
    [InlineData("")]
    [InlineData(null)]
    public void UnknownKeysAreRefused(string? name) => Assert.False(ViewInputKeys.TryTranslate(name, out _));

    [Fact]
    public void NameOfMapsViewKeys()
    {
        Assert.Equal("Up", ViewInputKeys.NameOf(0x26, false, false));
        Assert.Equal("Enter", ViewInputKeys.NameOf(0x0D, false, false));
        Assert.Equal("Ctrl+C", ViewInputKeys.NameOf('C', true, false));
        Assert.Equal("F5", ViewInputKeys.NameOf(0x74, false, false));
        Assert.Null(ViewInputKeys.NameOf('A', false, false));
        Assert.Null(ViewInputKeys.NameOf(0x73, false, true));
        Assert.Null(ViewInputKeys.NameOf('1', true, false));
    }

    [Fact]
    public void EveryNameRoundTrips()
    {
        foreach (var name in ViewInputKeys.Names)
            Assert.True(ViewInputKeys.TryTranslate(name, out _));
    }

    [Fact]
    public void TextDropsControlCharacters()
    {
        var strokes = ViewInputKeys.FromText("a\rb\u0003あ").ToList();
        Assert.Equal(new[] { 'a', 'b', 'あ' }, strokes.Select(s => (char)s.Code));
        Assert.All(strokes, s => Assert.Equal(ViewStrokeKind.Char, s.Kind));
    }
}
