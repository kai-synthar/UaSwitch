// tests/typos/TypoTests.cs
using System.Reflection;
using System.Runtime.InteropServices;
using System.Text;

namespace UaSwitch;

/// <summary>
/// Замінники функцій Windows: «екран» — рядок у пам'яті, дві розкладки, SendInput стирає й друкує.
/// run.sh підставляє їх замість відповідних DllImport у копії Native.cs, решта коду програми — справжня.
/// </summary>
internal static class Fake
{
    public static readonly StringBuilder Screen = new();
    public static readonly IntPtr En = (IntPtr)0x04090409, Ua = (IntPtr)0x04220422;
    public static IntPtr Layout = Ua;

    private const string EnKeys = "QWERTYUIOPASDFGHJKLZXCVBNM", EnChars = "qwertyuiopasdfghjklzxcvbnm", UaChars = "йцукенгшщзфівапролдячсмить";
    private static readonly Dictionary<uint, (string En, string Ua)> Oem = new()
    {
        [0xBA] = (";:", "жЖ"), [0xDE] = ("'\"", "єЄ"), [0xDB] = ("[{", "хХ"), [0xDD] = ("]}", "їЇ"),
        [0xBC] = (",<", "бБ"), [0xBE] = (".>", "юЮ"), [0xBF] = ("/?", ".,"), [0xC0] = ("`~", "'₴"), [0x20] = ("  ", "  "),
    };

    public static string? Char(uint vk, bool shift, IntPtr hkl)
    {
        int i = vk < 128 ? EnKeys.IndexOf((char)vk) : -1;
        if (i >= 0)
        {
            char c = hkl == Ua ? UaChars[i] : EnChars[i];
            return (shift ? char.ToUpperInvariant(c) : c).ToString();
        }
        return Oem.TryGetValue(vk, out var o) ? (hkl == Ua ? o.Ua : o.En)[shift ? 1 : 0].ToString() : null;
    }

    public static (uint Vk, bool Shift) Key(char c)
    {
        for (uint vk = 0x20; vk < 0xE0; vk++)
            foreach (bool shift in new[] { false, true })
                if (Char(vk, shift, Layout) == c.ToString()) return (vk, shift);
        // Програма вже перемкнула розкладку посеред слова: людина далі тисне ті самі клавіші
        for (uint vk = 0x20; vk < 0xE0; vk++)
            foreach (bool shift in new[] { false, true })
                if (Char(vk, shift, Layout == Ua ? En : Ua) == c.ToString()) return (vk, shift);
        throw new ArgumentException($"Немає клавіші для «{c}»");
    }

    public static int GetKeyboardLayoutList(int n, IntPtr[]? list) { if (list != null) { list[0] = En; list[1] = Ua; } return 2; }

    public static int ToUnicodeEx(uint vk, byte[] state, char[] buf, IntPtr hkl)
    {
        if (Char(vk, (state[0x10] & 0x80) != 0, hkl) is not { } s) return 0;
        buf[0] = s[0];
        return 1;
    }

    public static bool PostMessage(int msg, IntPtr hkl) { if (msg == 0x50) Layout = hkl; return true; }

    public static uint SendInput(Native.INPUT[] inputs)
    {
        foreach (var i in inputs)
        {
            var k = i.U.ki;
            if ((k.dwFlags & Native.KEYEVENTF_KEYUP) != 0) continue;
            if ((k.dwFlags & Native.KEYEVENTF_UNICODE) != 0) Screen.Append((char)k.wScan);
            else if (k.wVk == 0x08) Backspace();
            else if (k.wVk == 0x20) Screen.Append(' ');
        }
        return (uint)inputs.Length;
    }

    public static void Backspace() { if (Screen.Length > 0) Screen.Remove(Screen.Length - 1, 1); }
}

internal static class TypoTests
{
    private static int _failed, _passed;

    private static void Equal(string expected, string actual, string name)
    {
        if (expected == actual) { _passed++; return; }
        _failed++;
        Console.WriteLine($"ПОМИЛКА {name}: очікували «{expected}», отримали «{actual}»");
    }

    /// <summary>Відкладені дії виконуються після того, як символ «дійшов» до екрана, — як у Windows.</summary>
    private sealed class Queue : SynchronizationContext
    {
        private readonly Queue<Action> _q = new();
        public override void Post(SendOrPostCallback d, object? state) => _q.Enqueue(() => d(state));
        public void Run() { while (_q.Count > 0) _q.Dequeue()(); }
    }

