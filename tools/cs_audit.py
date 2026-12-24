#!/usr/bin/env python3
"""Ruční měření C# mezemi katalogu sw-standardy (B1, B2, B5, C2, E2, G5), dokud std check C# nečte.

Spuštění: python3 tools/cs_audit.py .   (jen standardní knihovna; čísla C2 zahrnují i tabulky dat DOOMu)
"""
import collections
import os
import re
import sys

root = sys.argv[1] if len(sys.argv) > 1 else "."
files = []
for d, _, fs in os.walk(root):
    if any(p in d for p in ('/bin', '/obj', '/.git', '/publish')): continue
    files += [os.path.join(d, f) for f in fs if f.endswith('.cs')]
long_funcs = []; commented = []; nums = collections.defaultdict(set); keyfiles = set(); console = []
sig = re.compile(r'^\s*(?:(?:public|private|internal|protected|static|override|virtual|sealed|async|unsafe|readonly|partial)\s+)*[\w<>\[\],.? ]+\s+(\w+)\s*\([^;]*\)\s*(?:where [^{]*)?$')
for f in files:
    rel = os.path.relpath(f, root)
    L = open(f, encoding='utf-8').read().split('\n')
    # functions: signature line followed by '{' line or ending with '{'
    i = 0
    while i < len(L):
        line = L[i]
        m = sig.match(line.rstrip(' {'))
        if m and m.group(1) not in ('if','for','foreach','while','switch','using','lock','catch','return','new') and ('{' in line or (i+1 < len(L) and L[i+1].strip() == '{')):
            depth = 0; started = False; j = i
            while j < len(L):
                depth += L[j].count('{') - L[j].count('}')
                if '{' in L[j]: started = True
                if started and depth <= 0: break
                j += 1
            n = j - i + 1
            if n > 80: long_funcs.append((n, rel, m.group(1), i + 1))
        i += 1
    run = 0
    for k, line in enumerate(L):
        s = line.strip()
        if re.match(r'//\s*[\w.]+\s*(\(|=|;|\{|\}|\.)', s) and (s.endswith(';') or s.endswith('{') or s.endswith('}')):
            run += 1
        else:
            if run >= 6: commented.append((rel, k - run + 1, run))
            run = 0
        code = re.sub(r'"([^"\\]|\\.)*"', '', line.split('//')[0])
        for n in re.findall(r'(?<![\w.])(\d+\.\d+|\d{2,})(?:f|d)?(?![\w.])', code):
            if n not in ('10', '100', '1000', '255', '256', '0.5', '1.0', '2.0', '16', '32', '64', '128', '12', '60', '90', '180', '360', '1024', '2048'):
                nums[n].add(rel)
        if re.search(r'IsKey(Pressed|Down|Released)|GetKeyPressed|GetCharPressed', code): keyfiles.add(rel)
        if re.search(r'Console\.(Write|Error)', code) and 'Headless' not in rel: console.append(rel)
print('souborů .cs', len(files))
print('B2 funkce nad 80 řádků:', len(long_funcs))
for x in sorted(long_funcs, reverse=True)[:15]: print('  ', x)
print('B5 bloky zakomentovaného kódu (6+):', commented)
rep = sorted(((n, sorted(s)) for n, s in nums.items() if len(s) >= 3), key=lambda x: -len(x[1]))
print('C2 čísla ve 3+ souborech:', len(rep))
for n, s in rep[:25]: print('  ', n, len(s), [os.path.basename(x) for x in s][:6])
print('E2 soubory čtoucí klávesy:', sorted(keyfiles))
print('G5 Console mimo Headless:', collections.Counter(console))
