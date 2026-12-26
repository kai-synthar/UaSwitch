#!/usr/bin/env bash
# tests/typos/run.sh
# Тести одруків, «дзвону» клавіш і журналу. Код програми — справжній; у копії Native.cs кілька функцій
# Windows замінено «екраном» у пам'яті (клас Fake). Потрібно те саме, що й для src/build.sh.
#   bash tests/typos/run.sh                      — тести
#   bash tests/typos/run.sh слова.tsv [англ.tsv] — статистика на списках частот
set -euo pipefail
HERE=$(cd "$(dirname "$0")" && pwd)
SRC="$HERE/../../src"
R=${REFS:-/usr/lib/mono/4.8-api}
DOTNET_DIR=$(dirname "$(readlink -f "$(command -v dotnet)")")
CSC=$(ls "$DOTNET_DIR"/sdk/*/Roslyn/bincore/csc.dll | sort -V | tail -1)
TMP=$(mktemp -d)
trap 'rm -rf "$TMP"' EXIT

python3 - "$SRC/Native.cs" "$TMP/Native.cs" <<'PY'
import re
import sys

FAKES = {
    "CallNextHookEx": "IntPtr.Zero",
    "GetCurrentThreadId": "1",
    "SendInput": "Fake.SendInput(pInputs)",
    "GetForegroundWindow": "(IntPtr)7",
    "GetKeyboardLayout": "Fake.Layout",
    "GetKeyboardLayoutList": "Fake.GetKeyboardLayoutList(n, list)",
    "GetGUIThreadInfo": "false",
    "PostMessage": "Fake.PostMessage(msg, lParam)",
    "GetKeyState": "0",
    "GetAsyncKeyState": "0",
    "MapVirtualKeyEx": "code",
    "AttachThreadInput": "false",
}
text = open(sys.argv[1], encoding="utf8").read()
for name, body in FAKES.items():
    text, n = re.subn(r"\[DllImport[^\]]*\]\s*(public|private) static extern ([\w]+) " + name + r"\(([^;]*)\);",
                      lambda m: f"{m[1]} static {m[2]} {name}({m[3]}) => {body};", text)
    assert n == 1, name
for pattern, repl in (
    (r"\[DllImport[^\]]*\]\s*public static extern uint GetWindowThreadProcessId\([^;]*\);",
     "public static uint GetWindowThreadProcessId(IntPtr hWnd, out uint pid) { pid = (uint)System.Diagnostics.Process.GetCurrentProcess().Id; return 1; }"),
    (r"\[DllImport[^\]]*\]\s*public static extern int ToUnicodeEx\([^;]*\);",
     "public static int ToUnicodeEx(uint vk, uint scan, byte[] keyState, char[] buf, int bufSize, uint flags, IntPtr hkl) => Fake.ToUnicodeEx(vk, keyState, buf, hkl);"),
    (r"\[DllImport[^\]]*\]\s*private static extern int GetClassName\([^;]*\);",
     'private static int GetClassName(IntPtr hWnd, System.Text.StringBuilder sb, int max) { sb.Append("Fake"); return 4; }'),
):
    text, n = re.subn(pattern, lambda _: repl, text)
    assert n == 1, pattern
open(sys.argv[2], "w", encoding="utf8").write(text)
PY

RES=()
for f in uk.txt.gz en.txt.gz apo.txt.gz g.txt.gz ru.txt.gz forms.bin.gz; do RES+=("-resource:$SRC/$f,UaSwitch.$f"); done
FILES=()
while IFS= read -r -d '' f; do FILES+=("$f"); done < <(find "$SRC" -maxdepth 1 -name '*.cs' ! -name Program.cs ! -name Native.cs -print0)
dotnet "$CSC" -nologo -noconfig -nostdlib+ -target:exe -langversion:latest -nullable:enable -optimize+ -warn:0 "-out:$TMP/TypoTests.exe" \
  -r:$R/mscorlib.dll -r:$R/System.dll -r:$R/System.Core.dll -r:$R/System.Drawing.dll -r:$R/System.Windows.Forms.dll -r:$R/Accessibility.dll \
  -r:$R/Facades/System.Runtime.dll -r:$R/Facades/System.ValueTuple.dll "${RES[@]}" "${FILES[@]}" "$TMP/Native.cs" "$HERE/TypoTests.cs"
# Журнал, винятки й лічильник — у тимчасовій теці, а не у справжній %APPDATA%
export XDG_CONFIG_HOME="$TMP/config" APPDATA="$TMP/config"
mkdir -p "$XDG_CONFIG_HOME"
mono "$TMP/TypoTests.exe" "$@"
