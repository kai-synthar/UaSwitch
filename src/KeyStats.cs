// src/KeyStats.cs
using System.Globalization;

namespace UaSwitch;

/// <summary>
/// Лічильник подвоєнь за клавішами (%APPDATA%\UaSwitch\keys.txt), щоб відрізнити зношену клавіатуру від швидкого набору.
/// Зберігаються лише суми за кожною клавішею — ні текст, ні порядок натискань із них не відновити.
/// </summary>
internal sealed class KeyStats
{
    public static string FilePath => Path.Combine(Log.Dir, "keys.txt");

    internal struct Row
    {
        public uint Vk;
        public long Presses, Bounces, Doubles;
        public double DoubleGapSum;
        public double AverageGap => Doubles == 0 ? 0 : DoubleGapSum / Doubles;
    }

    private readonly Row[] _rows = new Row[256];
    private readonly object _sync = new();
    private bool _dirty;

    public KeyStats() { for (uint i = 0; i < 256; i++) _rows[i].Vk = i; }

    public void Pressed(uint vk) { lock (_sync) { _rows[vk].Presses++; _dirty = true; } }

    /// <summary>Друге натискання відкинуто фільтром «дзвону».</summary>
    public void Bounced(uint vk) { lock (_sync) { _rows[vk].Bounces++; _dirty = true; } }

    /// <summary>Зайву літеру знайдено за словником; gapMs — пауза перед нею.</summary>
    public void Doubled(uint vk, double gapMs)
    {
        if (gapMs < 0) return; // клавішу просто перетримали — це не подвійне натискання
        lock (_sync) { _rows[vk].Doubles++; _rows[vk].DoubleGapSum += gapMs; _dirty = true; }
    }

    public List<Row> GetAll() { lock (_sync) return _rows.Where(r => r.Presses + r.Bounces + r.Doubles > 0).ToList(); }

    public void Load()
    {
        lock (_sync)
            try
            {
                if (!File.Exists(FilePath)) return;
                foreach (var line in File.ReadAllLines(FilePath))
                {
                    var p = line.Split('\t');
                    if (p.Length != 5 || !uint.TryParse(p[0], out uint vk) || vk > 255) continue;
                    if (!long.TryParse(p[1], out long n) || !long.TryParse(p[2], out long b) || !long.TryParse(p[3], out long d)) continue;
                    if (!double.TryParse(p[4], NumberStyles.Float, CultureInfo.InvariantCulture, out double sum)) continue;
                    _rows[vk] = new Row { Vk = vk, Presses = n, Bounces = b, Doubles = d, DoubleGapSum = sum };
                }
            }
            catch (Exception e) { Log.Write("Лічильник клавіш: " + e.Message); }
    }

    public void Save()
    {
        lock (_sync)
        {
            if (!_dirty) return;
            try
            {
                Directory.CreateDirectory(Log.Dir);
                var lines = new List<string> { "# Код клавіші, натискань, відкинуто «дзвону», подвоєнь за словником, сума пауз (мс)" };
                lines.AddRange(_rows.Where(r => r.Presses + r.Bounces + r.Doubles > 0).Select(r =>
                    string.Join("\t", r.Vk, r.Presses, r.Bounces, r.Doubles, r.DoubleGapSum.ToString("F0", CultureInfo.InvariantCulture))));
                File.WriteAllLines(FilePath, lines);
                _dirty = false;
            }
            catch (Exception e) { Log.Write("Лічильник клавіш: " + e.Message); }
        }
    }
}
