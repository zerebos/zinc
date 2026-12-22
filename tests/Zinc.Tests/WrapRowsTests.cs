namespace Zinc.Tests;

public class WrapRowsTests
{
    [Fact]
    public void ARowEndsWhereTheNextChildDoesNotFit() =>
        Assert.Equal([0, 2, 3], WrapRows.Starts([40, 40, 100, 30], 10, 100));

    [Fact]
    public void AChildWiderThanThePanelGetsARowOfItsOwn() =>
        Assert.Equal([0, 1, 2], WrapRows.Starts([20, 300, 20], 10, 100));

    [Fact]
    public void NoChildrenMakeNoRows() => Assert.Empty(WrapRows.Starts([], 10, 100));

    [Fact]
    public void ARowThatFitWhenMeasuredStillFitsWhenArranged()
    {
        // Layout gives children float widths, and their sum is a hair over the panel's own width, which is rounded.
        double[] widths = [36, 36, 249.6f, 126.4f];
        Assert.True(widths.Sum() + 3 * 12 > 484);
        Assert.Equal([0], WrapRows.Starts(widths, 12, 484));
        Assert.Equal([0, 3], WrapRows.Starts(widths, 12, 483)); // a whole pixel short still wraps
    }
}