    private sealed class App
    {
        public readonly Queue Ui = new();
        public readonly Settings Settings = new() { SkipPasswords = false, RespectManual = false };
        public readonly KeyboardMonitor Monitor;
        public readonly Converter Converter;
        public readonly Exceptions Exceptions = new();
        public readonly AutoReplace Replace = new();
        public int Beeps;
        private readonly Func<int, IntPtr, IntPtr, IntPtr> _proc;
        private uint _last;

        public App(AutoDetector detector, TypoFixer typos, Journal journal, KeyStats stats)
        {
            var layouts = new Layouts();
            layouts.Refresh();
            Monitor = new KeyboardMonitor(layouts, Ui, stats);
            Converter = new Converter(layouts, Monitor, detector, Exceptions, new ForceList(), Settings, Replace, typos, journal, stats);
            Monitor.AutoCheckRequested += Converter.AutoCheck;
            Monitor.EarlyCheckRequested += Converter.EarlyCheck;
            Monitor.UndoRequested += Converter.UndoAuto;
            Monitor.ConvertRequested += Converter.ConvertSmart;
            Monitor.BounceFiltered += Converter.OnBounceFiltered;
            Monitor.ApostropheOnSpaceRequested += Converter.ApostropheOnSpace;
            Monitor.NeedsApostrophe = w => detector.FixSpelling(w, '\'', true, true) != null;
            Converter.Corrected += () => Beeps++;
            _proc = (Func<int, IntPtr, IntPtr, IntPtr>)Delegate.CreateDelegate(typeof(Func<int, IntPtr, IntPtr, IntPtr>), Monitor,
                typeof(KeyboardMonitor).GetMethod("KeyboardProc", BindingFlags.NonPublic | BindingFlags.Instance)!);
        }

        private bool Event(uint vk, bool up)
        {
            var k = new Native.KBDLLHOOKSTRUCT { vkCode = vk, scanCode = vk };
            IntPtr p = Marshal.AllocHGlobal(Marshal.SizeOf<Native.KBDLLHOOKSTRUCT>());
            try
            {
                Marshal.StructureToPtr(k, p, false);
                return _proc(0, (IntPtr)(up ? Native.WM_KEYUP : Native.WM_KEYDOWN), p) != (IntPtr)1;
            }
            finally { Marshal.FreeHGlobal(p); }
        }

        public void Press(uint vk, bool shift = false, bool bounce = false)
        {
            if (!bounce && vk == _last) Thread.Sleep(45); // палець не повторює клавішу миттєво
            _last = vk;
            if (shift) Event(0xA0, false);
            if (Event(vk, false))
            {
                if (vk == 0x08) Fake.Backspace();
                else if (Fake.Char(vk, shift, Fake.Layout) is { } c) Fake.Screen.Append(c);
            }
            Event(vk, true);
            if (shift) Event(0xA0, true);
            Ui.Run();
        }

        /// <summary>Друкує текст. «←» — Backspace, «⎉» — клавіша виправлення, «²» — «дзвін» попередньої клавіші.</summary>
        public string Type(string text)
        {
            Fake.Screen.Clear();
            Monitor.ResetWord();
            foreach (char c in text)
            {
                if (c == '←') Press(0x08);
                else if (c == '⎉') Press(0x13);
                else if (c == '²') Press(_last, bounce: true);
                else { var (vk, shift) = Fake.Key(c); Press(vk, shift); }
            }
            return Fake.Screen.ToString();
        }
    }

