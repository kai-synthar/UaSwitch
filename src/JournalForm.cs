// src/JournalForm.cs
using System.Drawing;

namespace UaSwitch;

/// <summary>
/// Журнал виправлень: повторювані помилки (звідси їх додають в автозаміну), усі записи й лічильник подвоєнь за клавішами.
/// </summary>
internal sealed class JournalForm : Form
{
    /// <summary>Скільки останніх записів показувати. У файлі лишаються всі.</summary>
    private const int MaxShown = 2000;

    private readonly ListView _pairs = NewList(("Було", 190), ("Стало", 190), ("Разів", 60), ("Вид", 120), ("Автозаміна", 90));
    private readonly AutoReplace _replace;
    private readonly Action _replaceChanged;

    public JournalForm(Journal journal, KeyStats keys, Layouts layouts, AutoReplace replace, Action replaceChanged)
    {
        _replace = replace;
        _replaceChanged = replaceChanged;
        Text = "UaSwitch — журнал виправлень";
        AutoScaleDimensions = new SizeF(96f, 96f);
        AutoScaleMode = AutoScaleMode.Dpi;
        Font = new Font("Segoe UI", 9f);
        StartPosition = FormStartPosition.CenterScreen;
        ClientSize = new Size(740, 540);
        MinimumSize = new Size(560, 380);
        KeyPreview = true;
        KeyDown += (_, e) => { if (e.KeyCode == Keys.Escape) Close(); };
        try { Icon = Icon.ExtractAssociatedIcon(Application.ExecutablePath); } catch { }

        var entries = journal.ReadAll();
        var tabs = new TabControl { Dock = DockStyle.Fill };
        tabs.TabPages.Add(PairsPage(entries));
        tabs.TabPages.Add(AllPage(entries));
        tabs.TabPages.Add(KeysPage(keys, layouts));
        Controls.Add(tabs);
        Theme.Apply(this);
    }

    // ---------- Мої помилки ----------

    private TabPage PairsPage(List<Journal.Entry> entries)
    {
        // Скасоване виправлення — помилка програми, а не людини: такі пари не пропонуємо
        var undone = new HashSet<string>(entries.Where(e => e.Kind == Journal.Undone).Select(e => e.After + "\t" + e.Before));
        var groups = entries
            .Where(e => e.Kind is Journal.Typo or Journal.Own or Journal.Apostrophe && !undone.Contains(e.Before + "\t" + e.After))
            .GroupBy(e => (Before: e.Before.ToLower(), After: e.After.ToLower()))
            .OrderByDescending(g => g.Count()).ThenBy(g => g.Key.Before);
        var known = new HashSet<string>(_replace.GetAll().Select(kv => kv.Key), StringComparer.OrdinalIgnoreCase);
        foreach (var g in groups)
            _pairs.Items.Add(new ListViewItem(new[]
                { g.Key.Before, g.Key.After, g.Count().ToString(), g.First().Kind, known.Contains(g.Key.Before) ? "є" : "" }));

        var add = new Button { Text = "Додати вибране в автозаміну", AutoSize = true, MinimumSize = new Size(220, 32) };
        add.Click += (_, _) => AddSelected();
        return Page("Мої помилки", _pairs,
            "«Виправлено вами» — слово, яке ви самі стерли й набрали правильно. Саме такі пари варто додати в автозаміну: " +
            "далі програма виправлятиме їх сама.", add);
    }

    private void AddSelected()
    {
        var items = _pairs.SelectedItems.Cast<ListViewItem>().Where(i => !i.Text.Any(char.IsWhiteSpace)).ToList();
        if (items.Count == 0) return;
        foreach (var it in items)
        {
            _replace.Add(it.Text, it.SubItems[1].Text);
            it.SubItems[4].Text = "є";
        }
        _replaceChanged();
    }

    // ---------- Усі записи ----------

    private static TabPage AllPage(List<Journal.Entry> entries)
    {
        var list = NewList(("Час", 135), ("Вид", 120), ("Було", 200), ("Стало", 200));
        list.BeginUpdate();
        for (int i = entries.Count - 1; i >= 0 && list.Items.Count < MaxShown; i--)
            list.Items.Add(new ListViewItem(new[] { entries[i].Time, entries[i].Kind, entries[i].Before, entries[i].After }));
        list.EndUpdate();
        var open = new Button { Text = "Показати файл журналу", AutoSize = true, MinimumSize = new Size(220, 32) };
        open.Click += (_, _) =>
        {
            try { System.Diagnostics.Process.Start("explorer.exe", $"/select,\"{Journal.FilePath}\""); }
            catch (Exception e) { Log.Write("Журнал виправлень: " + e.Message); }
        };
        return Page("Усі записи", list, $"Усього записів: {entries.Count}. Програма їх ніколи не видаляє; зберігаються лише на цьому комп'ютері.", open);
    }

    // ---------- Клавіші ----------

    private static TabPage KeysPage(KeyStats keys, Layouts layouts)
    {
        var list = NewList(("Клавіша", 80), ("Натискань", 90), ("Дзвін (відкинуто)", 130), ("Подвоєння за словником", 170), ("Середня пауза, мс", 130));
        foreach (var r in keys.GetAll().OrderByDescending(r => r.Bounces + r.Doubles).ThenByDescending(r => r.Presses))
            list.Items.Add(new ListViewItem(new[]
            {
                KeyLabel(r.Vk, layouts), r.Presses.ToString(), r.Bounces.ToString(), r.Doubles.ToString(),
                r.Doubles == 0 ? "" : r.AverageGap.ToString("F0"),
            }));
        return Page("Клавіші", list,
            $"Дзвін — друге натискання раніше ніж за {BounceFilter.ThresholdMs:F0} мс: так двоїть лише зношений контакт. " +
            "Якщо він є на одних і тих самих клавішах — справа в клавіатурі. Якщо дзвону немає, а подвоєння розкидані по різних клавішах " +
            "з довшою паузою — це швидкий набір.", null);
    }

    private static string KeyLabel(uint vk, Layouts layouts)
    {
        if (vk == 0x20) return "пробіл";
        return layouts.CharFor(vk, 0, KeyMods.None, layouts.Ua)?.ToUpper() ?? Settings.KeyName((int)vk);
    }

    // ---------- Допоміжне ----------

    private static ListView NewList(params (string Text, int Width)[] columns)
    {
        var l = new ListView { View = View.Details, FullRowSelect = true, HideSelection = false, Dock = DockStyle.Fill };
        foreach (var (text, width) in columns) l.Columns.Add(text, width);
        return l;
    }

    private static TabPage Page(string title, Control body, string hint, Button? button)
    {
        var p = new TabPage(title) { Padding = new Padding(8) };
        var bottom = new FlowLayoutPanel { Dock = DockStyle.Bottom, AutoSize = true, FlowDirection = FlowDirection.TopDown, WrapContents = false, Padding = new Padding(0, 6, 0, 0) };
        bottom.Controls.Add(new Label { Text = hint, AutoSize = true, MaximumSize = new Size(690, 0) });
        if (button != null) bottom.Controls.Add(button);
        p.Controls.Add(body);
        p.Controls.Add(bottom);
        return p;
    }
}
