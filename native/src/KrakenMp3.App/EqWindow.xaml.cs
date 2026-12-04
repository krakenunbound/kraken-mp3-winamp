using System.Globalization;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Input;
using KrakenMp3.Audio;
using KrakenMp3.Core;
using SkiaSharp;
using SkiaSharp.Views.Desktop;

namespace KrakenMp3.App;

/// <summary>
/// 10-band equalizer with preamp and presets (v2 values). Any manual change
/// switches to "Custom", which remembers that curve for later.
/// </summary>
public partial class EqWindow : Window
{
    private readonly MainWindow _host;
    private readonly Player _player;
    private readonly AppSettings _settings;
    private readonly Slider[] _bands = new Slider[Equalizer.Frequencies.Length];
    private bool _updating;

    public static readonly string[] PresetOrder = ["flat", "rock", "pop", "jazz", "classical", "bass-boost"];

    public EqWindow(MainWindow host, Player player, AppSettings settings)
    {
        _host = host;
        _player = player;
        _settings = settings;
        InitializeComponent();

        var style = (Style)FindResource("EqSlider");
        var labelStyle = (Style)FindResource("BandLabel");
        for (int i = 0; i < _bands.Length; i++)
        {
            int band = i;
            var f = Equalizer.Frequencies[i];
            var s = new Slider { Style = style, Margin = new Thickness(3, 0, 3, 0), ToolTip = Hz(f) };
            s.ValueChanged += (_, e) => { if (!_updating) OnBandChanged(band, (float)e.NewValue); };
            s.MouseDoubleClick += (_, _) => s.Value = 0;
            _bands[i] = s;
            var col = new StackPanel();
            col.Children.Add(s);
            col.Children.Add(new TextBlock { Text = f >= 1000 ? $"{f / 1000:0}K" : f.ToString("0", CultureInfo.InvariantCulture), Style = labelStyle });
            Bands.Items.Add(col);
        }
        PreampSlider.ValueChanged += (_, e) => { if (!_updating) OnPreampChanged((float)e.NewValue); };
        PreampSlider.MouseDoubleClick += (_, _) => PreampSlider.Value = 0;
        CurveCanvas.PaintSurface += OnCurvePaint;
        CurveCanvas.MouseLeftButtonDown += OnCurveMouseDown;
        CurveCanvas.MouseMove += OnCurveMouseMove;
        CurveCanvas.MouseLeftButtonUp += (_, _) => CurveCanvas.ReleaseMouseCapture();
        PreviewKeyDown += (_, e) => _host.HandleKey(e, inList: false);
        Refresh();
    }

    private static string Hz(float f) => f >= 1000 ? $"{f / 1000:0.#} kHz" : $"{f:0} Hz";

    public static string PresetLabel(string name) => name switch
    {
        "bass-boost" => "Bass Boost",
        "custom" => "Custom",
        _ => CultureInfo.InvariantCulture.TextInfo.ToTitleCase(name),
    };

    /// <summary>Pulls the current EQ state into the controls.</summary>
    public void Refresh()
    {
        _updating = true;
        for (int i = 0; i < _bands.Length; i++)
        {
            _bands[i].Value = _player.GetEqBand(i);
            _bands[i].ToolTip = $"{Hz(Equalizer.Frequencies[i])}: {Db(_player.GetEqBand(i))}";
        }
        PreampSlider.Value = _player.EqPreamp;
        _updating = false;
        OnButton.Tag = _player.EqEnabled ? "active" : null;
        OnButton.Content = _player.EqEnabled ? "ON" : "OFF";
        AutoButton.Tag = _settings.EqAuto ? "active" : null;
        PresetText.Text = _settings.EqAuto ? "AUTO" : PresetLabel(_settings.EqPreset).ToUpperInvariant();
        ReadoutText.Text = _settings.EqAuto
            ? (_player.IsPlaying ? $"AUTO · {Db(_player.EqPreamp)}" : "AUTO · STANDBY")
            : $"{Db(_player.EqPreamp)} preamp";
        CurveCanvas.InvalidateVisual();
    }

    private static string Db(float v) => (v > 0 ? "+" : v < 0 ? "−" : "") + Math.Abs(v).ToString("0.#", CultureInfo.InvariantCulture) + " dB";

