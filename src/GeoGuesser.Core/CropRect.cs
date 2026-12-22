namespace GeoGuesser.Core;

/// <summary>A crop rectangle in image pixels.</summary>
public readonly record struct CropRect(double X, double Y, double W, double H)
{
    public const double MinSize = 8;

    public static CropRect Full(double imageW, double imageH) => new(0, 0, imageW, imageH);

    /// <summary>Rectangle spanned by a drag from (x0,y0) to (x1,y1), clamped to the image, optionally with a fixed width/height ratio.</summary>
    public static CropRect FromDrag(double x0, double y0, double x1, double y1, double imageW, double imageH, double? aspect = null)
    {
        x0 = Math.Clamp(x0, 0, imageW); y0 = Math.Clamp(y0, 0, imageH);
        x1 = Math.Clamp(x1, 0, imageW); y1 = Math.Clamp(y1, 0, imageH);
        var sx = x1 >= x0 ? 1 : -1;
        var sy = y1 >= y0 ? 1 : -1;
        var w = Math.Abs(x1 - x0);
        var h = Math.Abs(y1 - y0);
        if (aspect is > 0)
        {
            // Largest rectangle with the ratio that fits the drag and stays inside the image from the anchor.
            var maxW = sx > 0 ? imageW - x0 : x0;
            var maxH = sy > 0 ? imageH - y0 : y0;
            w = Math.Min(w, maxW);
            h = w / aspect.Value;
            if (h > maxH) { h = maxH; w = h * aspect.Value; }
        }
        var x = sx > 0 ? x0 : x0 - w;
        var y = sy > 0 ? y0 : y0 - h;
        return new CropRect(x, y, w, h);
    }

    public CropRect Moved(double dx, double dy, double imageW, double imageH) =>
        this with { X = Math.Clamp(X + dx, 0, Math.Max(0, imageW - W)), Y = Math.Clamp(Y + dy, 0, Math.Max(0, imageH - H)) };

    public bool IsUsable => W >= MinSize && H >= MinSize;

    public bool Contains(double x, double y) => x >= X && x <= X + W && y >= Y && y <= Y + H;

    public (double U0, double V0, double U1, double V1) ToUv(double imageW, double imageH) =>
        (X / imageW, Y / imageH, (X + W) / imageW, (Y + H) / imageH);
}
