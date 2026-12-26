# Конфіденційність UaSwitch

*English version below.*

UaSwitch працює на рівні клавіатури, тому бачить усе, що ви набираєте. Ось що програма робить і чого не робить з цими даними.

## Набраний текст

- **Лише в пам'яті, крім виправлень.** Щоб виправляти розкладку й ставити коми, програма тримає в пам'яті поточне слово й кілька попередніх слів речення. Цей буфер очищається, коли ви клацаєте мишею, перемикаєте вікно або починаєте нове речення.
- **Журнал виправлень (цей форк).** Кожне виправлення записується у файл `corrections.tsv`: час, вид, що було і що стало. Це окремі слова, а для ком — кілька слів навколо; решта тексту туди не потрапляє. Програма не видаляє записів. Вимикається: Налаштування → Одруки → «Вести журнал виправлень».
- **Поля паролів.** У полях пароля (браузери, Telegram, звичайні вікна Windows) програма нічого не виправляє — навіть після «Показати пароль». «Слова» з цифрами чи символами (`Qwe12rty`, `p@ss`) теж не чіпає.
- **Журнал роботи** містить лише технічні події («запущено», «хуки встановлено», «поле пароля»). Набраний текст у журнал не потрапляє. Журнал можна відкрити з налаштувань і перевірити.

## Що зберігається на диску

Усе — у папці `%APPDATA%\UaSwitch`, звичайні текстові файли:

| Файл | Що в ньому |
|---|---|
| `settings.ini` | ваші налаштування (галочки) |
| `autoreplace.txt` | ваші скорочення для автозаміни |
| `exceptions.txt` | слова-винятки: додаються, коли ви скасовуєте виправлення клавішею Backspace |
| `corrections.tsv` | журнал виправлень: виправлені слова, лише доповнюється |
| `keys.txt` | скільки разів натиснуто й подвоєно кожну клавішу (лише суми, без тексту й порядку) |
| `uaswitch.log` | журнал роботи (без набраного тексту) |

Усі списки видно й можна редагувати в налаштуваннях. Щоб видалити все, закрийте програму й видаліть цю папку.

## Мережа

- **Ніякої телеметрії, аналітики, реклами чи облікових записів.**
- **Програма не звертається до мережі взагалі.** У цьому форку перевірку нових версій вилучено разом із кодом. Посилання на сайт і «Повідомити про проблему…» лише відкривають ваш браузер, коли ви самі на них натискаєте.
- Можна заблокувати UaSwitch у брандмауері Windows — програма повністю працюватиме без інтернету.

## Перевірка

Повний вихідний код відкритий (ліцензія MIT): https://github.com/uaswitch/UaSwitch. Програму можна зібрати самостійно скриптом `src/build.sh`. Мережеву активність можна перевірити, наприклад, Process Monitor чи TCPView.

Питання й зауваження — у [Issues](https://github.com/uaswitch/UaSwitch/issues).

Розробник: Ruslan Pichkar.

---

# UaSwitch privacy

UaSwitch works at the keyboard level, so it sees everything you type. This is what it does and does not do with that data.

## Typed text

- **Memory only, except corrections.** To fix the layout and place commas, the app keeps the current word and the last few words of the sentence in memory. The buffer is cleared when you click the mouse, switch windows or start a new sentence.
- **Correction journal (this fork).** Every correction is appended to `corrections.tsv`: time, kind, before, after. These are single words, or a few words around a comma; no other text is stored. The app never deletes entries. Turn it off in Settings → Одруки.
- **Password fields.** In password fields (browsers, Telegram, standard Windows dialogs) the app does nothing, even after "Show password". It also never touches "words" that mix letters with digits or symbols (`Qwe12rty`, `p@ss`).
- **The log** contains only technical events ("started", "hooks installed", "password field"). Typed text is never logged. You can open the log from Settings and check.

## Stored on disk

Everything is in `%APPDATA%\UaSwitch`, as plain text files: `settings.ini` (your settings), `autoreplace.txt` (your auto-replace list), `exceptions.txt` (exception words, added when you undo a correction with Backspace), `corrections.tsv` (correction journal), `keys.txt` (per-key press and double-press totals, no text), `uaswitch.log` (technical log, no typed text). All lists are visible and editable in Settings. To remove everything, quit the app and delete this folder.

## Network

- **No telemetry, analytics, ads or accounts.**
- **The app makes no network requests.** This fork removes the update check and its code. The website link and "Повідомити про проблему…" only open your browser when you click them.
- You can block UaSwitch in Windows Firewall; it works fully offline.

## Verification

The full source code is open (MIT): https://github.com/uaswitch/UaSwitch. You can build it yourself with `src/build.sh` and watch its network activity with tools like Process Monitor or TCPView.

Questions and concerns: [Issues](https://github.com/uaswitch/UaSwitch/issues).

Developer: Ruslan Pichkar.
