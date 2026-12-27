// src/TypoFixer.cs
namespace UaSwitch;

/// <summary>
/// Одруки, які можна виправити майже без ризику: дві сусідні літери помінялися місцями, літера подвоїлася,
/// пробіл натиснуто на одну літеру раніше чи пізніше. Лише українська.
/// Решту одруків (пропущена чи інша літера) свідомо не чіпаємо: там варіантів значно більше,
/// і програма почала б псувати імена та рідкісні слова.
/// </summary>
internal sealed class TypoFixer
{
    private const int MinLength = 4;
    /// <summary>Найкоротші слова дають найбільше випадкових збігів — для них потрібне часте слово.</summary>
    private const int ShortLength = 5, ShortMaxRank = 5000;
    /// <summary>
    /// Рідкісне слово (немає в частотному словнику) приймаємо, лише якщо воно довге й відрізняється зайвою літерою.
    /// Для перестановки цього замало: «доставай» стало б «одставай», а «морквинко» — «морквинок».
    /// </summary>
    private const int RareMinLength = 7;
    /// <summary>У скільки разів найкращий варіант має бути частішим за інший, щоб не вгадувати навмання.</summary>
    private const int Dominance = 10;
    /// <summary>Набране слово трапляється в текстах (імена, сленг, «программа») — потрібна ще більша перевага.</summary>
    private const int KnownDominance = 20;
    private const int RankOffset = 50, Unranked = int.MaxValue / 1000;
    private const int JoinedMinLength = 4, JoinedMaxRank = 30000, MinSpacePart = 3;
    private const string Vowels = "аеєиіїоуюя";
    private const string OneLetterWords = "аієуовзйя";

    /// <summary>
    /// Злиті сполуки зі «що», яких немає у словнику. Саме список, а не вгадування за закінченням:
    /// «якщо», «нащо», «тощо», «абищо» — правильні слова, і розділяти їх не можна.
    /// </summary>
    private static readonly Dictionary<string, string> Glued = new()
    {
        ["хібащо"] = "хіба що", ["тількищо"] = "тільки що", ["томущо"] = "тому що", ["покищо"] = "поки що",
        ["майжещо"] = "майже що", ["ледвещо"] = "ледве що", ["дармащо"] = "дарма що", ["невжещо"] = "невже що",
        ["будьщо"] = "будь-що",
    };

    private readonly AutoDetector _detector;
    private volatile WordSet? _forms;

    public TypoFixer(AutoDetector detector) => _detector = detector;

    public bool Ready => _forms != null && _detector.Ready;

    public void Load() => _forms = WordSet.LoadEmbedded("UaSwitch.forms.bin.gz");

    /// <summary>Чи є таке слово в повному словнику словоформ.</summary>
    public bool IsWord(string word)
    {
        var forms = _forms;
        return forms != null && forms.Contains(AutoDetector.Normalize(word).ToLowerInvariant());
    }

    /// <summary>Виправлене слово (регістр збережено) або null. doubled — номер зайвої літери або -1.</summary>
    public string? Fix(string word, out int doubled)
    {
        doubled = -1;
        if (!Ready || word.Length < MinLength || !IsSimpleCase(word)) return null;
        string w = AutoDetector.Normalize(word).ToLowerInvariant();
        if (!w.All(IsUkrainianLetter) || _forms!.Contains(w)) return null;

        string? best = null;
        int bestRank = int.MaxValue, secondRank = int.MaxValue, bestDoubled = -1;
        for (int i = 0; i + 1 < w.Length; i++)
        {
            bool same = w[i] == w[i + 1];
            string c = same ? w.Remove(i, 1) : w.Substring(0, i) + w[i + 1] + w[i] + w.Substring(i + 2);
            if (c == best || !_forms.Contains(c)) continue;
            int rank = _detector.UaRank(c) is >= 0 and var r ? r : Unranked;
            if (rank == Unranked && !same) continue;
            if (rank < bestRank)
            {
                secondRank = bestRank;
                (best, bestRank, bestDoubled) = (c, rank, same ? i + 1 : -1);
            }
            else if (rank < secondRank) secondRank = rank;
        }
        if (best == null) return null;
        if (secondRank != int.MaxValue && secondRank < (long)Dominance * (bestRank + RankOffset)) return null;
        if (bestRank == Unranked && best.Length < RareMinLength) return null;
        if (w.Length < ShortLength && bestRank > ShortMaxRank) return null;
        int own = _detector.UaRank(w);
        if (own >= 0 && own < (long)KnownDominance * (bestRank + RankOffset)) return null;

        doubled = bestDoubled;
        return WithCaseOf(word, best);
    }

