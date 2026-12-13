# CsDoom

Klon enginu DOOM v C# (.NET 8). Čte originální datové soubory WAD a hraje DOOM, The Ultimate DOOM
i DOOM II: BSP softwarový renderer 320×200 (volitelně ×2–×4), 35 tiků za sekundu, všechna monstra
včetně archvila, zbraně včetně super brokovnice, dveře, výtahy, spínače, teleporty, tajné místnosti,
ukládání hry a hudba přes FM syntézu ve stylu čipu OPL2 (AdLib/Sound Blaster).

Grafiku, mapy, zvuky a hudbu engine nebere ze sebe, ale z WADu. Součástí balíku jsou
**Freedoom Phase 1 a Phase 2** (`wad/freedoom1.wad`, `wad/freedoom2.wad`, licence BSD), takže hra běží hned.
Kdo má originální `doom1.wad`, `doom.wad` nebo `doom2.wad`, dá ho vedle `CsDoom.exe` nebo do složky `wad`.
Když engine najde víc her, nabídne po spuštění výběr.

## Spuštění

Windows: rozbalit a spustit `CsDoom.exe` (.NET instalovat není potřeba).

```
CsDoom.exe [-iwad soubor.wad] [-file pwad.wad] [-warp E1M1 | -warp 1 1] [-skill 1..5] [-scale 1..4] [-window 1280x960]
```

`-scale 2` (výchozí) renderuje 640×400, `-scale 1` přesně jako originál 320×200.
Obraz se vždy zobrazí v poměru 4:3, jak ho lidé viděli na CRT monitorech.

## Ovládání

| Akce | Klávesy |
|---|---|
| Pohyb | W/S nebo šipky ↑/↓, úkroky A/D (Alt + ←/→) |
| Otáčení | myš nebo šipky ←/→ |
| Střelba | levé tlačítko myši nebo Ctrl |
| Použít (dveře, spínače) | mezerník, E nebo pravé tlačítko myši |
| Zbraně | 1–7, kolečko myši |
| Běh | „Always run“ je zapnutý; Shift ho dočasně obrátí |
| Mapa | Tab, zoom +/- |
| Menu / pauza | Esc |
| Uložit / načíst (menu se 6 sloty) | F2 / F3 |
| Rychlé uložení / načtení | F6 / F9 |
| Celá obrazovka | F11 nebo Alt+Enter |
| Snímek obrazovky | F12 |

Klasické cheaty fungují: `iddqd`, `idkfa`, `idfa`, `idclip`, `iddt`, `idclev11`.

Uložené hry jsou v `%APPDATA%\CsDoom\saves`. Uložení obsahuje celý stav úrovně včetně generátoru
náhody, takže načtená hra pokračuje přesně stejně jako původní (ověřuje to test).
Hlasitost zvuků i hudby, rychlost myši, status bar a „always run“ jsou v menu Options.

## Sestavení

Potřeba je .NET 8 SDK.

```
dotnet build -c Release
dotnet run --project src/CsDoom.Desktop -c Release
```

Samostatné exe pro Windows (lze sestavit i z Linuxu):

```
dotnet publish src/CsDoom.Desktop -c Release -r win-x64 --self-contained true ^
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true ^
  -p:EnableCompressionInSingleFile=true -p:DebugType=none -o publish/win-x64
```

## Testy bez okna

`tools/CsDoom.Headless` spustí engine bez grafického okna, vyrenderuje snímky do PNG
a projde herní scénáře (Freedoom 1: 30 testů, Freedoom 2: 39 testů): načtení všech map, chůze
s kolizemi, dveře, výtah, souboj, útok impa, raketa, exit a další mapa, sprite pro každý snímek
každé věci, uložení a načtení s bitově shodným pokračováním 20 s hry, poškozený save,
hudba (parser MUS, výška tónu, úroveň a rychlost syntézy) a pro Doom II archvile oživující mrtvolu,
naváděné střely revenanta, pain elemental, mancubus, chaingunner, super brokovnice a spouštěč MAP07.

