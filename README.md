# Domeček

Voxelová 3D střílečka v C# (.NET 8) postavená na levelech DOOMu. Z původní hry zůstaly
**mapy, textury, sprity, zvuky a pravidla hry** ze souborů WAD. Vykreslování, modely, pohyb,
umělá inteligence nepřátel a hudba jsou nové.

* **Voxelový svět.** Každá mapa se při načtení převede na skutečné 3D z kostek o hraně 4 jednotky.
  To je dvojnásobné rozlišení originálu v každé ose (mapy DOOMu stojí na mřížce 8 jednotek), takže
  textura 64×64 má 16×16 voxelů. Zdi mají reliéf −3 až +3 voxely podle druhu materiálu: kámen,
  cihly a skála víc, technika a kov méně, dveře skoro vůbec, drsné podlahy ±1. Rohy mají ambientní
  zastínění. Kam vede obloha, je obloha (jako v originále).
* **Pohled nahoru a dolů, skok, přikrčení.** Míří se tam, kam se díváš, jen s úzkou pomocí
  (±4°). Rakety a plasma letí pod úhlem pohledu. Skok vynese asi 28 jednotek. Přikrčený hráč
  je vysoký 32 jednotek, takže projde i nízkými otvory, a pod nízkým stropem nevstane.
* **3D voxeloví nepřátelé a předměty.** Modely se vyřezávají přímo ze spritů WADu:
  * Monstra kreslená z 8 úhlů vznikají jako průnik jejich obrysů ze všech stran (visual hull).
  * Válcové dekorace (sudy, sloupy, lampy) vznikají otočením obrysu na soustruhu.
  * Předměty, mrtvoly a ostatní dekorace jsou nafouknuté jako polštář.
  * Zbraň v ruce je jemný reliéf v rozlišení spritu.

  Funguje to s Freedoomem, originálem i s PWADy s vlastní grafikou. Projektily, výbuchy a efekty
  zůstávají ploché sprity se světlem.
* **Světlo a ostření.** Úbytek světla se vzdáleností je jako v DOOMu, světlo sektorů bliká.
  Až 16 dynamických světel dávají rakety, plasma, ohnivé koule, výbuchy, louče, lampy a záblesk
  výstřelu. Velmi vzdálené a velmi blízké věci se jemně rozmazávají jako při skutečném ostření
  (hloubka ostrosti, dá se vypnout). Zásah, bonus a radiační oblek tónují obraz, nesmrtelnost dává
  inverzní šedou.
* **Chytřejší nepřátelé (přepínatelné).**
  * **Cesta:** hledají cestu přes otvory v mapě, umí projít dveřmi a po schodech.
  * **Varování:** kdo hráče uvidí, probudí sousedy.
  * **Obklíčení:** každý si drží vlastní úhel a vzdálenost kolem hráče.
  * **Pohyb v boji:** po výstřelu uskočí do strany, nestřílí, když mu stojí v cestě spojenec,
    a zraněný si drží odstup.
  * **Úhyby:** na vyšších obtížnostech uhýbají raketám a plasmě.

  Vše je deterministické a přežije uložení i načtení. V menu se dá vrátit původní chování
  („Smart monsters: OFF“).
* **Hudba.** Vylepšila jsem FM syntézu z původní hry:
  * nové syntetizované bicí (kopák, virbl, hi-hat, činely, tomy),
  * stereo rozložení nástrojů, chorus, malý hall a jemný limiter.

  Hudbu ze Suno (nebo jinou) stačí dát do složky `music/` vedle hry, viz níže.
* **Ukládání.** Stav hry se ukládá celý, včetně pohledu, přikrčení a taktiky monster (formát 2).
  Načtená hra pokračuje přesně stejně jako uložená, ověřuje to test.

Součástí balíku jsou **Freedoom Phase 1 a Phase 2** (`wad/`, licence BSD), takže hra běží hned.
Originální `doom1.wad`, `doom.wad` nebo `doom2.wad` stačí dát vedle `Domecek.exe` nebo do složky `wad`.
Když hra najde víc her, nabídne po spuštění výběr.

## Spuštění

Windows: rozbalit a spustit `Domecek.exe` (.NET instalovat není potřeba). Grafická karta musí umět OpenGL 3.3.

```
Domecek.exe [-iwad soubor.wad] [-file pwad.wad] [-warp E1M1 | -warp 1 1] [-skill 1..5] [-window 1600x900] [-fps]
```

Načtení mapy (převod na voxely a stavba meshů) trvá podle velikosti 1–3 s.

## Ovládání

| Akce | Klávesy |
|---|---|
| Pohyb | W/S, úkroky A/D (nebo šipky, Alt + ←/→ úkrok) |
| Rozhlížení | myš (nahoru/dolů lze vypnout v Options), PageUp/PageDown, srovnat pohled: End nebo prostřední tlačítko |
| Střelba | levé tlačítko myši nebo pravý Ctrl |
| Použít (dveře, spínače) | E, F nebo pravé tlačítko myši |
| Skok | mezerník |
| Přikrčit se | C nebo levý Ctrl (držet; v Options lze přepnout na „Crouch toggle“) |
| Zbraně | 1–7, kolečko myši |
| Běh | „Always run“ je zapnutý; Shift ho dočasně obrátí |
| Mapa | Tab, zoom +/- |
| Menu / pauza | Esc |
| Uložit / načíst (6 slotů) | F2 / F3 |
| Rychlé uložení / načtení | F6 / F9 |
| Celá obrazovka | F11 nebo Alt+Enter |
| Snímek obrazovky | F12 |

