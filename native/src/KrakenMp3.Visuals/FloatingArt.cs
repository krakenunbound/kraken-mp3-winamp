using SkiaSharp;

namespace KrakenMp3.Visuals;

public enum ArtMode { Off, Float, Bounce }
public enum ArtShape { Square, Rounded, Vinyl }

/// <summary>
/// Floating &amp; DVD-style bouncing album art for the visualizer.
///
/// * Auto-scales cleanly to the canvas (configurable via <see cref="SizePercent"/>)
///   so Bounce mode always bounces in full 2D at any window size.
/// * Bounce mode drifts diagonally like a classic DVD logo with a gentle,
///   spring-damped tilt (±14° max — never flips upside down), flashes softly on
///   wall hits, and erupts with celebratory sparks when it nails a corner.
/// * Optional bass-reactive scale pulse &amp; glow flare, three frame shapes
///   (Square / Rounded / Vinyl), and a themed Kraken emblem fallback when a
///   track has no embedded cover art.
/// </summary>
public sealed class FloatingArt : IDisposable
{
    private const float Perspective = 700f, SpinSeconds = 14f, MaxTiltDeg = 14f;

    private sealed class Spark
    {
        public float X, Y, Vx, Vy, Size, Life, Decay;
        public SKColor Color;
    }

