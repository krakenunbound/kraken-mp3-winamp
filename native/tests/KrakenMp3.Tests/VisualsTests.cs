using KrakenMp3.Visuals;
using SkiaSharp;

namespace KrakenMp3.Tests;

public class VisualsTests
{
    [Fact]
    public void Bouncing_art_moves_in_2d_and_never_flips_upside_down_even_in_short_window()
    {
        using var surface = SKSurface.Create(new SKImageInfo(440, 162));
        using var art = new FloatingArt
        {
            Mode = ArtMode.Bounce,
            Shape = ArtShape.Rounded,
            SizePercent = 45,
            AudioReactive = true,
        };

        float minX = float.MaxValue, maxX = float.MinValue;
        float minY = float.MaxValue, maxY = float.MinValue;
        float maxAbsRot = 0f;

        // Simulate 10 seconds at 60 fps (600 frames) with rhythmic bass pulses.
        for (int i = 0; i < 600; i++)
        {
            surface.Canvas.Clear(SKColors.Transparent);
            float bass = (i % 30) < 6 ? 0.85f : 0.1f;
            art.Draw(surface.Canvas, 440, 162, 1.0 / 60.0, bass);
            minX = MathF.Min(minX, art.CurrentX);
            maxX = MathF.Max(maxX, art.CurrentX);
            minY = MathF.Min(minY, art.CurrentY);
            maxY = MathF.Max(maxY, art.CurrentY);
            maxAbsRot = MathF.Max(maxAbsRot, MathF.Abs(art.CurrentRotation));
        }

        // Must bounce meaningfully in BOTH X and Y (no more sideways-only pin!).
        Assert.True(maxX - minX > 150f, $"Expected wide horizontal travel, got {maxX - minX}");
        Assert.True(maxY - minY > 40f, $"Expected vertical bounce travel, got {maxY - minY}");
        // Must stay gently upright, never flipping upside down.
        Assert.True(maxAbsRot <= 14.01f, $"Rotation exceeded gentle tilt limit: {maxAbsRot}°");
    }

    [Fact]
    public void Adaptive_palette_extracts_matching_hue_from_colored_cover()
    {
        using var bmp = new SKBitmap(64, 64);
        bmp.Erase(new SKColor(220, 40, 55)); // vivid crimson
        using var img = SKImage.FromBitmap(bmp);
        var pal = AdaptivePalette.FromImage(img);
        Assert.NotNull(pal);
        // Red hue wraps near 0° / 360°.
        Assert.True(pal.Value.Hue <= 25f || pal.Value.Hue >= 335f, $"Expected red hue, got {pal.Value.Hue}");
        Assert.True(pal.Value.Saturation >= 48f);
    }

    [Fact]
    public void All_visualizer_modes_render_cleanly_in_normal_and_bare_mode()
    {
        var freq = new byte[256];
        var wave = new byte[512];
        for (int i = 0; i < freq.Length; i++) freq[i] = (byte)(200 - i / 2);
        for (int i = 0; i < wave.Length; i++) wave[i] = (byte)(128 + Math.Sin(i * 0.15) * 80);

        using var surface = SKSurface.Create(new SKImageInfo(440, 240));
        foreach (var mode in Enum.GetValues<VizMode>())
        {
            foreach (bool bare in new[] { false, true })
            {
                using var rend = new VisualizerRenderer { Mode = mode, Bare = bare, PeakCaps = true, Glow = true };
                for (int f = 0; f < 5; f++)
                {
                    surface.Canvas.Clear(SKColors.Transparent);
                    rend.Draw(surface.Canvas, 440, 240, freq, wave, 1.0 / 60.0);
                }
            }
        }
    }

    [Fact]
    public void Right_edge_samples_live_musical_treble_not_mp3_ultrasonic_cutoff()
    {
        // Simulate an MP3 spectrum with a brickwall low-pass cutoff at 16 kHz (~bin 185 of 256).
        var mp3 = new byte[256];
        for (int i = 1; i < 180; i++) mp3[i] = 140;
        for (int i = 180; i < 256; i++) mp3[i] = 0;

        float rightEdge = VisualizerRenderer.SampleFrequency(mp3, 439, 440);
        Assert.True(rightEdge > 120f, $"Right edge fell into MP3 cutoff silence: {rightEdge}");
    }

    [Fact]
    public void Solid_particles_render_cleanly_for_all_effects()
    {
        using var surface = SKSurface.Create(new SKImageInfo(440, 240));
        using var ps = new ParticleSystem();
        ps.Resize(440, 240);
        foreach (var fx in Enum.GetValues<ParticleEffect>())
        {
            ps.Effect = fx;
            surface.Canvas.Clear(SKColors.Black);
            ps.TickSolid(surface.Canvas, 1f / 60f, 1.0, 0.7f);
        }
    }
}
