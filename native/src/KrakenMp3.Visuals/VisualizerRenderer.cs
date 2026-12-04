using SkiaSharp;

namespace KrakenMp3.Visuals;

public sealed record VizTheme(float HueBase, float HueRange, float Saturation, SKColor Accent)
{
    // Values from v2 src/shared/uiThemes.js PRESETS.kraken
    public static readonly VizTheme Kraken = new(190, 40, 80, new SKColor(59, 158, 190));
}

public enum VizMode { None, Bars, Mirror, Led, Spectrum, Wave, Circle, Waterfall, Orbital, Phosphor }

/// <summary>
/// SkiaSharp audio visualizers: Bars, Mirror, LED, Spectrum, Wave, Circle,
/// Waterfall, plus Orbital and Phosphor CRT scope.
/// Includes classic Winamp falling peak-hold caps, fast glow accents, and
/// "Bare" opaque mode for OBS chroma/luma key capture.
/// </summary>
public sealed class VisualizerRenderer : IDisposable
{
    private VizMode _mode = VizMode.Bars;
    public VizMode Mode
    {
        get => _mode;
        set
        {
            if (_mode == value) return;
            _mode = value;
            ResetWaterfall();
            ResetPhosphor();
            Array.Clear(_peaks);
        }
    }

    public VizTheme Theme { get; set; } = VizTheme.Kraken;

    private bool _bare;
    public bool Bare
    {
        get => _bare;
        set
        {
            if (_bare == value) return;
            _bare = value;
            ResetWaterfall();
            ResetPhosphor();
        }
    }

    /// <summary>Device pixels per CSS pixel.</summary>
    public float Scale { get; set; } = 1f;

    /// <summary>Classic falling peak-hold caps on Bars, Mirror, and LED.</summary>
    public bool PeakCaps { get; set; } = true;

    /// <summary>Soft glow accents (automatically suppressed in OBS key Bare mode).</summary>
    public bool Glow { get; set; } = true;

