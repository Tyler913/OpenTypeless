namespace TypelessCore;

/// <summary>
/// When the tray panel places its window again (WO-175): "again until steady". Its first height is measured before the
/// window shows it, and rows whose templates aren't applied yet measure too short (three Recent rows of nothing: a panel
/// 87 short, with a scroll bar). So each time the laid-out content's height differs from the one it was placed for, it's
/// placed again; at the same height twice it isn't, so it can't loop. Content that never settles is placed
/// <see cref="SettleLimit"/> times, then only for a taller height, which the work area bounds.
/// </summary>
public sealed class PanelFit
{
    /// <summary>How many times it's placed for heights that keep changing, shorter or taller.</summary>
    public const int SettleLimit = 8;

    /// <summary>A height within this of the placed one is the same (layout rounds to pixels).</summary>
    private const double Same = 0.5;

    private double _placed;
    private int _places;

    /// <summary>The content's height the panel was last placed for, in DIPs; 0 before any.</summary>
    public double Placed => _placed;

    /// <summary>The panel opened or its content was built again: it's placed whatever its height was.</summary>
    public void Restart()
    {
        _placed = 0;
        _places = 0;
    }

    /// <summary>Whether the panel is to be placed for this content height, which it then counts as placed for.</summary>
    public bool Places(double content)
    {
        if (!double.IsFinite(content) || content <= 0) return false;
        if (_places > 0 && Math.Abs(content - _placed) < Same) return false;
        if (_places >= SettleLimit && content < _placed) return false;
        _placed = content;
        _places++;
        return true;
    }

    /// <summary>
    /// The window's height in pixels: the content's at <paramref name="scale"/>, never cut by a fraction of a pixel, and
    /// never past <paramref name="most"/> (the work area less a gap); only then does the panel scroll.
    /// </summary>
    public static int Pixels(double content, double scale, int most) => Math.Min((int)Math.Ceiling(content * scale - 0.01), most);
}
