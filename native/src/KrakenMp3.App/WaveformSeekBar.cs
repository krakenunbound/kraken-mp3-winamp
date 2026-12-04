using System.Windows;
using System.Windows.Input;
using SkiaSharp;
using SkiaSharp.Views.Desktop;
using SkiaSharp.Views.WPF;

namespace KrakenMp3.App;

/// <summary>
/// Interactive SkiaSharp waveform seekbar: displays the current track's
/// mirrored audio waveform lit in the active theme's accent up to the playhead,
/// with smooth drag-scrubbing and a floating hover timestamp preview.
/// </summary>
public sealed class WaveformSeekBar : SKElement
{
    private float[]? _peaks;
    private double _maximum = 1.0;
    private double _value;
    private double _dragValue;
    private double _hoverFrac = -1;
    private bool _dragging;

    private SKColor _bg = new(6, 14, 20);
    private SKColor _accent = new(59, 158, 190);
    private SKColor _accentBright = new(79, 200, 232);
    private SKColor _lcd = new(60, 224, 248);
    private SKColor _dim = new(42, 64, 96);

    public event Action<double>? SeekCommitted;

    public bool IsSeeking => _dragging;

    public double Maximum
    {
        get => _maximum;
        set
        {
            double v = Math.Max(0.001, value);
            if (Math.Abs(_maximum - v) < 0.0001) return;
            _maximum = v;
            InvalidateVisual();
        }
    }

    public double Value
    {
        get => _dragging ? _dragValue : _value;
        set
        {
            double v = Math.Clamp(value, 0, _maximum);
            if (!_dragging && Math.Abs(_value - v) > 0.02)
            {
                _value = v;
                InvalidateVisual();
            }
        }
    }

    public WaveformSeekBar()
    {
        Cursor = Cursors.Hand;
        MouseLeftButtonDown += OnMouseDown;
        MouseMove += OnMouseMove;
        MouseLeftButtonUp += OnMouseUp;
        MouseLeave += (_, _) => { _hoverFrac = -1; InvalidateVisual(); };
        LostMouseCapture += (_, _) => { if (_dragging) { _dragging = false; InvalidateVisual(); } };
    }

    public void SetPeaks(float[]? peaks)
    {
        _peaks = peaks;
        InvalidateVisual();
    }

    public void SetTheme(ThemePreset th)
    {
        _bg = new SKColor(th.LcdBg.R, th.LcdBg.G, th.LcdBg.B);
        _accent = new SKColor(th.Accent.R, th.Accent.G, th.Accent.B);
        _accentBright = new SKColor(th.AccentBright.R, th.AccentBright.G, th.AccentBright.B);
        _lcd = new SKColor(th.Lcd.R, th.Lcd.G, th.Lcd.B);
        _dim = new SKColor(th.BevelLight.R, th.BevelLight.G, th.BevelLight.B);
        InvalidateVisual();
    }

    private double FracAt(MouseEventArgs e) =>
        ActualWidth > 1 ? Math.Clamp(e.GetPosition(this).X / ActualWidth, 0, 1) : 0;

    private void OnMouseDown(object sender, MouseButtonEventArgs e)
    {
        _dragging = true;
        _hoverFrac = FracAt(e);
        _dragValue = _hoverFrac * _maximum;
        CaptureMouse();
        InvalidateVisual();
        e.Handled = true;
    }

    private void OnMouseMove(object sender, MouseEventArgs e)
    {
        _hoverFrac = FracAt(e);
        if (_dragging) _dragValue = _hoverFrac * _maximum;
        InvalidateVisual();
    }

    private void OnMouseUp(object sender, MouseButtonEventArgs e)
    {
        if (!_dragging) return;
        _hoverFrac = FracAt(e);
        _dragValue = _hoverFrac * _maximum;
        _value = _dragValue;
        _dragging = false;
        ReleaseMouseCapture();
        InvalidateVisual();
        SeekCommitted?.Invoke(_value);
        e.Handled = true;
    }

