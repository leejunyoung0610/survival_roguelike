#!/usr/bin/env python3
"""
Subset the UI fonts (SIL OFL 1.1) to what the game needs, for a smaller mobile build:
  - ASCII, Latin-1, general punctuation, arrows, shapes, misc symbols (♥ ★), CJK punctuation, Hangul jamo
  - the 2,350 KS X 1001 Hangul syllables (everyday Korean)
  - every character currently used in the string tables (so nothing in the game is ever missing)
tools/validate.py checks that all strings stay inside the covered set (fonts/charset.txt).

Inputs (not committed): Pretendard (npm `pretendard`), Jua (npm `@fontsource/jua`, merged from its subsets).
Usage: python3 tools/fonts/subset_fonts.py <pretendard static/alternative dir> <Jua-Regular.ttf>
"""
import glob
import json
import os
import subprocess
import sys

ROOT = os.path.abspath(os.path.join(os.path.dirname(__file__), "..", ".."))
OUT = os.path.join(ROOT, "unity", "Assets", "Resources", "Fonts")
STRINGS = os.path.join(ROOT, "unity", "Assets", "StreamingAssets", "data", "strings")


def charset():
    cps = set(range(0x20, 0x7F)) | set(range(0xA0, 0x100))
    for a, b in [(0x2000, 0x206F), (0x2190, 0x21FF), (0x2460, 0x24FF), (0x25A0, 0x25FF), (0x2600, 0x26FF),
                 (0x2700, 0x27BF), (0x3000, 0x303F), (0x3130, 0x318F), (0xFF01, 0xFF5E)]:
        cps |= set(range(a, b + 1))
    for cp in range(0xAC00, 0xD7A4):
        try:
            # CPython's euc-kr encodes non-KS X 1001 syllables as 8-byte jamo sequences: keep only 2-byte ones.
            if len(chr(cp).encode("euc-kr")) == 2:
                cps.add(cp)
        except UnicodeEncodeError:
            pass
    for f in glob.glob(os.path.join(STRINGS, "*.json")):
        for v in json.load(open(f, encoding="utf-8")).values():
            if isinstance(v, str):
                cps |= {ord(c) for c in v}
    return cps


def main():
    pre_dir, jua = sys.argv[1], sys.argv[2]
    os.makedirs(OUT, exist_ok=True)
    cps = charset()
    uni = ",".join(f"U+{c:04X}" for c in sorted(cps))
    jobs = [(os.path.join(pre_dir, "Pretendard-Regular.ttf"), "Pretendard-Regular.ttf"),
            (os.path.join(pre_dir, "Pretendard-Bold.ttf"), "Pretendard-Bold.ttf"),
            (jua, "Jua-Regular.ttf")]
    for src, name in jobs:
        dst = os.path.join(OUT, name)
        subprocess.run(["pyftsubset", src, f"--unicodes={uni}", f"--output-file={dst}", "--layout-features=kern,liga,calt,ccmp,locl",
                        "--no-hinting", "--desubroutinize"], check=True)
        print(f"{name}: {os.path.getsize(dst)//1024} KB")
    with open(os.path.join(ROOT, "tools", "fonts", "charset.txt"), "w", encoding="utf-8") as f:
        f.write("".join(chr(c) for c in sorted(cps)))
    print(len(cps), "code points")


if __name__ == "__main__":
    main()