    private static int Main(string[] args)
    {
        Console.OutputEncoding = new UTF8Encoding(false);
        Log.Sink = _ => { };
        var detector = new AutoDetector();
        detector.Load();
        var typos = new TypoFixer(detector);
        typos.Load();
        if (args.Length > 0) return Corpus.Run(typos, detector, args);

        // --- Одруки
        foreach (var (typed, expected) in new[]
        {
            ("помлика", "помилка"), ("прогрмаа", "програма"), ("буквви", "букви"), ("кожнний", "кожний"), ("сьогодін", "сьогодні"),
            ("Помлика", "Помилка"), ("знаня", null), ("знання", null), ("віддати", null), ("беззвучний", null), ("щоденний", null),
            ("ПОМЛИКА", null), ("доставай", null), ("морквинко", null), ("руддщ", null), ("дім", null), ("Київ", null),
        })
            Equal(expected ?? "—", typos.Fix(typed, out _) ?? "—", "Fix " + typed);

        foreach (var (a, b, expected) in new[]
        {
            ("слов", "а", "слова"), ("слов", "аце", "слова це"), ("помилк", "аце", "помилка це"), ("помилкац", "е", "помилка це"), ("перевод", "у", "—"),
            ("дім", "а", "—"), ("він", "і", "—"), ("слова", "а", "—"), ("США", "а", "—"),
        })
            Equal(expected, typos.FixSpace(a, b, out var f, out var s) ? (f + " " + s).Trim() : "—", $"FixSpace {a} {b}");

        Equal("True", typos.IsOwnCorrection("прграма", "програма").ToString(), "власне виправлення");
        Equal("False", typos.IsOwnCorrection("друк", "друкар").ToString(), "дописане слово");

        // --- «Дзвін»
        var bounce = new BounceFilter();
        bool Tap(double down, double up) { bool r = bounce.Down(65, down, true); bounce.Up(65, up); return r; }
        Equal("False True False", $"{Tap(0, 80)} {Tap(88, 120)} {Tap(180, 240)}", "дзвін і звичайне подвоєння");
        bounce.Down(66, 300, true);
        Equal("False", bounce.Down(66, 310, true).ToString(), "автоповтор не дзвін");

        // --- Повний шлях: клавіші → хук → виправлення → екран
        var journal = new Journal();
        var stats = new KeyStats();
        var app = new App(detector, typos, journal, stats);
        void Screen(string typed, string expected, IntPtr? layout = null)
        {
            Fake.Layout = layout ?? Fake.Ua;
            app.Exceptions.SetAll(new string[0]);
            Equal(expected, app.Type(typed), "набір «" + typed + "»");
        }

        Screen("це помлика ", "це помилка ");
        Screen("моя прогрмаа, ось ", "моя програма, ось ");
        Screen("дві буквви тут ", "дві букви тут ");
        Screen("слов а ", "слова ");
        Screen("нові слов аце ", "нові слова це ");
        Screen("нові помилкац е добре ", "нові помилка це добре ");
        Screen("слов а нові ", "слова нові ");
        Screen("знання віддати ", "знання віддати ");
        Screen("бачу Норрі ", "бачу Норрі ");
        Screen("помлика що ", "помилка, що ");
        Screen("мясо ", "м'ясо ");
        // Злиті сполуки зі «що» й кома всередині «хіба що»
        Screen("хіба що зробити інакше ", "хіба що зробити інакше ");
        Screen("хібащо зробити інакше ", "хіба що зробити інакше ");
        Screen("Хібащо так ", "Хіба що так ");
        Screen("не прийшов томущо він хворий ", "не прийшов тому що він хворий ");
        Screen("томущо якщо буде ", "тому що якщо буде ");
        Screen("будьщо, але ", "будь-що, але ");
        Screen("хібащо ←", "хібащо ");
        Screen("хібащо ←так ", "хібащо так ");
        Screen("невже що сталося ", "невже що сталося ");
        Screen("майже що готово ", "майже що готово ");
        Screen("замість щоб робити ", "замість щоб робити ");
        Screen("нехай що буде ", "нехай що буде ");
        Screen("знаю що якщо нащо тощо ", "знаю, що якщо нащо тощо ");
        foreach (var w in new[] { "хібащо", "тількищо", "томущо", "покищо", "майжещо", "ледвещо", "дармащо", "невжещо", "будьщо" })
            Equal("False", typos.IsWord(w).ToString(), "немає у словнику: " + w);
        Screen("добр²е ", "добре ");
        // Скасування: Backspace і клавіша виправлення повертають набране, наступний Backspace — звичайний
        Screen("це помлика ←", "це помлика ");
        Screen("це помлика ←←", "це помлика");
        Screen("дві буквви ⎉", "дві буквви ");
        Screen("нові слов аце ←", "нові слов аце ");
        Screen("нові слов аце ←добре ", "нові слов аце добре ");
        app.Monitor.BackspaceUndo = false;
        Screen("дві буквви ←← ", "дві букв ");
        app.Monitor.BackspaceUndo = true;
        // Не та розкладка: наявна поведінка не зламана, одрук у хвості слова теж виправляється
        Screen("ghbdsn ", "привіт ", Fake.En);
        Screen("руддщ ", "hello ");
        Screen("ghjuhvff ", "програма ", Fake.En);
        app.Settings.FixTypos = false;
        Screen("це помлика ", "це помлика ");
        app.Settings.FixTypos = true;

        // Скасоване слово — у винятках і більше не виправляється
        Screen("помлика ←", "помлика ");
        Equal("помлика", string.Join(",", app.Exceptions.GetAll()), "винятки");
        Equal("помлика ", app.Type("помлика "), "виняток діє");

        // Біп: рівно один на виправлення
        app.Exceptions.SetAll(new string[0]);
        app.Beeps = 0;
        app.Type("помлика ");
        app.Type("слов а ");
        app.Type("добр²е ");
        Equal("3", app.Beeps.ToString(), "біп на кожне виправлення");

        app.Type("одуки ");
        Equal("одуки", app.Converter.LastUnknownWord, "підказка для автозаміни");
        app.Type("прграма←←←←←ограма ");
        app.Replace.Add("одуки", "одруки");
        Equal("одруки ", app.Type("одуки "), "автозаміна пари");

        // Журнал: лише доповнюється
        int before = journal.ReadAll().Count;
        app.Type("помлика ");
        var all = journal.ReadAll();
        Equal((before + 1).ToString(), all.Count.ToString(), "журнал доповнюється");
        Equal("одрук помлика помилка", $"{all[all.Count - 1].Kind} {all[all.Count - 1].Before} {all[all.Count - 1].After}", "запис журналу");
        Equal("True", all.Any(e => e.Kind == Journal.Own && e.Before == "прграма" && e.After == "програма").ToString(), "власне виправлення в журналі");

        stats.Save();
        var loaded = new KeyStats();
        loaded.Load();
        Equal("True", loaded.GetAll().Any(r => r.Bounces > 0).ToString(), "лічильник клавіш зберігається");

        Console.WriteLine($"Пройшло: {_passed}, помилок: {_failed}");
        return _failed == 0 ? 0 : 1;
    }
}