    private SKImage? _image;
    private readonly SKPaint _paint = new() { IsAntialias = true };
    private readonly SKPaint _border = new() { IsAntialias = true, Style = SKPaintStyle.Stroke };
    private readonly SKPaint _glow = new() { IsAntialias = true };
    private readonly SKPaint _fx = new() { IsAntialias = true, Style = SKPaintStyle.Fill };
    private readonly SKPaint _fxStroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke };
    private readonly List<Spark> _sparks = [];
    private readonly Random _rng = new();

    private double _time;
    private float _x, _y, _vx, _vy, _rot, _vRot;
    private float _vinylAngle;
    private float _energy;
    private bool _bounceReady;
    private double _lastHitXSec = -10, _lastHitYSec = -10;
    private float _wallFlash, _wallFlashX, _wallFlashY;
    private float _cornerRingLife, _cornerRingX, _cornerRingY;

    public ArtMode Mode { get; set; } = ArtMode.Off;
    public ArtShape Shape { get; set; } = ArtShape.Rounded;
    /// <summary>Target art size as a percentage of the canvas's smaller dimension (20–75).</summary>
    public int SizePercent { get; set; } = 45;
    /// <summary>Pulse scale and glow softly with bass energy.</summary>
    public bool AudioReactive { get; set; } = true;
    public float Scale { get; set; } = 1f;
    /// <summary>Draw fully opaque (key backgrounds) instead of half-transparent.</summary>
    public bool Opaque { get; set; }
    public SKColor Accent { get; set; } = new(59, 158, 190);

    public bool HasImage => _image != null;
    public float CurrentX => _x;
    public float CurrentY => _y;
    public float CurrentRotation => _rot;
    public int CornerHitCount { get; private set; }

    /// <summary>Takes ownership of the image (null falls back to the Kraken emblem).</summary>
    public void SetImage(SKImage? image)
    {
        _image?.Dispose();
        _image = image;
    }

    public static float ComputeDipSize(float wDip, float hDip, int sizePercent)
    {
        float minSide = MathF.Min(wDip, hDip);
        if (minSide <= 1f) return 40f;
        float pct = Math.Clamp(sizePercent, 20, 75) / 100f;
        float maxFit = minSide * 0.78f;
        return Math.Clamp(minSide * pct, MathF.Min(40f, maxFit), maxFit);
    }

    public void Draw(SKCanvas c, int w, int h, double dt, float bassEnergy = 0f)
    {
        if (Mode == ArtMode.Off || w < 1 || h < 1) return;
        dt = dt <= 0 ? 0.016 : Math.Min(dt, 0.05);
        float dtf = (float)dt;
        _time += dt;

        // Smooth audio bass energy: quick punch, gentle decay.
        float targetE = AudioReactive ? Math.Clamp(bassEnergy, 0f, 1f) : 0f;
        float rate = targetE > _energy ? 16f : 5.5f;
        _energy += (targetE - _energy) * MathF.Min(1f, dtf * rate);

        float wDip = w / Scale, hDip = h / Scale;
        float sizeDip = ComputeDipSize(wDip, hDip, SizePercent);
        float s = sizeDip * Scale;
        var rect = new SKRect(0, 0, s, s);
        float cornerR = Shape switch
        {
            ArtShape.Rounded => MathF.Max(6f * Scale, s * 0.10f),
            ArtShape.Vinyl => s * 0.5f,
            _ => 0f,
        };

        // Update vinyl spin when Vinyl shape is active.
        if (Shape == ArtShape.Vinyl)
            _vinylAngle = (_vinylAngle + (28f + _energy * 26f) * dtf) % 360f;

        // Draw corner-hit shockwave & wall impact glow behind/around the art.
        if (!Opaque) DrawHitEffects(c, dtf);

        c.Save();
        if (Mode == ArtMode.Float)
        {
            double phase = _time % SpinSeconds / SpinSeconds;
            double rotY = phase * 2 * Math.PI;
            double rotX = (phase < 0.5 ? 6 - 20 * phase : -4 + 20 * (phase - 0.5)) * Math.PI / 180;
            float pulse = 1f + _energy * 0.10f;
            float ps = s * pulse;
            rect = new SKRect(0, 0, ps, ps);
            cornerR = Shape switch
            {
                ArtShape.Rounded => MathF.Max(6f * Scale, ps * 0.10f),
                ArtShape.Vinyl => ps * 0.5f,
                _ => 0f,
            };
            s = ps;
            c.SetMatrix(Projection(w / 2f, h / 2f, s, rotY, rotX, Perspective * Scale));
        }
        else
        {
            StepBounce(wDip, hDip, sizeDip, dtf);
            float pulse = 1f + _energy * 0.10f;
            float cx = (_x + sizeDip * 0.5f) * Scale;
            float cy = (_y + sizeDip * 0.5f) * Scale;
            c.Translate(cx, cy);
            c.RotateDegrees(_rot);
            c.Scale(pulse, pulse);
            c.Translate(-s * 0.5f, -s * 0.5f);
        }

        // Smooth, lightweight outer accent glow + soft shadow via SKMaskFilter (Outer blur only — never dims the cover).
        if (!Opaque)
        {
            float shadowR = 8f * Scale;
            using (var mf = SKMaskFilter.CreateBlur(SKBlurStyle.Normal, shadowR))
            {
                _glow.MaskFilter = mf;
                _glow.Color = SKColors.Black.WithAlpha(110);
                var shRect = new SKRect(0, 5f * Scale, s, s + 5f * Scale);
                DrawShapeRect(c, shRect, cornerR, _glow);
            }

            float haloR = (6f + _energy * 7f + _wallFlash * 5f) * Scale;
            byte haloA = (byte)Math.Clamp(115 + _energy * 105 + _wallFlash * 65, 0, 235);
            using (var mf = SKMaskFilter.CreateBlur(SKBlurStyle.Outer, haloR))
            {
                _glow.MaskFilter = mf;
                _glow.Color = Accent.WithAlpha(haloA);
                DrawShapeRect(c, rect, cornerR, _glow);
            }
            _glow.MaskFilter = null;
        }

        // Art fill (clipped to Square, Rounded, or Vinyl circle).
        byte alpha = Opaque ? (byte)255 : (byte)Math.Clamp(150 + _energy * 55, 145, 220);
        c.Save();
        if (cornerR > 0f)
        {
            using var rr = new SKRoundRect(rect, cornerR, cornerR);
            c.ClipRoundRect(rr, SKClipOperation.Intersect, antialias: true);
        }
        else
        {
            c.ClipRect(rect, SKClipOperation.Intersect, antialias: true);
        }

        if (Shape == ArtShape.Vinyl)
        {
            c.Save();
            c.RotateDegrees(_vinylAngle, s * 0.5f, s * 0.5f);
            DrawCoverOrFallback(c, rect, alpha);
            DrawVinylOverlay(c, s, alpha);
            c.Restore();
        }
        else
        {
            DrawCoverOrFallback(c, rect, alpha);
        }
        c.Restore();

        // Crisp glowing border around the shape.
        if (!Opaque)
        {
            _border.StrokeWidth = (1.25f + _energy * 0.9f) * Scale;
            byte rimA = (byte)Math.Clamp(115 + _energy * 110 + _wallFlash * 70, 0, 255);
            _border.Color = Accent.WithAlpha(rimA);
            float half = _border.StrokeWidth * 0.5f;
            var rimRect = new SKRect(half, half, s - half, s - half);
            float rimR = MathF.Max(0f, cornerR - half);
            DrawShapeRect(c, rimRect, rimR, _border);
        }

        c.Restore();

        // Draw celebratory corner sparks on top.
        UpdateAndDrawSparks(c, dtf);
    }

    private void DrawCoverOrFallback(SKCanvas c, SKRect rect, byte alpha)
    {
        if (_image != null)
        {
            _paint.Color = SKColors.White.WithAlpha(alpha);
            _paint.FilterQuality = SKFilterQuality.High;
            c.DrawImage(_image, Cover(_image, rect), rect, _paint);
            return;
        }

        // Sleek procedural Kraken abyssal emblem fallback when track has no cover art.
        float s = rect.Width, cx = s * 0.5f, cy = s * 0.5f;
        using var bg = SKShader.CreateRadialGradient(
            new SKPoint(cx, cy), s * 0.72f,
            [Accent.WithAlpha((byte)(alpha * 0.45f)), new SKColor(10, 18, 28, alpha), new SKColor(5, 10, 16, alpha)],
            [0f, 0.58f, 1f], SKShaderTileMode.Clamp);
        _fx.Shader = bg;
        c.DrawRect(rect, _fx);
        _fx.Shader = null;

        _fxStroke.StrokeWidth = MathF.Max(1f, s * 0.016f);
        _fxStroke.Color = Accent.WithAlpha((byte)(alpha * 0.45f));
        c.DrawCircle(cx, cy, s * 0.37f, _fxStroke);
        _fxStroke.Color = Accent.WithAlpha((byte)(alpha * 0.25f));
        c.DrawCircle(cx, cy, s * 0.26f, _fxStroke);

        // 4-point Kraken compass star.
        using var star = new SKPath();
        float rOuter = s * 0.24f, rInner = s * 0.065f;
        for (int i = 0; i < 8; i++)
        {
            float a = i * MathF.PI / 4f - MathF.PI / 2f;
            float r = (i & 1) == 0 ? rOuter : rInner;
            float px = cx + MathF.Cos(a) * r, py = cy + MathF.Sin(a) * r;
            if (i == 0) star.MoveTo(px, py); else star.LineTo(px, py);
        }
        star.Close();
        _fx.Color = Accent.WithAlpha((byte)Math.Min(255, alpha + 30));
        c.DrawPath(star, _fx);
        _fx.Color = SKColors.White.WithAlpha((byte)(alpha * 0.85f));
        c.DrawCircle(cx, cy, s * 0.035f, _fx);
    }

    private void DrawVinylOverlay(SKCanvas c, float s, byte alpha)
    {
        float cx = s * 0.5f, cy = s * 0.5f;
        // Subtle dark outer vinyl lip & concentric grooves.
        _fxStroke.StrokeWidth = MathF.Max(1f, s * 0.012f);
        _fxStroke.Color = SKColors.Black.WithAlpha((byte)(alpha * 0.35f));
        for (float rf = 0.45f; rf >= 0.28f; rf -= 0.055f)
            c.DrawCircle(cx, cy, s * rf, _fxStroke);

        // Center spindle label ring + hole.
        _fx.Color = new SKColor(8, 12, 18, (byte)(alpha * 0.9f));
        c.DrawCircle(cx, cy, s * 0.11f, _fx);
        _fxStroke.StrokeWidth = MathF.Max(1f, s * 0.018f);
        _fxStroke.Color = Accent.WithAlpha(alpha);
        c.DrawCircle(cx, cy, s * 0.11f, _fxStroke);
        _fx.Color = SKColors.Black.WithAlpha(alpha);
        c.DrawCircle(cx, cy, s * 0.038f, _fx);
    }

    private static void DrawShapeRect(SKCanvas c, SKRect rect, float cornerR, SKPaint paint)
    {
        if (cornerR > 0f) c.DrawRoundRect(rect, cornerR, cornerR, paint);
        else c.DrawRect(rect, paint);
    }

    private void DrawHitEffects(SKCanvas c, float dt)
    {
        if (_wallFlash > 0.01f)
        {
            _wallFlash = MathF.Max(0f, _wallFlash - dt * 3.0f);
            float r = (18f + (1f - _wallFlash) * 28f) * Scale;
            using var sh = SKShader.CreateRadialGradient(
                new SKPoint(_wallFlashX * Scale, _wallFlashY * Scale), r,
                [Accent.WithAlpha((byte)(_wallFlash * 150)), Accent.WithAlpha(0)],
                SKShaderTileMode.Clamp);
            _fx.Shader = sh;
            c.DrawCircle(_wallFlashX * Scale, _wallFlashY * Scale, r, _fx);
            _fx.Shader = null;
        }
        if (_cornerRingLife > 0.01f)
        {
            _cornerRingLife = MathF.Max(0f, _cornerRingLife - dt * 1.4f);
            float t = 1f - _cornerRingLife;
            float r = (12f + t * 95f) * Scale;
            _fxStroke.StrokeWidth = (3.5f * _cornerRingLife + 0.5f) * Scale;
            _fxStroke.Color = SKColors.White.WithAlpha((byte)(_cornerRingLife * 220));
            c.DrawCircle(_cornerRingX * Scale, _cornerRingY * Scale, r, _fxStroke);
        }
    }

    private void UpdateAndDrawSparks(SKCanvas c, float dt)
    {
        for (int i = _sparks.Count - 1; i >= 0; i--)
        {
            var sp = _sparks[i];
            sp.X += sp.Vx * dt;
            sp.Y += sp.Vy * dt;
            sp.Vx *= MathF.Pow(0.94f, dt * 60f);
            sp.Vy *= MathF.Pow(0.94f, dt * 60f);
            sp.Life -= sp.Decay * dt;
            if (sp.Life <= 0f) { _sparks.RemoveAt(i); continue; }
            _fx.Color = Opaque ? sp.Color : sp.Color.WithAlpha((byte)(Math.Clamp(sp.Life, 0f, 1f) * 255));
            c.DrawCircle(sp.X * Scale, sp.Y * Scale, MathF.Max(1f, sp.Size * sp.Life * Scale), _fx);
        }
    }

    private void SpawnCornerBurst(float cornerX, float cornerY, float wDip, float hDip)
    {
        CornerHitCount++;
        _cornerRingX = cornerX;
        _cornerRingY = cornerY;
        _cornerRingLife = 1f;

        // Aim sparks inward from the hit corner.
        float inwardAngle = MathF.Atan2(hDip * 0.5f - cornerY, wDip * 0.5f - cornerX);
        Accent.ToHsl(out float baseH, out float baseS, out _);
        for (int i = 0; i < 28; i++)
        {
            float spread = ((float)_rng.NextDouble() - 0.5f) * 1.65f;
            float a = inwardAngle + spread;
            float speed = 90f + (float)_rng.NextDouble() * 210f;
            SKColor col = (i % 4 == 0)
                ? SKColors.White
                : SKColor.FromHsl((baseH + ((float)_rng.NextDouble() - 0.5f) * 50f + 360f) % 360f, MathF.Max(70f, baseS), 65f);
            _sparks.Add(new Spark
            {
                X = cornerX, Y = cornerY,
                Vx = MathF.Cos(a) * speed, Vy = MathF.Sin(a) * speed,
                Size = 2.2f + (float)_rng.NextDouble() * 3.2f,
                Life = 1f, Decay = 1.0f + (float)_rng.NextDouble() * 0.7f,
                Color = col,
            });
        }
    }

    /// <summary>object-fit: cover</summary>
    private static SKRect Cover(SKImage img, SKRect dest)
    {
        float k = Math.Max(dest.Width / img.Width, dest.Height / img.Height);
        float w = dest.Width / k, h = dest.Height / k;
        float x = (img.Width - w) / 2, y = (img.Height - h) / 2;
        return new SKRect(x, y, x + w, y + h);
    }

    /// <summary>CSS perspective(d) rotateY(ry) rotateX(rx) of an s×s square
    /// centred at (cx, cy), as a 2D projective matrix.</summary>
    public static SKMatrix Projection(float cx, float cy, float s, double ry, double rx, float d)
    {
        float cyA = (float)Math.Cos(ry), syA = (float)Math.Sin(ry);
        float cxA = (float)Math.Cos(rx), sxA = (float)Math.Sin(rx);
        float a1 = cyA, a2 = sxA * syA;
        float b1 = 0, b2 = cxA;
        float c1 = -syA, c2 = sxA * cyA;
        float p0 = -c1 / d, p1 = -c2 / d;
        var m = new SKMatrix
        {
            ScaleX = a1 + cx * p0, SkewX = a2 + cx * p1, TransX = cx,
            SkewY = b1 + cy * p0, ScaleY = b2 + cy * p1, TransY = cy,
            Persp0 = p0, Persp1 = p1, Persp2 = 1,
        };
        return m.PreConcat(SKMatrix.CreateTranslation(-s / 2, -s / 2));
    }

    private void StepBounce(float wDip, float hDip, float sizeDip, float dt)
    {
        // Account for the subtle tilt so rotated corners kiss the walls cleanly without clipping.
        float rad = _rot * MathF.PI / 180f;
        float rotSpan = Shape == ArtShape.Vinyl
            ? sizeDip
            : sizeDip * (MathF.Abs(MathF.Cos(rad)) + MathF.Abs(MathF.Sin(rad)));
        float pad = MathF.Max(0f, (rotSpan - sizeDip) * 0.5f);
        float minX = MathF.Min(pad, MathF.Max(0f, (wDip - sizeDip) * 0.5f));
        float maxX = MathF.Max(minX, wDip - sizeDip - minX);
        float minY = MathF.Min(pad, MathF.Max(0f, (hDip - sizeDip) * 0.5f));
        float maxY = MathF.Max(minY, hDip - sizeDip - minY);

        if (!_bounceReady)
        {
            _x = (minX + maxX) * 0.5f;
            _y = (minY + maxY) * 0.5f;
            _vx = (_rng.NextDouble() > 0.5 ? 1f : -1f) * (72f + (float)_rng.NextDouble() * 34f);
            _vy = (_rng.NextDouble() > 0.5 ? 1f : -1f) * (54f + (float)_rng.NextDouble() * 28f);
            _rot = 0f;
            _vRot = ((float)_rng.NextDouble() - 0.5f) * 10f;
            _bounceReady = true;
        }

        // Subtle speed boost on bass if audio-reactive.
        float speedBoost = 1f + _energy * 0.25f;
        _x += _vx * speedBoost * dt;
        _y += _vy * speedBoost * dt;

        bool hitX = false, hitY = false;
        float hitWallX = 0f, hitWallY = 0f;

        if (_x <= minX)
        {
            _x = minX; _vx = MathF.Abs(_vx);
            hitX = true; hitWallX = 0f; hitWallY = _y + sizeDip * 0.5f;
            _vRot = -MathF.Sign(_vy) * (12f + (float)_rng.NextDouble() * 10f);
        }
        else if (_x >= maxX)
        {
            _x = maxX; _vx = -MathF.Abs(_vx);
            hitX = true; hitWallX = wDip; hitWallY = _y + sizeDip * 0.5f;
            _vRot = MathF.Sign(_vy) * (12f + (float)_rng.NextDouble() * 10f);
        }

        if (_y <= minY)
        {
            _y = minY; _vy = MathF.Abs(_vy);
            hitY = true; hitWallX = _x + sizeDip * 0.5f; hitWallY = 0f;
            _vRot += MathF.Sign(_vx) * (9f + (float)_rng.NextDouble() * 8f);
        }
        else if (_y >= maxY)
        {
            _y = maxY; _vy = -MathF.Abs(_vy);
            hitY = true; hitWallX = _x + sizeDip * 0.5f; hitWallY = hDip;
            _vRot += -MathF.Sign(_vx) * (9f + (float)_rng.NextDouble() * 8f);
        }

        if (hitX || hitY)
        {
            _wallFlash = 1f;
            _wallFlashX = hitWallX;
            _wallFlashY = hitWallY;

            // Detect a classic DVD-logo corner hit (both X and Y edges within 0.14 s).
            bool corner = (hitX && hitY)
                || (hitX && (_time - _lastHitYSec) < 0.14)
                || (hitY && (_time - _lastHitXSec) < 0.14);
            if (hitX) _lastHitXSec = _time;
            if (hitY) _lastHitYSec = _time;

            if (corner && (maxX - minX) > 10f && (maxY - minY) > 10f)
            {
                float cx = _x < (minX + maxX) * 0.5f ? 0f : wDip;
                float cy = _y < (minY + maxY) * 0.5f ? 0f : hDip;
                SpawnCornerBurst(cx, cy, wDip, hDip);
                // Avoid double-triggering on the very next frame.
                _lastHitXSec = -10;
                _lastHitYSec = -10;
            }
        }

        // Gentle spring-damped upright tilt — sways playfully on bounces, NEVER flips upside down.
        float gentleSway = MathF.Sin((float)_time * 1.15f) * 3.2f;
        float accel = (gentleSway - _rot) * 3.0f - _vRot * 2.4f;
        _vRot += accel * dt;
        _rot = Math.Clamp(_rot + _vRot * dt, -MaxTiltDeg, MaxTiltDeg);
        if (MathF.Abs(_rot) >= MaxTiltDeg) _vRot *= -0.4f;
    }

    public void Dispose()
    {
        _image?.Dispose();
        _paint.Dispose();
        _border.Dispose();
        _glow.Dispose();
        _fx.Dispose();
        _fxStroke.Dispose();
    }
}
