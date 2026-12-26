// src/BounceFilter.cs
namespace UaSwitch;

/// <summary>
/// «Дзвін» клавіші: зношений контакт дає друге натискання за лічені мілісекунди після відпускання.
/// Палець так швидко не вміє, тому відрізняємо за паузою «відпустили → натиснули», а не за словником:
/// Між двома натисканнями не має бути інших клавіш. Свідомі подвоєння («віддати», «знання») мають довшу паузу й проходять.
/// Клас не залежить від Windows — час передає викликач, тож логіку перевіряють тести (tests/typos).
/// </summary>
internal sealed class BounceFilter
{
    /// <summary>Пауза, коротша за цю, — точно не палець.</summary>
    public const double ThresholdMs = 30;

    private readonly double[] _releasedAt = new double[256];
    private uint _lastDown;
    private readonly bool[] _held = new bool[256], _swallowed = new bool[256];

    public BounceFilter() => Reset();

    /// <summary>Пауза перед останнім натисканням, мс (від'ємна — перед ним була інша клавіша або це автоповтор).</summary>
    public double LastGapMs { get; private set; }

    /// <summary>Останнє натискання — автоповтор клавіші, яку тримають.</summary>
    public bool LastWasRepeat { get; private set; }

    public void Reset()
    {
        for (int i = 0; i < 256; i++) { _releasedAt[i] = double.NaN; _held[i] = _swallowed[i] = false; }
        LastGapMs = -1;
        LastWasRepeat = false;
        _lastDown = 0;
    }

    /// <summary>Літери, цифри, розділові знаки й пробіл. Службові клавіші не чіпаємо.</summary>
    public static bool Applies(uint vk) =>
        vk is 0x20 or >= 0x30 and <= 0x5A or >= 0xBA and <= 0xC0 or >= 0xDB and <= 0xDF or 0xE2;

    /// <summary>Повертає true, якщо натискання треба поглинути.</summary>
    public bool Down(uint vk, double nowMs, bool enabled)
    {
        LastWasRepeat = _held[vk];
        if (_held[vk])
        {
            LastGapMs = -1;
            _swallowed[vk] = false; // клавішу справді тримають: автоповтор і відпускання пропускаємо
            return false;
        }
        _held[vk] = true;
        LastGapMs = double.IsNaN(_releasedAt[vk]) ? -1 : nowMs - _releasedAt[vk];
        bool sameKey = _lastDown == vk;
        _lastDown = vk;
        if (!sameKey) LastGapMs = -1;
        return _swallowed[vk] = enabled && LastGapMs >= 0 && LastGapMs < ThresholdMs;
    }

    /// <summary>Повертає true, якщо це відпускання поглинутого натискання.</summary>
    public bool Up(uint vk, double nowMs)
    {
        _held[vk] = false;
        _releasedAt[vk] = nowMs;
        bool swallow = _swallowed[vk];
        _swallowed[vk] = false;
        return swallow;
    }
}