    private void OnBandChanged(int band, float db)
    {
        _player.SetEqBand(band, db);
        MarkCustom();
        ReadoutText.Text = $"{Hz(Equalizer.Frequencies[band])} {Db(db)}";
        _bands[band].ToolTip = $"{Hz(Equalizer.Frequencies[band])}: {Db(db)}";
    }

    private void OnPreampChanged(float db)
    {
        _player.SetEqPreamp(db);
        MarkCustom();
        ReadoutText.Text = $"{Db(db)} preamp";
    }

    /// <summary>A hand edit: switch to Custom (turning the EQ on, as moving a
    /// lever implies wanting to hear it) and remember the curve.</summary>
    private void MarkCustom()
    {
        if (_settings.EqAuto)
        {
            _settings.EqAuto = false;
            AutoButton.Tag = null;
        }
        _settings.EqPreset = "custom";
        for (int i = 0; i < _bands.Length; i++) _settings.EqCustomBands[i] = _player.GetEqBand(i);
        _settings.EqCustomPreamp = _player.EqPreamp;
        if (!_player.EqEnabled) _player.EqEnabled = true;
        OnButton.Tag = "active";
        OnButton.Content = "ON";
        PresetText.Text = "CUSTOM";
        _host.EqChanged();
    }

    public void ApplyPreset(string name)
    {
        _settings.EqAuto = false;
        if (name == "custom")
        {
            for (int i = 0; i < _bands.Length; i++) _player.SetEqBand(i, _settings.EqCustomBands[i]);
            _player.SetEqPreamp(_settings.EqCustomPreamp);
        }
        else
        {
            _player.ApplyEqPreset(name);
            _player.SetEqPreamp(0);
        }
        _settings.EqPreset = name;
        Refresh();
        _host.EqChanged();
    }

    private void On_Click(object sender, RoutedEventArgs e)
    {
        _player.EqEnabled = !_player.EqEnabled;
        if (!_player.EqEnabled) _settings.EqAuto = false;
        Refresh();
        _host.EqChanged();
    }

    private void Auto_Click(object sender, RoutedEventArgs e) => _host.SetEqAuto(!_settings.EqAuto);

    private void Reset_Click(object sender, RoutedEventArgs e) => ApplyPreset("flat");

    private void Preset_Click(object sender, RoutedEventArgs e)
    {
        var menu = new ContextMenu { PlacementTarget = PresetButton, Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom };
        foreach (var name in PresetOrder.Append("custom"))
        {
            var mi = new MenuItem { Header = PresetLabel(name), IsCheckable = true, IsChecked = _settings.EqPreset == name };
            mi.Click += (_, _) => ApplyPreset(name);
            menu.Items.Add(mi);
        }
        menu.IsOpen = true;
    }

