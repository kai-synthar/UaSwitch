// src/Journal.cs
using System.Text;

namespace UaSwitch;

/// <summary>
/// Журнал виправлень %APPDATA%\UaSwitch\corrections.tsv: час, вид, було, стало (через TAB, відкривається в Excel).
/// Файл лише доповнюється: програма ніколи не видаляє й не змінює записів.
/// </summary>
internal sealed class Journal
{
    public const string Typo = "одрук", Space = "пробіл", Apostrophe = "апостроф чи ґ", Comma = "кома", Layout = "розкладка",
                        Case = "регістр", Abbreviation = "автозаміна", Bounce = "дзвін клавіші", Own = "виправлено вами", Undone = "скасовано";

    public static string FilePath => Path.Combine(Log.Dir, "corrections.tsv");

    internal struct Entry { public string Time, Kind, Before, After; }

    public volatile bool Enabled = true;

    private readonly Queue<string> _queue = new();
    private readonly object _fileSync = new();
    private bool _scheduled;

    /// <summary>
    /// Лише ставить запис у чергу: виклик іде з-під замка буфера слова, якого чекає хук клавіатури,
    /// тож звертатися тут до диска не можна — набір би підвисав.
    /// </summary>
    public void Add(string kind, string before, string after)
    {
        if (!Enabled) return;
        string line = string.Join("\t", DateTime.Now.ToString("yyyy-MM-dd HH:mm:ss"), kind, Clean(before), Clean(after));
        lock (_queue)
        {
            _queue.Enqueue(line);
            if (_scheduled) return;
            _scheduled = true;
        }
        ThreadPool.QueueUserWorkItem(_ => Flush());
    }

    /// <summary>Дописує чергу у файл. Якщо файл зайнятий (відкрито в Excel), записи чекають наступної нагоди.</summary>
    public void Flush()
    {
        lock (_fileSync)
        {
            string[] lines;
            lock (_queue) { lines = _queue.ToArray(); _scheduled = false; }
            if (lines.Length == 0) return;
            try
            {
                Directory.CreateDirectory(Log.Dir);
                // BOM — щоб Excel правильно прочитав кирилицю
                if (!File.Exists(FilePath)) File.WriteAllText(FilePath, "час\tвид\tбуло\tстало" + Environment.NewLine, new UTF8Encoding(true));
                File.AppendAllLines(FilePath, lines, new UTF8Encoding(false));
                lock (_queue) for (int i = 0; i < lines.Length; i++) _queue.Dequeue();
            }
            catch (Exception e) { Log.Write("Журнал виправлень: " + e.Message); }
        }
    }

    public List<Entry> ReadAll()
    {
        Flush();
        var list = new List<Entry>();
        try
        {
            if (!File.Exists(FilePath)) return list;
            foreach (var line in File.ReadLines(FilePath).Skip(1))
            {
                var p = line.Split('\t');
                if (p.Length == 4) list.Add(new Entry { Time = p[0], Kind = p[1], Before = p[2], After = p[3] });
            }
        }
        catch (Exception e) { Log.Write("Журнал виправлень: " + e.Message); }
        return list;
    }

    private static string Clean(string s) => s.Replace('\t', ' ').Replace("\r", "").Replace('\n', ' ').Trim();
}