Klasické cheaty fungují: `iddqd`, `idkfa`, `idfa`, `idclip`, `iddt`, `idclev11`.

**Options:** hlasitost zvuků a hudby, rychlost myši, pohled myší nahoru/dolů, invertovaná myš,
always run, přepínání přikrčení, HUD (moderní / klasický status bar / žádný), zorné pole
(70–120°), hloubka ostrosti, rozlišení vykreslování (25–100 % kvůli slabším grafikám),
chytřejší monstra. Nastavení se ukládá do `settings.ini` vedle uložených her
(`%APPDATA%\Domecek`).

## Vlastní hudba (Suno)

Do složky `music` vedle `Domecek.exe` dej nahrávky pojmenované podle hudebního lumpu originálu,
třeba `D_E1M1.ogg`, `D_INTRO.mp3`, `D_RUNNIN.ogg` (MAP01) nebo `D_INTER.ogg` (mezihra).
Předpona `D_` se může vynechat. Formáty jsou ogg, mp3, wav, flac a qoa. Nahrávka hraje ve smyčce
místo syntezátoru; kde nahrávka chybí, hraje syntezátor. Seznam názvů je v `music/README.txt`.

## Sestavení

Potřeba je .NET 8 SDK.

```
dotnet build -c Release
dotnet run --project src/Domecek.Desktop -c Release
```

Samostatný exe pro Windows (lze sestavit i na Linuxu):

```
dotnet publish src/Domecek.Desktop -c Release -r win-x64 --self-contained true \
  -p:PublishSingleFile=true -p:IncludeNativeLibrariesForSelfExtract=true -p:EnableCompressionInSingleFile=true -o publish/win-x64
```

GitHub Actions (`.github/workflows/build.yml`) na Windows sestaví hru, spustí testy pro Doom
i Doom II a nahraje hotový `Domecek-win-x64` jako artefakt.

## Testy

Testy běží bez okna i bez grafické karty, proto fungují i v CI:

```
dotnet run --project tools/Domecek.Headless -c Release -- test wad/freedoom1.wad test-out
dotnet run --project tools/Domecek.Headless -c Release -- test wad/freedoom2.wad test-out2
```

Ověřují tyto oblasti:

* **Původní pravidla:** dveře, výtahy, souboje, výstupní spínač, ukládání a načítání, hudbu.
* **Voxelový svět:**
  * všechny mapy jdou převést;
  * hráč i věci stojí ve volném prostoru;
  * reliéf nepřesáhne 3 voxely;
  * pohyblivé sektory mají desky;
  * ořezávání podle viditelnosti nikdy neschová nic, co paprsek z oka skutečně vidí.
* **Modely:** všechny snímky všech věcí se dají postavit.
* **Ovládání:** skok, přikrčení, míření pohledem, rakety pod úhlem.
* **Nepřátelé:** hledají cestu, budí sousedy, drží palbu kvůli spojencům a uhýbají raketám.
  Testy to vždy srovnávají s původní AI.
* **Hudba:** bicí, šířka sterea, žádné přebuzení.

Obrázky z testů vykresluje CPU raycaster nad stejnými voxely. Nástroj umí i další příkazy:

```
Domecek.Headless voxels wad/freedoom1.wad E1M1 out      statistiky, řez mapou, náhledy
Domecek.Headless models wad/freedoom1.wad out           arch modelů ze čtyř stran
```

Hra sama umí sérii snímků bez hráče: `Domecek -autoshots složka` (titulek, pohledy, přikrčení,
menu, monstrum, raketa, dveře).

## Jak je to uvnitř

| Část | Soubory |
|---|---|
| WAD, palety, textury, sprity, mapy | `src/Domecek.Core/Wad`, `Graphics`, `Map` |
| Pravidla hry (35 tiků/s), fyzika sektorů, skok, přikrčení, míření | `src/Domecek.Core/Game` |
| Taktika monster | `src/Domecek.Core/Game/World.AI.cs` |
| Materiály a reliéf, voxelizace, pohyblivé desky, meshování, ořez portály | `src/Domecek.Core/Voxel` |
| Modely ze spritů, logo | `src/Domecek.Core/Voxel/ModelBuilder.cs` |
| Hudba: OPL syntéza, bicí, efekty | `src/Domecek.Core/Audio` |
| Menu, HUD, mapa, ukládání | `src/Domecek.Core/GameSession.cs`, `Menu.cs`, `Hud/` |
| Okno, vstup, zvuk, nahraná hudba | `src/Domecek.Desktop` |
| GPU: instancované stěny, shadery, světla, hloubka ostrosti | `src/Domecek.Desktop/Render` |

Technické podrobnosti:

* Kolize a pohyb zůstávají po sektorech jako v DOOMu, takže mapy se hrají tak, jak byly
  navržené. Voxely jsou jejich věrná 3D podoba.
* Každá stěna voxelu je na GPU jen 16 bajtů. Vertex shader z nich staví trojúhelníky
  (instancing). E1M1 má asi 1,7 milionu stěn a zabere 26 MB.
* Kreslí se jen to, co je vidět skrz otvory od hráče (portály) a co leží v zorném poli.
  Celé skupiny stěn otočené od kamery se přeskakují.
* Dveře, výtahy a drtiče jsou samostatné desky, které se posouvají. Spínače a změny textur
  přestaví jen dotčené kusy.
* Animované textury se mění v tabulce materiálů na GPU bez přestavby.

## Licence

Kód: MIT (viz `LICENSE`). Freedoom: BSD (viz `wad/FREEDOOM-COPYING.txt`).
DOOM je ochranná známka id Software; Domeček s ní není spojen. Originální WADy se nepřikládají.
