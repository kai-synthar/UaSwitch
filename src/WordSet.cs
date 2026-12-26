// src/WordSet.cs
using System.IO.Compression;
using System.Reflection;

namespace UaSwitch;

/// <summary>
/// Повний набір українських словоформ (3,5 млн) у вигляді мінімального автомата (DAWG).
/// Відповідає лише на питання «чи є таке слово». На відміну від частотного словника AutoDetector,
/// тут немає поширених помилок («нажаль»), тож за ним можна судити про правопис.
/// Формат файлу й побудова — src/model/build_forms.py.
/// </summary>
internal sealed class WordSet
{
    private const uint Magic = 0x31474644;
    /// <summary>Порядок літер має збігатися з ALPHABET у build_forms.py.</summary>
    private const string Alphabet = "абвгґдеєжзиіїйклмнопрстуфхцчшщьюя'-";
    private const uint LetterMask = 63, WordEnd = 64, LastEdge = 128;

    private readonly uint[] _edges;
    private readonly uint _root;

    private WordSet(uint[] edges, uint root) { _edges = edges; _root = root; }

    public static WordSet LoadEmbedded(string resource)
    {
        using var s = Assembly.GetExecutingAssembly().GetManifestResourceStream(resource)
                      ?? throw new FileNotFoundException("Немає вбудованого словника " + resource);
        using var gz = new GZipStream(s, CompressionMode.Decompress);
        using var r = new BinaryReader(gz);
        if (r.ReadUInt32() != Magic) throw new InvalidDataException("Невідомий формат словника " + resource);
        int count = (int)r.ReadUInt32();
        uint root = r.ReadUInt32();
        var edges = new uint[count];
        for (int i = 0; i < count; i++) edges[i] = r.ReadUInt32();
        return new WordSet(edges, root);
    }

    /// <summary>Слово — малими літерами, апостроф — «'».</summary>
    public bool Contains(string word)
    {
        if (word.Length == 0) return false;
        uint node = _root;
        for (int i = 0; i < word.Length; i++)
        {
            int letter = Alphabet.IndexOf(word[i]);
            if (letter < 0 || node == 0) return false;
            uint edge;
            for (uint e = node; ; e++)
            {
                edge = _edges[e];
                if ((edge & LetterMask) == letter) break;
                if ((edge & LastEdge) != 0) return false;
            }
            if (i == word.Length - 1) return (edge & WordEnd) != 0;
            node = edge >> 8;
        }
        return false;
    }
}
