using Ttmux.Core.Input;

namespace Ttmux.Core.Tests.Input;

public class KeyMapEditTests
{
    private static Dictionary<PrefixAction, IReadOnlyList<string>> Current(KeyMap map) =>
        KeyMap.Editable.ToDictionary(a => a, a => (IReadOnlyList<string>)map.ChordsOf(a).ToList());

    [Fact]
    public void Unchanged_map_writes_nothing()
    {
        Assert.Empty(KeyMap.ToOverrides(Current(new KeyMap())));
    }

    [Fact]
    public void Only_changed_actions_are_written()
    {
        var edited = Current(new KeyMap());
        edited[PrefixAction.Zoom] = new[] { "shift+z", "Z" };
        edited[PrefixAction.Colors] = Array.Empty<string>();
        var o = KeyMap.ToOverrides(edited);
        Assert.Equal(2, o.Count);
        Assert.Equal("Shift+Z|Z", o["Zoom"]);
        Assert.Equal("", o["Colors"]);
    }

    [Fact]
    public void Overrides_round_trip_through_KeyMap()
    {
        var edited = Current(new KeyMap());
        edited[PrefixAction.Zoom] = new[] { "J" };
        edited[PrefixAction.Colors] = Array.Empty<string>();
        var map = new KeyMap(KeyMap.ToOverrides(edited));
        Assert.Equal(PrefixAction.Zoom, map.Resolve("J", false));
        Assert.Equal(PrefixAction.None, map.Resolve("Z", false));
        Assert.Equal(PrefixAction.None, map.Resolve("K", false));
        Assert.Empty(map.ChordsOf(PrefixAction.Colors));
        Assert.Empty(KeyMap.ToOverrides(Current(map)).Keys.Except(new[] { "Zoom", "Colors" }));
    }

    [Fact]
    public void Join_normalizes_and_removes_duplicates()
    {
        Assert.Equal("D1|Shift+A", KeyMap.Join(new[] { "1", "shift+a", "D1", " " }));
    }

    [Fact]
    public void Every_action_has_a_label()
    {
        foreach (var a in KeyMap.Editable) Assert.NotEqual(a.ToString(), KeyMap.Label(a));
        Assert.Equal("3 番目のタブへ", KeyMap.Label(PrefixAction.Tab3));
    }
}
