using GeoGuesser.Core;
using Xunit;

public class CropRectTests
{
    [Fact]
    public void DragInAnyDirectionGivesSameRect()
    {
        var a = CropRect.FromDrag(10, 20, 110, 70, 200, 100);
        var b = CropRect.FromDrag(110, 70, 10, 20, 200, 100);
        Assert.Equal(a, b);
        Assert.Equal(new CropRect(10, 20, 100, 50), a);
    }

    [Fact]
    public void DragIsClampedToImage()
    {
        var r = CropRect.FromDrag(-50, -50, 500, 500, 200, 100);
        Assert.Equal(CropRect.Full(200, 100), r);
    }

    [Fact]
    public void AspectRatioStaysInsideImage()
    {
        var r = CropRect.FromDrag(100, 50, 400, 400, 200, 100, 16.0 / 9);
        Assert.Equal(16.0 / 9, r.W / r.H, 6);
        Assert.True(r.X >= 0 && r.Y >= 0 && r.X + r.W <= 200.0001 && r.Y + r.H <= 100.0001);
    }

    [Fact]
    public void MoveStopsAtEdgesAndUvIsNormalized()
    {
        var r = new CropRect(150, 10, 40, 40).Moved(100, -100, 200, 100);
        Assert.Equal(new CropRect(160, 0, 40, 40), r);
        Assert.Equal((0.8, 0.0, 1.0, 0.4), r.ToUv(200, 100));
        Assert.False(new CropRect(0, 0, 3, 50).IsUsable);
    }
}