    private readonly SKPaint _fill = new() { IsAntialias = false, Style = SKPaintStyle.Fill };
    private readonly SKPaint _stroke = new() { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
    private readonly SKPath _path = new();
    private float[] _ys = [];

    // Falling peak-hold state.
    private float[] _peaks = [];
    private float[] _peakHold = [];
    private float[] _peakVel = [];
    private double _orbitTime;
    private float _bassSmooth;

    public static string Label(VizMode m) => m switch
    {
        VizMode.None => "Off",
        VizMode.Led => "LED",
        _ => m.ToString(),
    };

    /// <summary>Normalized 0..1 bass/kick energy from the lower FFT bins.</summary>
    public static float ComputeBassEnergy(ReadOnlySpan<byte> freq)
    {
        int len = Math.Min(freq.Length, 16);
        if (len <= 2) return 0f;
        float sum = 0f;
        for (int i = 1; i < len; i++) sum += freq[i];
        float avg = sum / ((len - 1) * 255f);
        // Curve slightly so kicks stand out cleanly over quiet pads.
        return Math.Clamp(MathF.Pow(avg, 1.35f) * 1.45f, 0f, 1f);
    }

    private SKColor ThemeColor(int i, int count, float alpha = 0.85f, float lightness = 50f)
    {
        float raw = Theme.HueBase + (float)i / Math.Max(1, count) * Theme.HueRange;
        float hue = ((raw % 360f) + 360f) % 360f;
        return SKColor.FromHsl(hue, Theme.Saturation, lightness, (byte)((_bare ? 1f : alpha) * 255));
    }

    private SKColor PeakColor(int i, int count)
    {
        float raw = Theme.HueBase + (float)i / Math.Max(1, count) * Theme.HueRange;
        float hue = ((raw % 360f) + 360f) % 360f;
        return SKColor.FromHsl(hue, MathF.Min(100f, Theme.Saturation + 10f), 78f, 255);
    }

    private SKColor Accent(float alpha) => Theme.Accent.WithAlpha((byte)((_bare ? 1f : alpha) * 255));

    private void EnsurePeaks(int count)
    {
        if (_peaks.Length == count) return;
        _peaks = new float[count];
        _peakHold = new float[count];
        _peakVel = new float[count];
    }

    private float UpdatePeak(int i, float v, float dt)
    {
        if (v >= _peaks[i])
        {
            _peaks[i] = v;
            _peakHold[i] = 0.26f;
            _peakVel[i] = 0f;
        }
        else if (_peakHold[i] > 0f)
        {
            _peakHold[i] -= dt;
        }
        else
        {
            _peakVel[i] += 1.95f * dt;
            _peaks[i] = MathF.Max(0f, _peaks[i] - _peakVel[i] * dt);
        }
        return _peaks[i];
    }

    /// <summary>Map canvas column x across the musical FFT spectrum (log frequency axis,
    /// ~40 Hz to ~15 kHz — stopping before the MP3 16 kHz brickwall cutoff so the
    /// visualizer fills edge-to-edge with gentle perceptual treble tilt).</summary>
    public static float SampleFrequency(ReadOnlySpan<byte> freq, float x, float width)
    {
        int len = freq.Length;
        if (len < 1) return 0;
        if (width <= 1) return freq[0];
        double t = Math.Clamp(x / (width - 1), 0.0, 1.0);
        // Bin 1..~67% of Nyquist (~15 kHz at 44.1 kHz, ~16 kHz at 48 kHz) avoids the dead ultrasonic zone.
        double maxBin = Math.Max(2.0, (len - 1) * 0.67);
        double pos = Math.Pow(maxBin, t); // 1.0 at t=0 -> maxBin at t=1 (skipping DC bin 0)
        int i0 = Math.Clamp((int)Math.Floor(pos), 0, len - 1);
        int i1 = Math.Min(len - 1, i0 + 1);
        double frac = pos - i0;
        float raw = (float)(freq[i0] * (1 - frac) + freq[i1] * frac);
        // Gentle perceptual treble tilt (+32% toward the upper treble) counters music's natural 1/f rolloff.
        float tilt = 1f + 0.32f * MathF.Pow((float)t, 1.15f);
        return Math.Clamp(raw * tilt, 0f, 255f);
    }

    /// <param name="freq">256 byte frequency bins (getByteFrequencyData).</param>
    /// <param name="wave">512 byte samples, 128 = silence (getByteTimeDomainData).</param>
    /// <param name="dt">Seconds since the previous frame.</param>
    public void Draw(SKCanvas canvas, int w, int h, ReadOnlySpan<byte> freq, ReadOnlySpan<byte> wave, double dt = 1 / 60.0)
    {
        if (w < 1 || h < 1) return;
        float dtf = (float)Math.Clamp(dt <= 0 ? 1 / 60.0 : dt, 0.001, 0.1);
        float bass = ComputeBassEnergy(freq);
        _bassSmooth += (bass - _bassSmooth) * MathF.Min(1f, dtf * (bass > _bassSmooth ? 16f : 6f));
        _orbitTime += dtf * (1f + _bassSmooth * 1.4f);

        switch (_mode)
        {
            case VizMode.Bars: DrawBars(canvas, w, h, freq, 6, dtf); break;
            case VizMode.Mirror: DrawMirror(canvas, w, h, freq, dtf); break;
            case VizMode.Led: DrawLed(canvas, w, h, freq, dtf); break;
            case VizMode.Spectrum: DrawSpectrum(canvas, w, h, freq); break;
            case VizMode.Wave: DrawWave(canvas, w, h, wave.Length > 0 ? wave : freq); break;
            case VizMode.Circle: DrawCircle(canvas, w, h, freq); break;
            case VizMode.Waterfall: DrawWaterfall(canvas, w, h, freq, dtf); break;
            case VizMode.Orbital: DrawOrbital(canvas, w, h, freq); break;
            case VizMode.Phosphor: DrawPhosphor(canvas, w, h, wave.Length > 0 ? wave : freq, dtf); break;
        }
    }

    private void DrawBars(SKCanvas c, int w, int h, ReadOnlySpan<byte> freq, float target, float dt)
    {
        int cols = Math.Max(1, (int)(w / (target * Scale)));
        float barW = (float)w / cols;
        float bw = Math.Max(1, barW - Scale);
        float capH = MathF.Max(2f, 2.5f * Scale);
        EnsurePeaks(cols);
        bool glow = Glow && !_bare;

        for (int i = 0; i < cols; i++)
        {
            float v = SampleFrequency(freq, (i + 0.5f) * barW, w) / 255f;
            float bh = v * h;
            float x = i * barW;

            if (glow && bh > 2f)
            {
                _fill.Color = ThemeColor(i, cols, 0.18f, 62f);
                c.DrawRect(x - Scale, h - bh - 2 * Scale, bw + 2 * Scale, bh + 2 * Scale, _fill);
            }

            if (bh > 0.5f)
            {
                _fill.Color = ThemeColor(i, cols);
                c.DrawRect(x, h - bh, bw, bh, _fill);
                if (glow && bh > capH * 2)
                {
                    _fill.Color = ThemeColor(i, cols, 0.65f, 70f);
                    c.DrawRect(x, h - bh, bw, MathF.Min(capH, bh), _fill);
                }
            }

            if (PeakCaps)
            {
                float pk = UpdatePeak(i, v, dt);
                if (pk > 0.015f)
                {
                    float py = MathF.Max(0f, h - pk * h - capH);
                    _fill.Color = PeakColor(i, cols);
                    c.DrawRect(x, py, bw, capH, _fill);
                }
            }
        }
    }

    private void DrawMirror(SKCanvas c, int w, int h, ReadOnlySpan<byte> freq, float dt)
    {
        int cols = Math.Max(1, (int)(w / (5 * Scale)));
        float barW = (float)w / cols;
        float bw = Math.Max(1, barW - Scale);
        float mid = h / 2f, halfMax = mid - 4 * Scale;
        float capH = MathF.Max(1.5f, 2f * Scale);
        EnsurePeaks(cols);
        bool glow = Glow && !_bare;

        for (int i = 0; i < cols; i++)
        {
            float v = SampleFrequency(freq, (i + 0.5f) * barW, w) / 255f;
            float bh = v * halfMax;
            float x = i * barW;
            if (glow && bh > 2f)
            {
                _fill.Color = ThemeColor(i, cols, 0.16f, 62f);
                c.DrawRect(x - Scale * 0.5f, mid - bh - Scale, bw + Scale, bh * 2 + 2 * Scale, _fill);
            }
            if (bh > 0.5f)
            {
                _fill.Color = ThemeColor(i, cols);
                c.DrawRect(x, mid - bh, bw, bh, _fill);
                c.DrawRect(x, mid, bw, bh, _fill);
            }
            if (PeakCaps)
            {
                float pk = UpdatePeak(i, v, dt);
                if (pk > 0.015f)
                {
                    float pOff = pk * halfMax;
                    _fill.Color = PeakColor(i, cols);
                    c.DrawRect(x, mid - pOff - capH, bw, capH, _fill);
                    c.DrawRect(x, mid + pOff, bw, capH, _fill);
                }
            }
        }
    }

    private void DrawLed(SKCanvas c, int w, int h, ReadOnlySpan<byte> freq, float dt)
    {
        const int segments = 12;
        int cols = Math.Max(1, (int)(w / (8 * Scale)));
        float colW = (float)w / cols, segH = (float)h / segments, g = Scale;
        var off = SKColor.FromHsl(Theme.HueBase, Theme.Saturation, 24, (byte)(0.32 * 255));
        EnsurePeaks(cols);

        for (int i = 0; i < cols; i++)
        {
            float v = SampleFrequency(freq, (i + 0.5f) * colW, w) / 255f;
            int lit = (int)(v * segments);
            int peakSeg = PeakCaps ? (int)MathF.Floor(UpdatePeak(i, v, dt) * (segments - 0.01f)) : -1;
            for (int s = 0; s < segments; s++)
            {
                bool on = s < lit;
                bool isPeak = PeakCaps && peakSeg > 0 && s == peakSeg && !on;
                if (!on && !isPeak && _bare) continue;
                _fill.Color = isPeak
                    ? PeakColor(i, cols)
                    : on
                        ? ThemeColor(i, cols, 0.88f, 48f + (s / (float)segments) * 16f)
                        : off;
                float y = h - (s + 1) * segH;
                c.DrawRect(i * colW + g, y + g, MathF.Max(1f, colW - 2 * g), MathF.Max(1f, segH - 2 * g), _fill);
            }
        }
    }

    private void DrawSpectrum(SKCanvas c, int w, int h, ReadOnlySpan<byte> freq)
    {
        if (_ys.Length < w) _ys = new float[w];
        for (int x = 0; x < w; x++) _ys[x] = h - SampleFrequency(freq, x, w) / 255f * h * 0.92f;
        _path.Reset();
        _path.MoveTo(0, h);
        for (int x = 0; x < w; x++) _path.LineTo(x, _ys[x]);
        _path.LineTo(w, h);
        _path.Close();
        if (_bare)
        {
            _fill.Shader = null;
            _fill.Color = Theme.Accent;
        }
        else
        {
            _fill.Color = SKColors.White;
            _fill.Shader = SKShader.CreateLinearGradient(new SKPoint(0, 0), new SKPoint(0, h),
                [Theme.Accent.WithAlpha((byte)(0.58 * 255)), Theme.Accent.WithAlpha((byte)(0.03 * 255))],
                SKShaderTileMode.Clamp);
        }
        _fill.IsAntialias = true;
        c.DrawPath(_path, _fill);
        _fill.Shader?.Dispose();
        _fill.Shader = null;
        _fill.IsAntialias = false;

        _path.Reset();
        for (int x = 0; x < w; x++) { if (x == 0) _path.MoveTo(x, _ys[x]); else _path.LineTo(x, _ys[x]); }
        if (Glow && !_bare)
        {
            _stroke.StrokeWidth = 6 * Scale;
            _stroke.Color = Accent(0.22f);
            c.DrawPath(_path, _stroke);
        }
        _stroke.StrokeWidth = 2 * Scale;
        _stroke.Color = Accent(0.95f);
        c.DrawPath(_path, _stroke);
    }

    private void DrawWave(SKCanvas c, int w, int h, ReadOnlySpan<byte> data)
    {
        int n = data.Length;
        if (n < 2) return;
        float slice = (float)w / n, mid = h / 2f;
        _path.Reset();
        for (int i = 0; i < n; i++)
        {
            float v = data[i] / 128f;
            float y = mid + (v - 1) * mid * 0.9f;
            if (i == 0) _path.MoveTo(0, y); else _path.LineTo(i * slice, y);
        }
        if (Glow && !_bare)
        {
            _stroke.StrokeWidth = 6 * Scale;
            _stroke.Color = Accent(0.22f);
            c.DrawPath(_path, _stroke);
        }
        _stroke.StrokeWidth = 2 * Scale;
        _stroke.Color = Accent(0.92f);
        c.DrawPath(_path, _stroke);
    }

    /// <summary>Log-frequency symmetric ring so the full circle dances evenly.</summary>
    private void DrawCircle(SKCanvas c, int w, int h, ReadOnlySpan<byte> freq)
    {
        float cx = w / 2f, cy = h / 2f;
        float minDim = Math.Min(w, h);
        float radius = minDim * (0.20f + _bassSmooth * 0.035f);
        float maxBar = minDim * 0.24f;
        const int spokes = 96;
        int half = spokes / 2;
        bool glow = Glow && !_bare;

        if (glow)
        {
            _stroke.StrokeWidth = 4.5f * Scale;
            _stroke.Color = Accent(0.18f + _bassSmooth * 0.16f);
            c.DrawCircle(cx, cy, radius, _stroke);
        }

        _stroke.StrokeWidth = MathF.Max(1.5f, 2.2f * Scale);
        for (int i = 0; i < spokes; i++)
        {
            // Mirror log-frequency bins symmetrically across left and right halves.
            int mir = i < half ? i : (spokes - 1 - i);
            float v = SampleFrequency(freq, mir, half) / 255f;
            double a = (double)i / spokes * Math.PI * 2 - Math.PI / 2;
            float bar = v * maxBar;
            float cos = (float)Math.Cos(a), sin = (float)Math.Sin(a);
            _stroke.Color = ThemeColor(mir, half, 0.85f, 52f + v * 16f);
            c.DrawLine(cx + cos * radius, cy + sin * radius, cx + cos * (radius + bar), cy + sin * (radius + bar), _stroke);
        }

        if (!_bare)
        {
            _fill.Color = Theme.Accent.WithAlpha((byte)((0.10f + _bassSmooth * 0.14f) * 255));
            _fill.IsAntialias = true;
            c.DrawCircle(cx, cy, radius * 0.42f, _fill);
            _fill.IsAntialias = false;
        }
    }

    /// <summary>Bioluminescent orbital frequency rings &amp; orbiting spectral motes.</summary>
    private void DrawOrbital(SKCanvas c, int w, int h, ReadOnlySpan<byte> freq)
    {
        float cx = w / 2f, cy = h / 2f;
        float minDim = Math.Min(w, h);
        float baseR = minDim * (0.25f + _bassSmooth * 0.045f);
        float maxOut = minDim * 0.19f;
        bool glow = Glow && !_bare;

        // Ambient bass sonar rings.
        if (!_bare)
        {
            _stroke.StrokeWidth = 1.2f * Scale;
            _stroke.Color = Accent(0.16f + _bassSmooth * 0.18f);
            c.DrawCircle(cx, cy, baseR * 0.72f, _stroke);
            c.DrawCircle(cx, cy, baseR * 1.38f, _stroke);
        }

        // Flowing closed spline waveform ring modulated by log-frequency spectrum.
        const int pts = 72;
        int half = pts / 2;
        _path.Reset();
        for (int i = 0; i <= pts; i++)
        {
            int idx = i % pts;
            int mir = idx < half ? idx : (pts - 1 - idx);
            float v = SampleFrequency(freq, mir, half) / 255f;
            float angle = (float)idx / pts * MathF.PI * 2f + (float)(_orbitTime * 0.25);
            float r = baseR + v * maxOut;
            float px = cx + MathF.Cos(angle) * r;
            float py = cy + MathF.Sin(angle) * r;
            if (i == 0) _path.MoveTo(px, py); else _path.LineTo(px, py);
        }
        _path.Close();

        if (glow)
        {
            _stroke.StrokeWidth = 7f * Scale;
            _stroke.Color = Accent(0.20f);
            c.DrawPath(_path, _stroke);
        }
        _stroke.StrokeWidth = 2.2f * Scale;
        _stroke.Color = ThemeColor(0, 1, 0.92f, 62f);
        c.DrawPath(_path, _stroke);

        // Counter-rotating inner frequency ticks.
        const int ticks = 36;
        _stroke.StrokeWidth = 2f * Scale;
        for (int i = 0; i < ticks; i++)
        {
            float v = SampleFrequency(freq, i, ticks) / 255f;
            if (v < 0.04f && _bare) continue;
            float a = (float)i / ticks * MathF.PI * 2f - (float)(_orbitTime * 0.4);
            float r0 = baseR * 0.88f;
            float r1 = r0 - v * (baseR * 0.45f);
            float cos = MathF.Cos(a), sin = MathF.Sin(a);
            _stroke.Color = ThemeColor(i, ticks, 0.78f, 56f);
            c.DrawLine(cx + cos * r0, cy + sin * r0, cx + cos * r1, cy + sin * r1, _stroke);
        }

        // Orbiting bioluminescent motes.
        const int motes = 10;
        _fill.IsAntialias = true;
        for (int i = 0; i < motes; i++)
        {
            float v = SampleFrequency(freq, i, motes) / 255f;
            float a = (float)i / motes * MathF.PI * 2f + (float)(_orbitTime * (0.65 + (i % 3) * 0.2));
            float r = baseR * (1.12f + (i % 2) * 0.24f) + v * maxOut * 0.6f;
            float mx = cx + MathF.Cos(a) * r;
            float my = cy + MathF.Sin(a) * r;
            float sz = (2.2f + v * 3.8f) * Scale;
            if (glow)
            {
                _fill.Color = ThemeColor(i, motes, 0.28f, 65f);
                c.DrawCircle(mx, my, sz * 2.4f, _fill);
            }
            _fill.Color = PeakColor(i, motes);
            c.DrawCircle(mx, my, sz, _fill);
        }
        _fill.IsAntialias = false;
    }

    // ------------------------------------------------------------ phosphor CRT scope

    private SKSurface? _phosphor;
    private int _phW, _phH;
    private readonly SKPaint _fadePaint = new() { Style = SKPaintStyle.Fill };

    public void ResetPhosphor()
    {
        _phosphor?.Dispose();
        _phosphor = null;
        _phW = _phH = 0;
    }

    /// <summary>Retro CRT oscilloscope with glowing persistence trails.</summary>
    private void DrawPhosphor(SKCanvas c, int w, int h, ReadOnlySpan<byte> data, float dt)
    {
        if (_bare)
        {
            // Key-safe solid scope without translucent trails.
            DrawWave(c, w, h, data);
            return;
        }

        if (_phosphor == null || _phW != w || _phH != h)
        {
            ResetPhosphor();
            _phosphor = SKSurface.Create(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Premul));
            _phosphor?.Canvas.Clear(SKColors.Transparent);
            _phW = w; _phH = h;
        }
        if (_phosphor == null) { DrawWave(c, w, h, data); return; }

        var pc = _phosphor.Canvas;
        // Fade previous traces smoothly using DstOut alpha decay.
        byte fade = (byte)Math.Clamp(dt * 420f, 10f, 90f);
        _fadePaint.BlendMode = SKBlendMode.DstOut;
        _fadePaint.Color = new SKColor(0, 0, 0, fade);
        pc.DrawRect(0, 0, w, h, _fadePaint);
        _fadePaint.BlendMode = SKBlendMode.SrcOver;

        int n = data.Length;
        if (n >= 2)
        {
            float slice = (float)w / (n - 1), mid = h / 2f;
            _path.Reset();
            for (int i = 0; i < n; i++)
            {
                float v = data[i] / 128f;
                float y = mid + (v - 1f) * mid * 0.86f;
                if (i == 0) _path.MoveTo(0, y); else _path.LineTo(i * slice, y);
            }

            if (Glow)
            {
                _stroke.StrokeWidth = 7.5f * Scale;
                _stroke.Color = Theme.Accent.WithAlpha(55);
                pc.DrawPath(_path, _stroke);
                _stroke.StrokeWidth = 3.5f * Scale;
                _stroke.Color = Theme.Accent.WithAlpha(140);
                pc.DrawPath(_path, _stroke);
            }
            _stroke.StrokeWidth = 1.6f * Scale;
            _stroke.Color = PeakColor(0, 1);
            pc.DrawPath(_path, _stroke);
        }

        // Subtle CRT reticle grid behind the phosphor buffer.
        _stroke.StrokeWidth = MathF.Max(1f, Scale * 0.75f);
        _stroke.Color = Theme.Accent.WithAlpha(24);
        c.DrawLine(0, h / 2f, w, h / 2f, _stroke);
        c.DrawLine(w / 2f, 0, w / 2f, h, _stroke);

        using var snap = _phosphor.Snapshot();
        c.DrawImage(snap, 0, 0);
    }