    /// <summary>
    /// Пробіл не на своєму місці: «слов а» → «слова», «слов аце» → «слова це», «словац е» → «слова це».
    /// Спрацьовує, лише коли перше слово саме собою не існує, а всі частини після виправлення існують.
    /// second порожній, якщо обидві частини — одне слово.
    /// </summary>
    public bool FixSpace(string prev, string word, out string first, out string second)
    {
        first = second = "";
        if (!Ready || prev.Length < 2 || word.Length == 0) return false;
        if (!prev.All(IsUkrainianLetterAnyCase) || !word.All(IsUkrainianLetterAnyCase)) return false;
        if (!IsSimpleCase(prev) || word.Any(char.IsUpper)) return false;
        string p = AutoDetector.Normalize(prev), w = AutoDetector.Normalize(word);
        if (IsWord(p)) return false;

        // Остання літера відірвалася: «слов а». Якщо «а», «і», «у» могли бути й окремим словом після імені чи сленгу
        // («перевод у»), потрібне довше й частіше слово
        if (w.Length == 1 && IsCommon(p + w)
            && (OneLetterWords.IndexOf(w[0]) < 0 || p.Length + 1 >= JoinedMinLength && _detector.UaRank((p + w).ToLowerInvariant()) < JoinedMaxRank))
        {
            first = p + w;
            return true;
        }
        // Літера перейшла до наступного слова: «слов аце»
        if (w.Length > 1 && p.Length >= MinSpacePart && !IsStandalone(w) && IsCommon(p + w[0]) && IsCommonOrLetter(w.Substring(1)))
        {
            first = p + w[0];
            second = w.Substring(1);
            return true;
        }
        // Пробіл запізнився, і перша літера наступного слова лишилася в попередньому: «словац е»
        string shorter = p.Substring(0, p.Length - 1), longer = p[p.Length - 1] + w;
        if (!IsStandalone(w) && shorter.Length >= MinSpacePart && longer.Any(c => Vowels.IndexOf(c) >= 0) && !char.IsUpper(longer[0]) && IsCommon(shorter) && IsCommon(longer))
        {
            first = shorter;
            second = longer;
            return true;
        }
        return false;
    }

    /// <summary>«хібащо» → «хіба що» (велика перша літера зберігається) або null.</summary>
    public static string? SplitGlued(string word) =>
        IsSimpleCase(word) && Glued.TryGetValue(word.ToLowerInvariant(), out var split) ? WithCaseOf(word, split) : null;

    /// <summary>
    /// Чи схоже, що людина сама виправила одрук: було неіснуюче слово, стало існуюче, різниця — одна-дві літери.
    /// </summary>
    public bool IsOwnCorrection(string before, string after)
    {
        if (!Ready || before.Length < MinLength || after.Length < MinLength) return false;
        string b = AutoDetector.Normalize(before).ToLowerInvariant(), a = AutoDetector.Normalize(after).ToLowerInvariant();
        if (b == a || !b.All(IsUkrainianLetter) || !a.All(IsUkrainianLetter)) return false;
        if (a.StartsWith(b, StringComparison.Ordinal)) return false; // слово просто дописали
        return !_forms!.Contains(b) && (_forms.Contains(a) || _detector.UaRank(a) >= 0) && Distance(a, b) <= 2;
    }

    private bool IsCommon(string word) => IsWord(word) && _detector.UaRank(word.ToLowerInvariant()) >= 0;

    private bool IsCommonOrLetter(string s) => s.Length == 1 ? OneLetterWords.IndexOf(s[0]) >= 0 : IsCommon(s);

    /// <summary>Чи може бути окремим словом. Для однієї літери — за списком: у словнику словоформ окремими словами є всі назви літер.</summary>
    private bool IsStandalone(string s) => s.Length == 1 ? OneLetterWords.IndexOf(s[0]) >= 0 : IsWord(s);

    private static bool IsUkrainianLetter(char c) => c is >= 'а' and <= 'щ' or 'ь' or 'ю' or 'я' or 'є' or 'і' or 'ї' or 'ґ' or '\'';

    private static bool IsUkrainianLetterAnyCase(char c) => IsUkrainianLetter(char.ToLowerInvariant(c == '’' || c == 'ʼ' ? '\'' : c));

    /// <summary>«слово» або «Слово». АБРЕВІАТУРИ й мішаний регістр не чіпаємо.</summary>
    private static bool IsSimpleCase(string s) => !s.Skip(1).Any(char.IsUpper);

    private static string WithCaseOf(string source, string s) =>
        char.IsUpper(source[0]) ? char.ToUpperInvariant(s[0]) + s.Substring(1) : s;

    /// <summary>Відстань Дамерау — Левенштейна (перестановка сусідніх літер — одна помилка).</summary>
    private static int Distance(string a, string b)
    {
        var d = new int[a.Length + 1, b.Length + 1];
        for (int i = 0; i <= a.Length; i++) d[i, 0] = i;
        for (int j = 0; j <= b.Length; j++) d[0, j] = j;
        for (int i = 1; i <= a.Length; i++)
            for (int j = 1; j <= b.Length; j++)
            {
                int cost = a[i - 1] == b[j - 1] ? 0 : 1;
                d[i, j] = Math.Min(Math.Min(d[i - 1, j] + 1, d[i, j - 1] + 1), d[i - 1, j - 1] + cost);
                if (i > 1 && j > 1 && a[i - 1] == b[j - 2] && a[i - 2] == b[j - 1])
                    d[i, j] = Math.Min(d[i, j], d[i - 2, j - 2] + 1);
            }
        return d[a.Length, b.Length];
    }
}
