# src/model/build_forms.py
"""Будує src/forms.bin.gz — повний набір українських словоформ для виправлення одруків.

Джерело: український словник hunspell проєкту spell-uk / dict_uk з репозиторію LibreOffice
(https://github.com/LibreOffice/dictionaries/tree/master/uk_UA), ліцензія MPL 1.1.
Похідний файл forms.bin.gz поширюється за тією ж ліцензією MPL 1.1.

    python3 build_forms.py uk_UA.aff uk_UA.dic ../forms.bin.gz [forms.txt]

Чому не unmunch: він губить форми, які утворюються ланцюжком суфіксів («друкую», «аналізує»),
а відсутня в наборі форма означає, що правильне слово могло б вважатися одруком.

Формат файлу (little-endian uint32), читає WordSet.cs:
    [0] сигнатура 0x31474644 («DFG1»), [1] кількість ребер, [2] індекс першого ребра кореня, далі ребра.
    Ребро: біти 0–5 — номер літери в ALPHABET, біт 6 — тут закінчується слово,
           біт 7 — останнє ребро вузла, біти 8–31 — індекс першого ребра наступного вузла (0 — немає).
Це мінімальний автомат (DAWG): спільні закінчення зберігаються один раз, тому мільйони форм
займають кілька мегабайтів і перевіряються без розпакування у звичайний список.
"""
import gzip
import re
import struct
import sys
from collections import defaultdict

ALPHABET = "абвгґдеєжзиіїйклмнопрстуфхцчшщьюя'-"  # той самий порядок — у WordSet.cs
MAGIC = 0x31474644
MAX_CHAIN = 3  # найдовший ланцюжок афіксів, який дозволяє hunspell


def read_aff(path):
    rules = {"SFX": defaultdict(list), "PFX": defaultdict(list)}
    cross, special = {}, {}
    header = set()
    for line in open(path, encoding="utf8"):
        p = line.split()
        if not p:
            continue
        if p[0] in ("NEEDAFFIX", "FORBIDDENWORD", "NOSUGGEST", "ONLYINCOMPOUND"):
            special[p[0]] = p[1]
        if p[0] not in rules or len(p) < 4:
            continue
        kind, flag = p[0], p[1]
        if (kind, flag) not in header:  # перший рядок групи: SFX flag Y 12
            header.add((kind, flag))
            cross[(kind, flag)] = p[2] == "Y"
            continue
        strip = "" if p[2] == "0" else p[2]
        add, _, cont = p[3].partition("/")
        add = "" if add == "0" else add
        cond = p[4] if len(p) > 4 else "."
        pattern = "" if cond == "." else (cond + "$" if kind == "SFX" else "^" + cond)
        rules[kind][flag].append((strip, add, cont, re.compile(pattern)))
    return rules, cross, special


def expand(aff, dic):
    rules, cross, special = read_aff(aff)
    need, forbidden = special.get("NEEDAFFIX"), special.get("FORBIDDENWORD")
    result, banned = set(), set()

    def suffixes(word, flags, depth):
        """(форма, прапорці, чи дозволено префікси) — разом із самим словом."""
        if not (need and need in flags):
            yield word, True
        if depth == MAX_CHAIN:
            return
        for f in flags:
            for strip, add, cont, cond in rules["SFX"].get(f, ()):
                if word.endswith(strip) and cond.search(word):
                    base = word[: len(word) - len(strip)] if strip else word
                    for w, _ in suffixes(base + add, cont, depth + 1):
                        yield w, cross[("SFX", f)]

    first = True
    for line in open(dic, encoding="utf8"):
        if first:
            first = False
            continue
        entry = line.split("\t")[0].strip().split(" ")[0]
        word, _, flags = entry.partition("/")
        if not word:
            continue
        if forbidden and forbidden in flags:
            banned.add(word)
            continue
        for w, may_prefix in suffixes(word, flags, 0):
            result.add(w)
            if not may_prefix and w != word:
                continue
            for f in flags:
                for strip, add, _, cond in rules["PFX"].get(f, ()):
                    if w.startswith(strip) and cond.search(w) and (w == word or cross[("PFX", f)]):
                        result.add(add + w[len(strip):])
    return result - banned


def build_dawg(words):
    """Мінімальний автомат за алгоритмом Дачука для відсортованих слів."""
    index = {c: i for i, c in enumerate(ALPHABET)}
    register = {}      # підпис вузла -> номер першого ребра
    edges = [0]        # нульове ребро зайняте: 0 означає «немає продовження»

    def freeze(node):
        """node: список [літера, кінець слова, дочірній вузол або номер]. Повертає номер першого ребра."""
        if not node:
            return 0
        key = tuple((c, end, child) for c, end, child in node)
        if key in register:
            return register[key]
        start = len(edges)
        for i, (c, end, child) in enumerate(node):
            edges.append(c | (64 if end else 0) | (128 if i == len(node) - 1 else 0) | (child << 8))
        register[key] = start
        return start

    stack = [[]]       # вузли поточного слова, ще не «заморожені»
    prev = []
    for w in words:
        cur = [index[c] for c in w]
        common = 0
        while common < min(len(prev), len(cur)) and prev[common] == cur[common]:
            common += 1
        while len(stack) - 1 > common:
            child = freeze(stack.pop())
            stack[-1][-1][2] = child
        for c in cur[common:]:
            stack[-1].append([c, False, 0])
            stack.append([])
        stack[-2][-1][1] = True
        prev = cur
    while len(stack) > 1:
        child = freeze(stack.pop())
        stack[-1][-1][2] = child
    return edges, freeze(stack[0])


def main():
    aff, dic, dst = sys.argv[1:4]
    allowed = set(ALPHABET)
    words = set()
    for w in expand(aff, dic):
        w = w.replace("ʼ", "'").replace("’", "'").lower()
        if w and all(c in allowed for c in w) and w[0] not in "'-" and w[-1] not in "'-":
            words.add(w)
    words = sorted(words, key=lambda w: [ALPHABET.index(c) for c in w])
    if len(sys.argv) > 4:
        open(sys.argv[4], "w", encoding="utf8").write("\n".join(words) + "\n")
    edges, root = build_dawg(words)
    assert len(edges) < 1 << 24, "індекс ребра не вміщується у 24 біти"
    data = struct.pack(f"<{len(edges) + 3}I", MAGIC, len(edges), root, *edges)
    packed = gzip.compress(data, 9, mtime=0)
    open(dst, "wb").write(packed)
    print(f"словоформ {len(words)}, ребер {len(edges)}, у пам'яті {len(data) // 1024} КБ, файл {len(packed) // 1024} КБ")


if __name__ == "__main__":
    main()
