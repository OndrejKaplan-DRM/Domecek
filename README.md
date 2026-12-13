# CsDoom

Klon enginu DOOM 1 v C# (.NET 8). Čte originální datové soubory WAD a hraje mapy
E1M1 a dál stejně jako původní hra: BSP softwarový renderer 320×200 (volitelně ×2–×4),
35 tiků za sekundu, monstra, zbraně, dveře, výtahy, spínače, teleporty a tajné místnosti.

Grafiku, mapy a zvuky engine nebere ze sebe, ale z WADu. Součástí balíku je
**Freedoom Phase 1** (`wad/freedoom1.wad`, licence BSD), takže hra běží hned.
Kdo má originální `doom1.wad` (shareware) nebo `doom.wad`, dá ho vedle `CsDoom.exe`
nebo do složky `wad` – engine ho najde sám a dá mu přednost.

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
| Celá obrazovka | F11 nebo Alt+Enter |
| Snímek obrazovky | F12 |

Klasické cheaty fungují: `iddqd`, `idkfa`, `idfa`, `idclip`, `iddt`, `idclev11`.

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
a projde herní scénáře: načtení všech 36 map, chůze s kolizemi, otevření dveří,
výtah, souboj pistolí, útok impa, raketa se splash poškozením, exit a přechod na další mapu,
rychlost renderu.

```
dotnet run --project tools/CsDoom.Headless -c Release -- test wad/freedoom1.wad out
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
    Movers.cs               myslitelé pro dveře, výtahy, podlahy, stropy a světelné efekty
    ThingDefs.cs            tabulka všech věcí Doomu 1 (sprity, sekvence, rozměry, příznaky)
    WeaponDefs.cs           animace zbraní
  Audio/SoundMixer.cs       dekódování DMX zvuků, 16kanálový mixér s pozičním zvukem
  Hud/                      status bar, automapa, kreslení textu a obrázků
  GameSession.cs, Menu.cs   menu, postup mapami, mezihra, záblesky palety, cheaty
src/CsDoom.Desktop/         okno, vstup a zvuk přes Raylib-cs
tools/CsDoom.Headless/      PNG snímky a scénářové testy
wad/                        Freedoom Phase 1 + jeho licence
```

## Co zatím chybí (další iterace)

- hudba (MUS → OPL/MIDI syntéza z lumpu GENMIDI)
- ukládání a načítání hry
- závěrečné texty epizod a animovaná mapa mezihry
- Doom 2 věci (chaingunner, revenant, mancubus, archvile…) – engine je na ně připravený, chybí definice
- Nightmare respawn monster, přesná replika náhodného generátoru (demo kompatibilita)

## Licence

Kód: MIT (viz `LICENSE`). Engine je napsán nově podle popisu chování původní hry,
nevychází z GPL zdrojového kódu id Software.
Freedoom: BSD licence, viz `wad/FREEDOOM-COPYING.txt`.
DOOM je ochranná známka id Software; originální WADy nejsou součástí projektu.
