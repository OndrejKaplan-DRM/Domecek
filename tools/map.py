#!/usr/bin/env python3
"""Vygeneruje docs/MAP.md: soubory C#, řádky a účel z prvního /// <summary> nebo komentáře.

Spuštění z kořene repa:  python3 tools/map.py
Jen standardní knihovna Pythonu 3.9+. Nástroj sw-standardy (std map) zatím C# nečte.
"""
import os
import re
import sys

ROOT = os.path.dirname(os.path.dirname(os.path.abspath(__file__)))
SKIP = {"bin", "obj", ".git", "publish", "test-out"}
SUMMARY = re.compile(r"///\s*<summary>\s*(.*?)\s*(?:</summary>|$)")
COMMENT = re.compile(r"^\s*//\s*(.+)")


def purpose(lines):
    for i, line in enumerate(lines[:60]):
        m = SUMMARY.search(line)
        if m:
            text = m.group(1)
            j = i + 1
            while not text.endswith(".") and j < len(lines) and lines[j].strip().startswith("///") and "</summary>" not in lines[j - 1]:
                text += " " + lines[j].strip().lstrip("/").replace("</summary>", "").strip()
                j += 1
            return re.sub(r"<[^>]+>", "", text).strip()
    for line in lines[:15]:
        m = COMMENT.match(line)
        if m:
            return m.group(1).strip()
    return ""


def main():
    rows = []
    for folder in ("src", "tools"):
        for d, dirs, files in os.walk(os.path.join(ROOT, folder)):
            dirs[:] = sorted(x for x in dirs if x not in SKIP)
            for f in sorted(files):
                if not f.endswith((".cs", ".py")):
                    continue
                path = os.path.join(d, f)
                with open(path, encoding="utf-8") as fh:
                    lines = fh.read().split("\n")
                rows.append((os.path.relpath(path, ROOT).replace(os.sep, "/"), len(lines), purpose(lines)))
    out = ["# Mapa projektu", "", "GENEROVÁNO: `python3 tools/map.py` (needitovat ručně).", "",
           f"Souborů: {len(rows)}, řádků celkem: {sum(r[1] for r in rows)}.", ""]
    current = None
    for rel, n, p in rows:
        folder = rel.rsplit("/", 1)[0]
        if folder != current:
            out += ["", f"## {folder}", "", "| Soubor | Řádků | Účel |", "|---|---:|---|"]
            current = folder
        flag = " ⚠" if n > 600 else ""
        out.append(f"| `{rel.rsplit('/', 1)[1]}` | {n}{flag} | {p.replace('|', '/')} |")
    out += ["", "⚠ = nad 600 řádků (mez B1 katalogu sw-standardy).", ""]
    os.makedirs(os.path.join(ROOT, "docs"), exist_ok=True)
    with open(os.path.join(ROOT, "docs", "MAP.md"), "w", encoding="utf-8") as fh:
        fh.write("\n".join(out))
    print(f"docs/MAP.md: {len(rows)} souborů")


if __name__ == "__main__":
    sys.exit(main())
