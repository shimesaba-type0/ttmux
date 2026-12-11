namespace Ttmux.Panes;

/// <summary>タブ 1 つ分の中身。用途ごとにペインをまとめる。</summary>
internal sealed class WorkspaceTab
{
    public WorkspaceTab(string title, Color color)
    {
        Title = title;
        Color = color;
    }

    public string Title { get; set; }
    public Color Color { get; set; }
    public List<PaneView> Panes { get; } = new();
    public int FocusIndex { get; set; }

    public PaneView? FocusedPane => FocusIndex >= 0 && FocusIndex < Panes.Count ? Panes[FocusIndex] : null;
}
