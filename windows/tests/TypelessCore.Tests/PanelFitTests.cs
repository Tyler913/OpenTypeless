namespace TypelessCore.Tests;

/// <summary>WO-175: the tray panel is placed again until its content's height is steady, and never loops.</summary>
public class PanelFitTests
{
    /// <summary>
    /// A panel as the window drives it: after each placing its content is laid out, at the next of
    /// <paramref name="heights"/> (the last one from then on), and it's asked again. Returns what it was placed for.
    /// </summary>
    private static List<double> Open(PanelFit fit, params double[] heights)
    {
        fit.Restart();
        var placed = new List<double>();
        for (var i = 0; ; i++)
        {
            var height = heights[Math.Min(i, heights.Length - 1)];
            if (!fit.Places(height)) return placed;
            placed.Add(height);
            Assert.True(placed.Count < 1000, "placed without end");
        }
    }

    [Fact]
    public void RowsThatMeasureNothingAtFirstArePlacedAgainOnce()
    {
        // PR 123's en-light-used/popover-en.png: three rows of 29 missing at the first measure.
        var fit = new PanelFit();
        Assert.Equal([637, 724], Open(fit, 637, 724));
        Assert.Equal(724, fit.Placed);
    }

    [Fact]
    public void AHeightThatIsRightAtOnceIsPlacedOnce()
    {
        Assert.Equal([724], Open(new PanelFit(), 724));
        // Rounding to pixels isn't a change.
        Assert.Equal([724], Open(new PanelFit(), 724, 724.4));
    }

    [Fact]
    public void AChangeWhileOpenIsPlacedAgainEitherWay()
    {
        var fit = new PanelFit();
        Open(fit, 700);
        Assert.True(fit.Places(716));
        Assert.False(fit.Places(716));
        Assert.True(fit.Places(700));
        Assert.False(fit.Places(700));
    }

    [Fact]
    public void ContentThatNeverSettlesEnds()
    {
        // Two heights in turn, as if each placing changed the other: after the limit it stays at the taller one.
        var flapping = Enumerable.Range(0, 100).Select(i => i % 2 == 0 ? 600.0 : 640.0).ToArray();
        var fit = new PanelFit();
        var placed = Open(fit, flapping);
        Assert.InRange(placed.Count, 2, PanelFit.SettleLimit + 1);
        // A taller content is still never cut.
        Assert.True(fit.Places(700));
        Assert.False(fit.Places(650));
    }

    [Fact]
    public void OpeningOrRenderingStartsOver()
    {
        var fit = new PanelFit();
        Open(fit, 724);
        fit.Restart();
        Assert.Equal(0, fit.Placed);
        Assert.True(fit.Places(724));
    }

    [Fact]
    public void AHeightThatIsNotOneIsSkipped()
    {
        var fit = new PanelFit();
        Assert.False(fit.Places(0));
        Assert.False(fit.Places(double.NaN));
        Assert.False(fit.Places(double.PositiveInfinity));
        Assert.True(fit.Places(500));
    }

    [Fact]
    public void TheWindowIsAsTallAsTheContentUpToTheWorkArea()
    {
        Assert.Equal(724, PanelFit.Pixels(724, 1, 900));
        // A fraction of a pixel is never cut, which would show a scroll bar; a float's dust isn't a pixel.
        Assert.Equal(906, PanelFit.Pixels(724.4, 1.25, 1000));
        Assert.Equal(724, PanelFit.Pixels(724.0000001, 1, 900));
        Assert.Equal(680, PanelFit.Pixels(724, 1, 680));
    }
}
