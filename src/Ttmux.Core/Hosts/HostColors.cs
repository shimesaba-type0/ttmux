using Ttmux.Core.TeraTerm;

namespace Ttmux.Core.Hosts;

/// <summary>ホストの色を決める。ホスト自身の色 → 環境(本番 / 検証 / 開発)の色の順に使う。</summary>
public static class HostColors
{
    public static bool TryResolve(LaunchItem item, HostsFile hosts, out RgbColor fg, out RgbColor bg)
    {
        fg = bg = default;
        var env = item.Env == null ? null : hosts.Environments.FirstOrDefault(e => string.Equals(e.Name, item.Env, StringComparison.OrdinalIgnoreCase));
        var hasFg = RgbColor.TryParse(item.Fg, out fg) || (env != null && RgbColor.TryParse(env.Fg, out fg));
        var hasBg = RgbColor.TryParse(item.Bg, out bg) || (env != null && RgbColor.TryParse(env.Bg, out bg));
        if (!hasFg && !hasBg) return false;
        if (!hasFg) fg = bg.IsLight ? new RgbColor(0, 0, 0) : new RgbColor(255, 255, 255);
        if (!hasBg) bg = fg.IsLight ? new RgbColor(0, 0, 0) : new RgbColor(255, 255, 255);
        return true;
    }

    /// <summary>グループの色(ペインの見出しの色)。</summary>
    public static RgbColor? GroupColor(string? group, HostsFile hosts)
    {
        if (group == null) return null;
        var g = hosts.Groups.FirstOrDefault(x => string.Equals(x.Name, group, StringComparison.OrdinalIgnoreCase));
        return g != null && RgbColor.TryParse(g.Color, out var c) ? c : null;
    }
}
