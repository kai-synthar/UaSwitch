// src/Feedback.cs
using System.Media;

namespace UaSwitch;

/// <summary>
/// Сигнал виправлення — хруст сухого листя. Генерується в пам'яті, без звукових файлів.
/// Хруст складається з десятків коротких сплесків шуму у випадкові моменти, кожен зі своєю висотою.
/// </summary>
internal static class Feedback
{
    private const int Rate = 44100;

    // Вибрані на слух параметри: гучність 30 %, довжина 60 %, дзвінкість 60 %
    private const double Volume = 0.30, Length = 0.60, Tone = 0.60;

    private const int Grains = 85;
    private const double SpreadSec = 0.23 * Length, TailSec = 0.03, FadeSec = 0.008;
    private const double MinHz = 2600 * Tone, MaxHz = 8500 * Tone, MinDecayMs = 0.5, MaxDecayMs = 2.2;

    /// <summary>
    /// Кілька заготовлених варіантів: однаковий щоразу хруст звучав би механічно,
    /// а створювати новий на кожне виправлення — зайва затримка перед звуком.
    /// </summary>
    private const int Variants = 6;

    private static readonly Random Rnd = new();
    private static SoundPlayer[]? _players;
    private static int _last = -1;

    public static void Click()
    {
        try
        {
            _players ??= Enumerable.Range(0, Variants).Select(_ =>
            {
                var p = new SoundPlayer(new MemoryStream(MakeWav(Rnd)));
                p.Load();
                return p;
            }).ToArray();
            int i = Rnd.Next(Variants - 1);
            if (i >= _last) i++; // не той самий, що щойно
            _last = i % Variants;
            _players[_last].Play(); // асинхронно, не блокує
        }
        catch (Exception e) { Log.Write("Звук: " + e.Message); }
    }

    internal static byte[] MakeWav(Random rnd)
    {
        var wave = new double[(int)(Rate * (SpreadSec + TailSec))];
        for (int i = 0; i < Grains; i++)
        {
            double u = rnd.NextDouble(); // місце сплеску: 0 — початок, 1 — кінець
            double loudness = Math.Pow(rnd.NextDouble(), 2.5) * (1 - 0.6 * u) + 0.03; // більшість тихі, хруст стихає
            AddGrain(wave, rnd, (int)(u * SpreadSec * Rate), Between(rnd, MinHz, MaxHz), Between(rnd, MinDecayMs, MaxDecayMs), loudness);
        }

        double peak = wave.Max(Math.Abs);
        double gain = peak > 0 ? 0.9 * Volume / peak : 0;
        int fade = (int)(Rate * FadeSec); // без згасання в кінці чути клацання
        var pcm = new short[wave.Length];
        for (int i = 0; i < wave.Length; i++)
            pcm[i] = (short)(wave[i] * gain * Math.Min(1.0, (double)(wave.Length - i) / fade) * short.MaxValue);
        return ToWav(pcm);
    }

    /// <summary>Один сплеск: білий шум зі швидким згасанням крізь смуговий фільтр (Q = 1) на частоті hz.</summary>
    private static void AddGrain(double[] wave, Random rnd, int start, double hz, double decayMs, double loudness)
    {
        double w = 2 * Math.PI * hz / Rate, alpha = Math.Sin(w) / 2, a0 = 1 + alpha;
        double b0 = alpha / a0, a1 = -2 * Math.Cos(w) / a0, a2 = (1 - alpha) / a0;
        double decay = Math.Exp(-1 / (Rate * decayMs / 1000)), envelope = loudness;
        double x1 = 0, x2 = 0, y1 = 0, y2 = 0;
        int end = Math.Min(wave.Length, start + (int)(Rate * decayMs * 7 / 1000));
        for (int i = start; i < end; i++)
        {
            double x = (rnd.NextDouble() * 2 - 1) * envelope;
            envelope *= decay;
            double y = b0 * (x - x2) - a1 * y1 - a2 * y2;
            (x2, x1, y2, y1) = (x1, x, y1, y);
            wave[i] += y;
        }
    }

    private static double Between(Random rnd, double min, double max) => min + rnd.NextDouble() * (max - min);

    private static byte[] ToWav(short[] pcm)
    {
        using var stream = new MemoryStream();
        using var bw = new BinaryWriter(stream);
        int data = pcm.Length * 2;
        bw.Write(new[] { 'R', 'I', 'F', 'F' }); bw.Write(36 + data);
        bw.Write(new[] { 'W', 'A', 'V', 'E', 'f', 'm', 't', ' ' }); bw.Write(16);
        bw.Write((short)1); bw.Write((short)1); bw.Write(Rate); bw.Write(Rate * 2); bw.Write((short)2); bw.Write((short)16);
        bw.Write(new[] { 'd', 'a', 't', 'a' }); bw.Write(data);
        foreach (var s in pcm) bw.Write(s);
        bw.Flush();
        return stream.ToArray();
    }
}
