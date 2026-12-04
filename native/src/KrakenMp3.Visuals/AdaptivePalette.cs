using SkiaSharp;

namespace KrakenMp3.Visuals;

/// <summary>
/// Extracts a dominant, vibrant hue + accent colour from encoded album art so
/// the Adaptive ("Album Art") theme can tint the whole player per track while
/// preserving crisp dark-mode contrast.
/// </summary>
public readonly record struct ExtractedPalette(float Hue, float Saturation, SKColor Accent, SKColor AccentBright, SKColor Lcd);

public static class AdaptivePalette
{
    /// <summary>Extracts a vibrant palette from encoded image bytes, or null if unreadable.</summary>
    public static ExtractedPalette? FromEncoded(byte[]? data)
    {
        if (data is not { Length: > 0 }) return null;
        try
        {
            using var img = SKImage.FromEncodedData(data);
            return img == null ? null : FromImage(img);
        }
        catch (Exception) { return null; }
    }

    public static ExtractedPalette? FromImage(SKImage img)
    {
        const int Sample = 32;
        using var bmp = new SKBitmap(new SKImageInfo(Sample, Sample, SKColorType.Bgra8888, SKAlphaType.Premul));
        using (var canvas = new SKCanvas(bmp))
        using (var paint = new SKPaint { FilterQuality = SKFilterQuality.Medium })
        {
            canvas.DrawImage(img, new SKRect(0, 0, Sample, Sample), paint);
        }

        // Bucket pixels into 36 hue bins (10° each), weighted toward mid-lightness saturated pixels.
        var weights = new double[36];
        var satSum = new double[36];
        double totalWeight = 0;

        for (int y = 0; y < Sample; y++)
        {
            for (int x = 0; x < Sample; x++)
            {
                var px = bmp.GetPixel(x, y);
                if (px.Alpha < 128) continue;
                px.ToHsl(out float h, out float s, out float l);
                // Ignore near-black, near-white, and flat greys when picking a vibrant accent.
                if (s < 12f || l < 12f || l > 90f) continue;
                double lWeight = 1.0 - Math.Abs(l - 52.0) / 48.0;
                double w = (s / 100.0) * (s / 100.0) * Math.Max(0.15, lWeight);
                int bin = ((int)MathF.Floor(h / 10f) % 36 + 36) % 36;
                weights[bin] += w;
                satSum[bin] += w * s;
                totalWeight += w;
            }
        }

        if (totalWeight <= 0.01)
        {
            // Monochrome/greyscale cover: return a sleek silver-ice palette.
            return new ExtractedPalette(200f, 12f, new SKColor(168, 178, 190), new SKColor(206, 214, 224), new SKColor(220, 232, 245));
        }

        // Smooth neighboring hue bins slightly so split hues combine cleanly.
        int bestBin = 0;
        double bestScore = -1;
        for (int i = 0; i < 36; i++)
        {
            int prev = (i + 35) % 36, next = (i + 1) % 36;
            double score = weights[i] + 0.35 * (weights[prev] + weights[next]);
            if (score > bestScore) { bestScore = score; bestBin = i; }
        }

        float hue = bestBin * 10f + 5f;
        float avgSat = weights[bestBin] > 0 ? (float)(satSum[bestBin] / weights[bestBin]) : 70f;
        float sat = Math.Clamp(avgSat, 48f, 88f);

        var accent = SKColor.FromHsl(hue, sat, 50f);
        var bright = SKColor.FromHsl((hue + 6f) % 360f, Math.Min(92f, sat + 8f), 64f);
        var lcd = SKColor.FromHsl((hue + 8f) % 360f, Math.Min(95f, sat + 12f), 72f);
        return new ExtractedPalette(hue, sat, accent, bright, lcd);
    }
}
