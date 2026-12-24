# Domeček: pravidla pro každou sešnu

3D střílečka v C# (.NET 8, Raylib-cs 8.1.0) nad levely DOOMu. Repo je zdroj pravdy: stav, úkoly a rozhodnutí jsou tady, ne v chatu.

## Na začátku

1. Přečti `docs/STAV.md` (co je hotové, čísla, ověřeno/neověřeno) a `TODO.md` (co dál, v pořadí).
2. Přečti `.std/lessons.md` a v `.std/digest.md` sekce Varování a Znovu zvážit.
3. Připoj repo STANDARDS (`add_repo` OndrejKaplan-DRM/STANDARDS, mělký klon) a spusť
   `python3 <STANDARDS>/scripts/std.py session start "co dnes" --repo .`
4. Ověř prostředí: `dotnet build -c Release` a testy níže (Freedoom 1 trvá ~40 s).

## Kde co je

| Otázka | Soubor |
|---|---|
| Stav, architektura, čísla, ověřeno / neověřeno | `docs/STAV.md` |
| Co se dělá teď a v jakém pořadí | `TODO.md` |
| Kde je který soubor a k čemu je | `docs/MAP.md` (generuje `python3 tools/map.py`) |
| Proč je to takhle, co nefungovalo | `.std/journal.jsonl` (záznamy `dec`, `exp`), výtah `.std/digest.md` |
| Licence assetů a závislostí | `credits.json`, `wad/FREEDOOM-COPYING.txt`, `src/Domecek.Desktop/fonts/OFL-*.txt` |
| Historie verzí | `CHANGELOG.md` (verze v `src/Domecek.Desktop/Domecek.Desktop.csproj` a `project.json`) |

## Příkazy

```
dotnet build -c Release
dotnet run --project tools/Domecek.Headless -c Release -- test wad/freedoom1.wad test-out/doom     # 60 testů
dotnet run --project tools/Domecek.Headless -c Release -- test wad/freedoom2.wad test-out/doom2    # 69 testů
dotnet run --project tools/Domecek.Headless -c Release -- creatures <složka> [jména]               # arch tvorů (CPU)
DOMECEK_SHOTS=lab xvfb-run -s "-screen 0 1280x720x24" dotnet run --project src/Domecek.Desktop -c Release -- -autoshots <složka>
```

Snímky okna v sandboxu: Xvfb + `LIBGL_ALWAYS_SOFTWARE=1` (llvmpipe, ~140 ms na snímek 960×540, výkon se tu neměří).
Windows exe staví a testuje CI (`.github/workflows/build.yml`, artefakt `Domecek-win-x64`).

## Pravidla

- Zdroj je `src/` a `tools/`; `publish/`, `bin/`, `obj/`, `test-out/` se neverzují a needitují.
- Verze: při vydání zvednout `<Version>` v csproj, `version` v `project.json` a záznam v `CHANGELOG.md` (vše stejně).
- Nové nastavení: pole v `GameSession`, řádek v `SaveSettings`, větev v `ApplySetting`, položka v `Menu`, text v `Lang`
  (zatím 5 míst; sjednocení do jednoho schématu je v `TODO.md`).
- Souřadnice: render = (mapa x, mapa z, −mapa y); model tvora x vpřed, y vlevo, z nahoru; `Pose.R(v) = (x, z, −y)`.
  System.Numerics → Raymath přes `Matrix4x4.Transpose`; `Raymath.MatrixMultiply(a, b)` = nejdřív a, pak b.
- Pokus, rozhodnutí, chyba s příčinou → `std.py log …` hned, ne na konci. Chyba s odkazem na test (`--ref`).
- Před commitem: oba testy výše zelené. Commit jako Ondřej Kaplan (viz `docs/STAV.md` → Git), push na `main`.
- Soubory nad 600 řádků nerozšiřovat, ale dělit (seznam v `docs/MAP.md`, značka ⚠).

## Standardy

Projekt se řídí `github.com/OndrejKaplan-DRM/STANDARDS` (skill sw-standardy), etapa S1, typ `app`.
Katalog zatím nezná C#: G1 a D3 jsou výjimky v `.std/waivers.json`, kódové kontroly B a C se měří ručně
(postup v `docs/STAV.md` → Standardy). Na konci sešny:

```
python3 <STANDARDS>/scripts/std.py session end "shrnutí" --repo .
awk '!s[$0]++' <STANDARDS>/denik/journal/domecek.jsonl .std/journal.jsonl > /tmp/j && mv /tmp/j <STANDARDS>/denik/journal/domecek.jsonl
python3 <STANDARDS>/scripts/std.py digest --global <STANDARDS>/denik/journal --out <STANDARDS>/denik/global.md
```

pak commit a push do STANDARDS (`git pull --rebase` předem). Nové lekce do `.std/lessons.md` (max 40 řádků).