```
dotnet run --project tools/CsDoom.Headless -c Release -- test wad/freedoom1.wad out
dotnet run --project tools/CsDoom.Headless -c Release -- test wad/freedoom2.wad out2
dotnet run --project tools/CsDoom.Headless -c Release -- render wad/freedoom1.wad E1M1 out 2
```

Stejné testy běží v GitHub Actions na Windows (`.github/workflows/build.yml`), který
zároveň vyrobí stažitelný balík `CsDoom-win-x64`.

## Struktura

```
src/CsDoom.Core/            engine bez závislostí (lze testovat headless)
  Wad/WadFile.cs            čtení IWAD/PWAD, přepis lumpů pozdějšími soubory
  Graphics/                 paleta a colormapy, formát patch, textury, flaty, sprity, animace
  Map/                      typy mapy (vertexy, čáry, sektory, segy, BSP uzly), načtení, blockmap, REJECT
  Render/                   softwarový renderer: BSP průchod, stěny, podlahy, nebe, sprity, zbraň
  Game/                     simulace 35 Hz
    World.cs                smyčka, spawn, stavové automaty
    World.Movement.cs       kolize přes blockmap, schody, sklouzávání po zdech, drcení
    World.Combat.cs         hitscan s automatickým mířením, viditelnost, poškození, výbuchy, střely
    World.Monsters.cs       AI: hledání hráče, hluk, pohyb v 8 směrech, útoky, bossové
    World.Specials.cs       speciální čáry a sektory: dveře, výtahy, podlahy, stropy, světla, spínače, teleport
    World.Player.cs         pohyb hráče, kývání pohledu, zbraně, sbírání předmětů
    World.Doom2.cs          chování monster Doomu II (archvile, revenant, mancubus, pain elemental, Icon of Sin…)
    World.Save.cs           uložení a obnova celého stavu úrovně
    SaveRegistry.cs         stabilní číslování typů věcí a animačních stavů pro uložené hry
    Movers.cs               myslitelé pro dveře, výtahy, podlahy, stropy a světelné efekty
    ThingDefs.cs            tabulka věcí Doomu (sprity, sekvence, rozměry, příznaky)
    ThingDefs.Doom2.cs      věci Doomu II
    WeaponDefs.cs           animace zbraní
  Audio/SoundMixer.cs       dekódování DMX zvuků, 16kanálový mixér s pozičním zvukem
  Audio/MusicScore.cs       čtení hudby ve formátu MUS (originál) i MIDI (Freedoom)
  Audio/OplSynth.cs         banka nástrojů GENMIDI a FM syntéza ve stylu OPL2 (18 hlasů)
  Hud/                      status bar, automapa, kreslení textu a obrázků
  GameSession.cs, Menu.cs   menu, postup mapami, mezihra, záblesky palety, cheaty
src/CsDoom.Desktop/         okno, vstup a zvuk přes Raylib-cs
tools/CsDoom.Headless/      PNG snímky a scénářové testy
wad/                        Freedoom Phase 1 a 2 + licence
```

## Co zatím chybí (další iterace)

- závěrečné texty epizod a animovaná mapa mezihry (WIMAP)
- psaní vlastního názvu uložené pozice (zatím mapa, čas a datum)
- přesná replika náhodného generátoru a dem (.lmp) a respawn monster na Nightmare
- cycle-exact emulace OPL3 (současná syntéza je věrná aproximace, ne emulace čipu)

## Licence

Kód: MIT (viz `LICENSE`). Engine je napsán nově podle popisu chování původní hry,
nevychází z GPL zdrojového kódu id Software.
Freedoom: BSD licence, viz `wad/FREEDOOM-COPYING.txt`.
DOOM je ochranná známka id Software; originální WADy nejsou součástí projektu.