    // ------------------------------------------------------------ waterfall

    private SKBitmap? _wf;
    private double _wfCarry;

    public void ResetWaterfall()
    {
        _wf?.Dispose();
        _wf = null;
        _wfCarry = 0;
    }

    /// <summary>Scrolls down one row per 1/60 s (as v2 at 60 fps), newest on top.</summary>
    private unsafe void DrawWaterfall(SKCanvas c, int w, int h, ReadOnlySpan<byte> freq, double dt)
    {
        if (_wf == null || _wf.Width != w || _wf.Height != h)
        {
            ResetWaterfall();
            _wf = new SKBitmap(new SKImageInfo(w, h, SKColorType.Bgra8888, SKAlphaType.Unpremul));
            _wf.Erase(_bare ? SKColors.Transparent : new SKColor(6, 12, 20));
        }
        _wfCarry += Math.Clamp(dt, 0, 0.25) * 60 * Math.Max(1f, Scale);
        int rows = (int)_wfCarry;
        _wfCarry -= rows;
        if (rows > 0)
        {
            rows = Math.Min(rows, h);
            byte* px = (byte*)_wf.GetPixels();
            int stride = _wf.RowBytes;
            Buffer.MemoryCopy(px, px + rows * stride, (long)(h - rows) * stride, (long)(h - rows) * stride);
            var acc = Theme.Accent;
            for (int x = 0; x < w; x++)
            {
                float v = SampleFrequency(freq, x, w) / 255f;
                byte r = (byte)Math.Min(255, acc.Red * v + 20), g = (byte)Math.Min(255, acc.Green * v + 30), b = (byte)Math.Min(255, acc.Blue * v + 40);
                byte a = _bare ? (v > 0.02f ? (byte)255 : (byte)0) : (byte)(180 + v * 75);
                for (int y = 0; y < rows; y++)
                {
                    byte* p = px + y * stride + x * 4;
                    p[0] = b; p[1] = g; p[2] = r; p[3] = a;
                }
            }
            _wf.NotifyPixelsChanged();
        }
        c.DrawBitmap(_wf, 0, 0);
    }

    public void Dispose()
    {
        ResetWaterfall();
        ResetPhosphor();
        _fill.Dispose();
        _stroke.Dispose();
        _fadePaint.Dispose();
        _path.Dispose();
    }
}
