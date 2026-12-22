using System.Globalization;
using System.Text.RegularExpressions;

namespace GeoGuesser.Core;

public readonly record struct ParsedCoords(double X, double Y, string? Zone);

public static partial class CoordParser
{
    [GeneratedRegex(@"(?<!\d)(\d{1,2}(?:[.,]\d+)?)\s*(?:[,;/|]|\s)\s*(\d{1,2}(?:[.,]\d+)?)(?!\d)")]
    private static partial Regex Pair();

    [GeneratedRegex(@"[xX]\s*[:=]?\s*(\d{1,2}(?:[.,]\d+)?)\D+?[yY]\s*[:=]?\s*(\d{1,2}(?:[.,]\d+)?)")]
    private static partial Regex Labeled();

    public static bool TryParse(string text, out ParsedCoords result)
    {
        result = default;
        if (string.IsNullOrWhiteSpace(text)) return false;

        var m = Labeled().Match(text);
        if (!m.Success) m = Pair().Match(text);
        if (!m.Success) return false;

        // "12,5 14,3" style: a comma directly followed by digits within a number is ambiguous; prefer pair split.
        if (!TryNum(m.Groups[1].Value, out var x) || !TryNum(m.Groups[2].Value, out var y)) return false;

        var zone = (text[..m.Index] + " " + text[(m.Index + m.Length)..]);
        zone = Regex.Replace(zone, @"[\(\)\[\]:;,]+|\b(?:x|y|at|in|coords?|coordinates?)\b", " ", RegexOptions.IgnoreCase);
        zone = Regex.Replace(zone, @"\s+", " ").Trim();
        result = new ParsedCoords(x, y, zone.Length == 0 ? null : zone);
        return true;
    }

    private static bool TryNum(string s, out double v) =>
        double.TryParse(s.Replace(',', '.'), NumberStyles.Float, CultureInfo.InvariantCulture, out v);
}
