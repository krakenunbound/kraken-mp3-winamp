namespace KrakenMp3.Audio;

/// <summary>
/// Live dynamic Auto EQ: reads the current 256-bin FFT spectrum and gently
/// guides the 10 EQ bands toward a warm, balanced perceptual tonal curve
/// (like a slow studio dynamic mastering EQ) with anti-clipping preamp
/// compensation.
///
/// Uses a slow ~2.5 s glide, bounded gains (−4.5…+5.5 dB), neighbor curve
/// smoothing, and a silence gate so quiet intros/outros never boost noise.
/// </summary>
public sealed class AutoEqualizer
{
    // Musical relative target shape across the 10 bands (31 Hz .. 16 kHz) relative
    // to each track's mean active energy: warm sub/bass, un-muddy low-mids,
    // clear vocals/presence, natural high-frequency rolloff (prevents 16 kHz hiss).
    private static readonly float[] TargetRel =
    [
        +0.11f, // 31 Hz
        +0.10f, // 62 Hz
        +0.05f, // 125 Hz
        +0.00f, // 250 Hz
        -0.02f, // 500 Hz
        -0.01f, // 1 kHz
        +0.02f, // 2 kHz
        +0.03f, // 4 kHz
        -0.05f, // 8 kHz
        -0.23f, // 16 kHz
    ];

    private const float MinDb = -4.5f;
    private const float MaxDb = 5.5f;
    private const float SilenceThreshold = 0.08f;

    private readonly float[] _work = new float[10];
    private readonly float[] _smoothed = new float[10];
    private float _preamp;

    public void Reset()
    {
        Array.Clear(_work);
        Array.Clear(_smoothed);
        _preamp = 0f;
    }

    /// <summary>
    /// Advances Auto EQ by <paramref name="dtSeconds"/> from the live FFT spectrum.
    /// Returns true if bands changed (false during silence/pause).
    /// </summary>
    public bool Step(ReadOnlySpan<byte> spectrum, int sampleRate, float[] bands, out float preampDb, float dtSeconds)
    {
        preampDb = _preamp;
        if (spectrum.Length < 32 || bands.Length < 10) return false;
        if (sampleRate <= 0) sampleRate = 44100;
        float dt = Math.Clamp(dtSeconds, 0.01f, 0.5f);
        float binHz = sampleRate / (float)SpectrumAnalyzer.FftSize;

        // 1. Measure energy in each of the 10 EQ bands.
        float meanSum = 0f;
        for (int b = 0; b < 10; b++)
        {
            float fc = Equalizer.Frequencies[b];
            float fLo = fc * 0.707f, fHi = fc * 1.414f;
            int iLo = Math.Clamp((int)MathF.Floor(fLo / binHz), 1, spectrum.Length - 1);
            int iHi = Math.Clamp((int)MathF.Ceiling(fHi / binHz), iLo, spectrum.Length - 1);
            float sum = 0f;
            for (int k = iLo; k <= iHi; k++) sum += spectrum[k];
            float lv = sum / ((iHi - iLo + 1) * 255f);
            _work[b] = lv;
            if (b < 9) meanSum += lv; // exclude 16 kHz MP3 rolloff from track loudness mean
        }

        float mean = meanSum / 9f;
        if (mean < SilenceThreshold) return false;

        // 2. Proportional closed-loop adjustment toward the balanced target curve.
        float alpha = 1f - MathF.Exp(-dt / 2.6f);
        for (int b = 0; b < 10; b++)
        {
            float actualRel = _work[b] - mean;
            float error = TargetRel[b] - actualRel;
            // Softer authority on the extreme 31 Hz and 16 kHz edges.
            float authority = (b == 0 || b == 9) ? 5.5f : 8.5f;
            float targetDb = Math.Clamp(bands[b] + error * authority, MinDb, MaxDb);
            _smoothed[b] = bands[b] + (targetDb - bands[b]) * alpha;
        }

        // 3. Light neighbor smoothing so the response stays organic and never spiky.
        float maxBoost = 0f;
        for (int b = 0; b < 10; b++)
        {
            float left = _smoothed[Math.Max(0, b - 1)];
            float right = _smoothed[Math.Min(9, b + 1)];
            float val = Math.Clamp(left * 0.12f + _smoothed[b] * 0.76f + right * 0.12f, MinDb, MaxDb);
            bands[b] = val;
            if (val > maxBoost) maxBoost = val;
        }

        // 4. Gentle anti-clipping preamp compensation.
        float targetPre = maxBoost > 0.5f ? Math.Clamp(-maxBoost * 0.45f, -4.0f, 0f) : 0f;
        _preamp += (targetPre - _preamp) * alpha;
        preampDb = _preamp;
        return true;
    }
}
