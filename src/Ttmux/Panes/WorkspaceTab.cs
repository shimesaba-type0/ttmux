using Ttmux.Core.Layout;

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

    /// <summary>並べ方と、境界線を動かしたときの比率。</summary>
    public LayoutState Layout { get; } = new();

    /// <summary>選択中のペインを一時的に最大化しているか。</summary>
    public bool Zoomed { get; set; }

    /// <summary>最後に並べたときの計算結果。</summary>
    public LayoutResult? LastLayout { get; set; }

    /// <summary>メモのタブなら、その中身。メモのタブにはペインを置かない。</summary>
    public Ttmux.Memo.MemoView? Memo { get; set; }

    public PaneView? FocusedPane => FocusIndex >= 0 && FocusIndex < Panes.Count ? Panes[FocusIndex] : null;
}