/// <summary>Перевірка на великих списках слів: run.sh частоти.tsv (слово TAB кількість) англійські.tsv</summary>
internal static class Corpus
{
    public static int Run(TypoFixer t, AutoDetector d, string[] args)
    {
        var words = File.ReadLines(args[0]).Select(l => l.Split('\t')).Where(p => p.Length == 2)
            .Select(p => (Word: p[0], Count: double.Parse(p[1], System.Globalization.CultureInfo.InvariantCulture))).ToList();
        double total = words.Sum(w => w.Count);
        var changed = words.Select(w => (w.Word, w.Count, Fix: t.Fix(w.Word, out _))).Where(x => x.Fix != null).ToList();
        Console.WriteLine($"Змінено звичайних слів на 1000: {1000 * changed.Sum(c => c.Count) / total:F2} ({changed.Count} різних із {words.Count})");
        Console.WriteLine(string.Join(", ", changed.Take(60).Select(c => c.Word + "→" + c.Fix)));

        var rnd = new Random(5);
        var good = words.Where(w => t.IsWord(w.Word) && w.Word.Length >= 5).ToList();
        int n = 0, ok = 0, bad = 0;
        foreach (var (word, _) in good.Take(8000))
        {
            int i = rnd.Next(word.Length - 1);
            string typo = rnd.Next(2) == 0 || word[i] == word[i + 1] ? word.Insert(i, word[i].ToString())
                : word.Substring(0, i) + word[i + 1] + word[i] + word.Substring(i + 2);
            string? f = t.Fix(typo, out _);
            n++;
            if (f == word) ok++; else if (f != null) bad++;
        }
        Console.WriteLine($"Одруки: правильно {100.0 * ok / n:F1}%, неправильно {100.0 * bad / n:F2}% із {n}");

        // Пробіл: сусідні частотні слова, між якими пробіл стоїть правильно
        var pick = new List<string>();
        foreach (var w in words.Take(4000)) pick.Add(w.Word);
        int pairs = 0;
        var hits = new List<string>();
        for (int k = 0; k < 200000; k++)
        {
            string a = pick[rnd.Next(pick.Count)], b = pick[rnd.Next(k % 2 == 0 ? 60 : pick.Count)];
            pairs++;
            if (t.FixSpace(a, b, out var f, out var s)) hits.Add($"{a} {b}→{f} {s}");
        }
        Console.WriteLine($"Хибно зсунуто пробіл: {hits.Count} із {pairs}: " + string.Join("; ", hits.Take(20)));

        if (args.Length > 1)
        {
            const string En = "qwertyuiop[]asdfghjkl;'zxcvbnm,.", Ua = "йцукенгшщзхїфівапролджєячсмитьбю";
            var en = File.ReadLines(args[1]).Select(l => l.Split('\t')[0]).Where(w => w.All(c => En.IndexOf(c) >= 0)).ToList();
            var wrong = en.Select(w => (w, ua: new string(w.Select(c => Ua[En.IndexOf(c)]).ToArray())))
                .Where(x => !d.ShouldConvert(x.ua, x.w, true) && t.Fix(x.ua, out _) != null).Select(x => x.w + "/" + x.ua).ToList();
            Console.WriteLine($"Англійські слова в укр. розкладці, сприйняті як одрук: {wrong.Count} із {en.Count}: " + string.Join(", ", wrong.Take(15)));
        }
        return 0;
    }
}
