using System.Collections.Concurrent;

namespace KrakenMp3.Audio;

/// <summary>
/// Fast background waveform peak scanner for the interactive seekbar.
/// Produces normalized amplitude buckets (0..1) and caches recent tracks.
/// </summary>
public static class WaveformScanner
{
    private static readonly ConcurrentDictionary<string, float[]> Cache = new(StringComparer.OrdinalIgnoreCase);

    public static float[]? Compute(string path, int buckets = 160, CancellationToken ct = default)
    {
        if (string.IsNullOrWhiteSpace(path) || buckets < 8) return null;
        if (Cache.TryGetValue(path, out var cached) && cached.Length == buckets) return cached;

        try
        {
            using var src = Decoders.Open(path);
            int ch = Math.Max(1, src.WaveFormat.Channels);
            int rate = Math.Max(8000, src.WaveFormat.SampleRate);
            var total = src.TotalTime;
            var peaks = new float[buckets];

            if (total > TimeSpan.FromMinutes(15))
            {
                // Long mixes/podcasts: fast seek-sample ~12 ms per bucket.
                int snippet = Math.Min(4096, Math.Max(256, rate / 80 * ch));
                var buf = new float[snippet];
                for (int b = 0; b < buckets; b++)
                {
                    ct.ThrowIfCancellationRequested();
                    src.CurrentTime = TimeSpan.FromSeconds(total.TotalSeconds * ((b + 0.5) / buckets));
                    int n = src.Read(buf, 0, buf.Length);
                    if (n <= 0) continue;
                    double sumSq = 0;
                    for (int i = 0; i < n; i++) sumSq += buf[i] * buf[i];
                    peaks[b] = (float)Math.Sqrt(sumSq / n);
                }
            }
            else
            {
                // Normal songs: linear scan in large chunks (~80–150 ms for an MP3).
                long estSamples = total > TimeSpan.Zero
                    ? (long)(total.TotalSeconds * rate * ch)
                    : rate * ch * 180L;
                if (estSamples < buckets) estSamples = buckets;

                var buf = new float[32768];
                var sums = new double[buckets];
                var counts = new long[buckets];
                long pos = 0;
                int n;
                while ((n = src.Read(buf, 0, buf.Length)) > 0)
                {
                    ct.ThrowIfCancellationRequested();
                    int step = Math.Max(1, ch * 4); // stride slightly for speed while keeping accurate RMS
                    for (int i = 0; i < n; i += step)
                    {
                        int b = (int)Math.Clamp((pos + i) * buckets / estSamples, 0, buckets - 1);
                        float v = buf[i];
                        sums[b] += v * v;
                        counts[b]++;
                    }
                    pos += n;
                }

                for (int b = 0; b < buckets; b++)
                    peaks[b] = counts[b] > 0 ? (float)Math.Sqrt(sums[b] / counts[b]) : 0f;
            }

            float max = 0f;
            for (int b = 0; b < buckets; b++) if (peaks[b] > max) max = peaks[b];
            if (max <= 0.0001f) return null;

            for (int b = 0; b < buckets; b++)
            {
                float norm = peaks[b] / max;
                peaks[b] = Math.Clamp(0.08f + MathF.Pow(norm, 0.72f) * 0.92f, 0.08f, 1f);
            }

            if (Cache.Count > 24) Cache.Clear();
            Cache[path] = peaks;
            return peaks;
        }
        catch (OperationCanceledException) { return null; }
        catch (Exception) { return null; }
    }
}