    private void TitleBar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ButtonState == MouseButtonState.Pressed && e.OriginalSource is not Button) DragMove();
    }

    private void Close_Click(object sender, RoutedEventArgs e) => _host.SetEqVisible(false);

    // ===================================================== live EQ curve

    private void OnCurveMouseDown(object sender, MouseButtonEventArgs e)
    {
        CurveCanvas.CaptureMouse();
        SculptBandAt(e.GetPosition(CurveCanvas));
    }

    private void OnCurveMouseMove(object sender, MouseEventArgs e)
    {
        if (e.LeftButton == MouseButtonState.Pressed && CurveCanvas.IsMouseCaptured)
            SculptBandAt(e.GetPosition(CurveCanvas));
    }

    private void SculptBandAt(Point pt)
    {
        double w = CurveCanvas.ActualWidth, h = CurveCanvas.ActualHeight;
        if (w <= 10 || h <= 6) return;
        double padX = 14;
        double t = Math.Clamp((pt.X - padX) / Math.Max(1, w - 2 * padX), 0, 1);
        int band = Math.Clamp((int)Math.Round(t * (_bands.Length - 1)), 0, _bands.Length - 1);
        double db = Math.Clamp((0.5 - pt.Y / h) * 24.0, -12.0, 12.0);
        db = Math.Round(db * 2.0) / 2.0; // snap to 0.5 dB like the sliders
        _bands[band].Value = db;
    }

    private void OnCurvePaint(object? sender, SKPaintSurfaceEventArgs e)
    {
        var c = e.Surface.Canvas;
        int w = e.Info.Width, h = e.Info.Height;
        if (w < 4 || h < 4) return;
        float scale = CurveCanvas.ActualWidth > 0 ? (float)(w / CurveCanvas.ActualWidth) : 1f;

        var th = _host.CurrentTheme;
        var bg = new SKColor(th.LcdBg.R, th.LcdBg.G, th.LcdBg.B);
        var accent = new SKColor(th.Accent.R, th.Accent.G, th.Accent.B);
        var lcd = new SKColor(th.Lcd.R, th.Lcd.G, th.Lcd.B);
        var dim = new SKColor(th.BevelLight.R, th.BevelLight.G, th.BevelLight.B, 90);
        c.Clear(bg);

        float padX = 14f * scale, padY = 5f * scale;
        float usableW = MathF.Max(1f, w - 2f * padX);
        float midY = h * 0.5f;
        float halfH = MathF.Max(1f, midY - padY);

        using var gridPaint = new SKPaint { Color = dim, StrokeWidth = MathF.Max(1f, scale * 0.8f), IsAntialias = false };
        // 0 dB center line + +6 / -6 dB guide lines.
        c.DrawLine(0, midY, w, midY, gridPaint);
        gridPaint.Color = dim.WithAlpha(42);
        c.DrawLine(0, midY - halfH * 0.5f, w, midY - halfH * 0.5f, gridPaint);
        c.DrawLine(0, midY + halfH * 0.5f, w, midY + halfH * 0.5f, gridPaint);

        int n = _bands.Length;
        var pts = new SKPoint[n];
        float preOffset = _player.EqPreamp * 0.25f; // subtle visual shift for preamp
        for (int i = 0; i < n; i++)
        {
            float x = padX + (float)i / (n - 1) * usableW;
            float db = Math.Clamp(_player.GetEqBand(i) + preOffset, -12f, 12f);
            float y = midY - (db / 12f) * halfH;
            pts[i] = new SKPoint(x, y);
            c.DrawLine(x, padY * 0.5f, x, h - padY * 0.5f, gridPaint);
        }

        // Smooth Catmull-Rom spline through all 10 frequency bands.
        using var curve = new SKPath();
        curve.MoveTo(pts[0]);
        for (int i = 0; i < n - 1; i++)
        {
            var p0 = pts[Math.Max(0, i - 1)];
            var p1 = pts[i];
            var p2 = pts[i + 1];
            var p3 = pts[Math.Min(n - 1, i + 2)];
            var cp1 = new SKPoint(p1.X + (p2.X - p0.X) / 6f, p1.Y + (p2.Y - p0.Y) / 6f);
            var cp2 = new SKPoint(p2.X - (p3.X - p1.X) / 6f, p2.Y - (p3.Y - p1.Y) / 6f);
            curve.CubicTo(cp1, cp2, p2);
        }

        bool on = _player.EqEnabled;
        byte alphaScale = on ? (byte)255 : (byte)95;

        // Translucent fill between the curve and the 0 dB line.
        using var fillPath = new SKPath(curve);
        fillPath.LineTo(pts[^1].X, midY);
        fillPath.LineTo(pts[0].X, midY);
        fillPath.Close();
        using var fillPaint = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill };
        fillPaint.Color = accent.WithAlpha((byte)(on ? 68 : 26));
        c.DrawPath(fillPath, fillPaint);

        // Glowing stroke + sharp core line.
        using var stroke = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Stroke, StrokeCap = SKStrokeCap.Round };
        if (on)
        {
            stroke.StrokeWidth = 5f * scale;
            stroke.Color = accent.WithAlpha(75);
            c.DrawPath(curve, stroke);
        }
        stroke.StrokeWidth = 1.8f * scale;
        stroke.Color = (on ? lcd : accent).WithAlpha(alphaScale);
        c.DrawPath(curve, stroke);

        // Node dots for each band.
        using var dot = new SKPaint { IsAntialias = true, Style = SKPaintStyle.Fill, Color = (on ? lcd : accent).WithAlpha(alphaScale) };
        float r = 2.2f * scale;
        foreach (var pt in pts) c.DrawCircle(pt, r, dot);
    }
}