    protected override void OnPaintSurface(SKPaintSurfaceEventArgs e)
    {
        base.OnPaintSurface(e);
        var c = e.Surface.Canvas;
        int w = e.Info.Width, h = e.Info.Height;
        if (w < 4 || h < 4) return;
        float scale = ActualWidth > 0 ? (float)(w / ActualWidth) : 1f;

        c.Clear(_bg);

        double shownVal = _dragging ? _dragValue : _value;
        float progress = _maximum > 0 ? (float)Math.Clamp(shownVal / _maximum, 0, 1) : 0f;
        float playX = progress * w;
        float midY = h * 0.5f;

        using var paint = new SKPaint { IsAntialias = false, Style = SKPaintStyle.Fill };

        // Subtle center groove line.
        paint.Color = _dim.WithAlpha(65);
        c.DrawRect(0, midY - 0.5f * scale, w, MathF.Max(1f, scale), paint);

        if (_peaks is { Length: > 0 })
        {
            int count = _peaks.Length;
            float colW = (float)w / count;
            float barW = MathF.Max(1f, colW - MathF.Max(1f, 0.9f * scale));
            float maxHalf = midY - 2f * scale;

            for (int i = 0; i < count; i++)
            {
                float x = i * colW;
                float cx = x + barW * 0.5f;
                float amp = _peaks[i] * maxHalf;
                bool played = cx <= playX;
                bool inHover = _hoverFrac >= 0 && ((cx > playX && cx <= _hoverFrac * w) || (cx < playX && cx >= _hoverFrac * w));

                if (played)
                    paint.Color = i % 2 == 0 ? _accentBright : _accent;
                else if (inHover)
                    paint.Color = _accent.WithAlpha(130);
                else
                    paint.Color = _dim.WithAlpha(135);

                c.DrawRect(x, midY - amp, barW, MathF.Max(2f, amp * 2f), paint);
            }
        }
        else
        {
            // Fallback clean track bar while waveform scans or when idle.
            float barH = 4f * scale;
            paint.Color = _dim.WithAlpha(90);
            c.DrawRect(0, midY - barH * 0.5f, w, barH, paint);
            paint.Color = _accent;
            c.DrawRect(0, midY - barH * 0.5f, playX, barH, paint);
        }

        // Crisp glowing playhead cursor.
        paint.Color = _lcd.WithAlpha(90);
        c.DrawRect(playX - 2f * scale, 0, 4f * scale, h, paint);
        paint.Color = _lcd;
        c.DrawRect(playX - 0.8f * scale, 0, MathF.Max(1.6f, 1.6f * scale), h, paint);

        // Floating hover / scrub timestamp badge.
        if (_hoverFrac >= 0 && _maximum > 1)
        {
            float hx = (float)(_hoverFrac * w);
            paint.Color = SKColors.White.WithAlpha(140);
            c.DrawRect(hx - 0.5f * scale, 0, MathF.Max(1f, scale), h, paint);

            string stamp = PlaylistRow.FormatTime(TimeSpan.FromSeconds(_hoverFrac * _maximum));
            using var tp = new SKPaint
            {
                IsAntialias = true,
                Color = _lcd,
                TextSize = 9.5f * scale,
                Typeface = SKTypeface.FromFamilyName("Consolas", SKFontStyle.Bold),
            };
            float tw = tp.MeasureText(stamp);
            float padX = 4f * scale;
            float boxW = tw + padX * 2f;
            float boxH = 13f * scale;
            float bx = Math.Clamp(hx - boxW * 0.5f, 2f * scale, Math.Max(2f * scale, w - boxW - 2f * scale));
            float by = Math.Max(1f * scale, (h - boxH) * 0.5f);

            paint.Color = _bg.WithAlpha(235);
            c.DrawRect(bx, by, boxW, boxH, paint);
            using var border = new SKPaint { Style = SKPaintStyle.Stroke, StrokeWidth = MathF.Max(1f, scale), Color = _accent };
            c.DrawRect(bx, by, boxW, boxH, border);
            c.DrawText(stamp, bx + padX, by + boxH - 3f * scale, tp);
        }
    }
}
