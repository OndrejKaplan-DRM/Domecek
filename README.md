# Domeček

3D střílečka v C# (.NET 8) postavená na levelech DOOMu. Z původní hry zůstaly **mapy, textury,
zvuky a pravidla hry** ze souborů WAD. Vykreslování, modely, animace, pohyb, umělá inteligence
nepřátel, rozhraní a hudba jsou nové.

## Co je nového ve verzi 2.0

* **Voxely 0,5 cm.** Jednotka DOOMu je asi 3,1 cm (hráč měří 56 jednotek, tedy 1,75 m).
  Voxel má 1/6 jednotky, tedy asi 0,52 cm, a každý pixel původní textury je 6 × 6 voxelů.
  * Zdi, podlahy a stropy mají přesnou geometrii mapy. Voxely se počítají v shaderu přímo na
    povrchu: paprsek z oka prochází sloupci voxelů (2D DDA v prostoru textury), takže reliéf
    má skutečnou hloubku, paralaxu, boční stěny a vzájemný zákryt.
  * Reliéf je −3 až +3 voxely podle materiálu. Kámen, cihly a skála mají nejvíc, kov a technika
    méně, dveře, světla a spínače nejméně, kapaliny žádný.
  * Barvy jsou plynule interpolované mezi původními pixely (Catmull-Rom). Navíc každý voxel
    dostane jemné zrno, takže původní pixely nejsou vidět jako bloky.
  * V dálce, kde je voxel menší než pixel obrazovky, přechází povrch plynule na filtrovanou
    texturu.
* **Noví 3D nepřátelé.** Všech 18 typů monster z DOOMu i DOOMu II jsou nové procedurální modely
  z voxelů 0,5 cm. Návrhy vycházejí z přibalené sady Freedoom.
  * Každý tvor má kostru z tuhých dílů. Díly jsou poskládané z hladkých SDF tvarů (koule,
    elipsoidy, kužely, kvádry s oblými hranami) s výřezy (tlamy, oči) a malovanými detaily.
  * Animace se počítá z toho, v jakém stavu je hra: chůze, míření a výstřel, hod, úder, bolest,
    smrt a vstání z mrtvých. Mezi stavy přechází plynule, ne skokem mezi obrázky.
  * Mrtvoly zůstávají ležet. Roztrhaný tvor se rozletí na kusy, které dopadnou na zem.
  * Nic se neotáčí za kamerou. Každý tvor má tři úrovně detailu (0,5 cm, 1,5 cm, 4,7 cm)
    podle vzdálenosti.
  * Mrtví vojáci, skřeti a další mrtvoly rozmístěné v mapách jsou titíž tvorové vleže.
* **Předměty, dekorace a zbraň v ruce** jsou také z voxelů 0,5 cm. Vznikají ze spritů:
  * kulaté věci (sudy, lampy, sloupy, lékárničky, koule) se otočí na soustruhu;
  * zbraně ležící na zemi leží naplocho;
  * ostatní věci jsou reliéf, nejsilnější uprostřed;
  * zbraň v ruce je jemný reliéf v rozlišení 6× vyšším, než měl sprite.
* **Nové rozhraní** v plném rozlišení okna, bez zvětšené grafiky 320 × 200.
  * Písma Anton a Fira Sans (licence OFL), čeština i angličtina.
  * Menu se dá ovládat myší: najetí, klik, kolečko, posuvníky tahem.
  * Nastavení je rozdělené na Ovládání, Obraz, Zvuk a Hru, se stránkou kláves a nápovědou
    ke každé položce.
  * Nový HUD, automapa, zprávy, mezihra s počítáním skóre a 3D logo z voxelů.
* **Skok a přikrčení:** mezerník a C nebo levý Ctrl. Najdeš je i v menu a na stránce Klávesy.

Zůstává:

* pohled nahoru a dolů s mířením;
* chytřejší nepřátelé, kteří obcházejí, uhýbají a nestřílí si do zad (lze vypnout);
* dynamická světla a lehká hloubka ostrosti;
* vylepšená FM hudba a podpora vlastní hudby (Suno);
* přesné ukládání a načítání.

Součástí balíku jsou **Freedoom Phase 1 a Phase 2** (`wad/`, licence BSD), takže hra běží hned.
Originální `doom1.wad`, `doom.wad` nebo `doom2.wad` stačí dát vedle `Domecek.exe` nebo do složky
`wad`. Modely nepřátel mají podobu podle Freedoomu i s originálními WADy.

## Spuštění

Windows: rozbalit a spustit `Domecek.exe` (.NET instalovat není potřeba). Grafická karta musí umět
OpenGL 3.3. Na slabší grafice pomůže v nastavení **Obraz** snížit **Detail povrchů** (Střední =
kratší sledování voxelů, Nízký = bez reliéfu) nebo **Rozlišení scény**.

```
Domecek.exe [-iwad soubor.wad] [-file pwad.wad] [-warp E1M1 | -warp 1 1] [-skill 1..5] [-window 1600x900] [-fps]
```

Modely nepřátel se staví na pozadí při prvním setkání (0,1–5 s podle velikosti). Do té doby
stojí na jejich místě původní obrázek.

## Ovládání

| Akce | Klávesy |
|---|---|
| Pohyb | W/S, úkroky A/D (nebo šipky, Alt + ←/→ úkrok) |
| Rozhlížení | myš, PageUp/PageDown, srovnat pohled: End nebo prostřední tlačítko |
| Střelba | levé tlačítko myši nebo pravý Ctrl |
| Použít (dveře, spínače) | E, F nebo pravé tlačítko myši |
| Skok | mezerník |
| Přikrčit se | C nebo levý Ctrl (držet; v nastavení lze přepnout na přepínač) |
| Zbraně | 1–7, kolečko myši |
| Běh | „Vždy běžet“ je zapnuté; Shift ho dočasně obrátí |
| Mapa | Tab, zoom +/- |
| Menu / pauza | Esc (v menu i pravé tlačítko myši) |
| Uložit / načíst (6 pozic) | F2 / F3 |
| Rychlé uložení / načtení | F6 / F9 |
| Celá obrazovka | F11 nebo Alt+Enter |
| Snímek obrazovky | F12 |

Klasické cheaty fungují: `iddqd`, `idkfa`, `idfa`, `idclip`, `iddt`, `idclev11`.

**Nastavení** (ukládá se do `settings.ini` vedle uložených her v `%APPDATA%\Domecek`):

* Ovládání: citlivost myši, rozhlížení myší, obrácená osa, vždy běžet, přikrčení přepínačem.
* Obraz: ukazatele (moderní / jen zaměřovač / vypnuto), zorné pole 70–120°, detail povrchů,
  hloubka ostrosti, rozlišení scény 25–100 %.
* Zvuk: hlasitost zvuků a hudby.
* Hra: jazyk (čeština / English), chytří nepřátelé, zprávy na obrazovce.

## Vlastní hudba (Suno)

Do složky `music` vedle `Domecek.exe` dej nahrávky pojmenované podle hudebního lumpu originálu,
třeba `D_E1M1.ogg`, `D_INTRO.mp3`, `D_RUNNIN.ogg` (MAP01) nebo `D_INTER.ogg` (mezihra).
Předpona `D_` se může vynechat. Formáty jsou ogg, mp3, wav, flac a qoa. Nahrávka hraje ve
smyčce místo syntezátoru; kde chybí, hraje syntezátor. Seznam názvů je v `music/README.txt`.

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

* **Původní pravidla:** dveře, výtahy, souboje, výstupní spínač, ukládání a načítání, hudba.
* **Geometrie:** polygony subsektorů pokrývají mapu přesně tam, kam je umístí BSP, jsou
  konvexní a správně otočené. Atlas má všechny textury mapy. Stěny se staví s pegováním
  DOOMu a pohyblivé stropy se kreslí v mezipoloze.
* **Tvorové:** každé monstrum má 3D návrh, stojí na zemi ve své herní výšce a má hrubší úrovně
  detailu. Každá mrtvola leží na zemi, chůze hýbe nohama, kusy po roztrhání dopadnou na zem
  a herní stavy se mapují na správné animace.
* **Předměty a zbraně:** všechny se dají postavit z voxelů (soustruh, naplocho, reliéf).
* **Rozhraní:** všechny stránky menu jsou dosažitelné a přeložené, nastavení se uloží a načte,
  hlášky ze hry se překládají.
* **Ovládání:** skok, přikrčení, míření pohledem, rakety pod úhlem.
* **Nepřátelé:** hledají cestu, budí sousedy, drží palbu kvůli spojencům a uhýbají raketám.
  Testy to vždy srovnávají s původní AI.
* **Hudba:** bicí, šířka sterea, žádné přebuzení.

Další příkazy nástroje:

```
Domecek.Headless creatures out [Imp,Demon]          arch tvorů: zepředu, ¾, z boku, chůze, útok, bolest, smrt, kusy
Domecek.Headless geometry wad/freedoom1.wad E1M1 out  polygony, atlas povrchů (PNG), stavba stěn
Domecek.Headless ui wad/freedoom1.wad               menu, překlady, nastavení
```

Hra sama umí sérii snímků bez hráče: `Domecek -autoshots složka` (titulek, pohledy, skok,
přikrčení, menu, nastavení, automapa, monstrum, raketa, dveře, mezihra). S proměnnou
`DOMECEK_SHOTS=lab` dělá detaily zdí a podlah zblízka a řady tvorů.

## Jak je to uvnitř

| Část | Soubory |
|---|---|
| WAD, palety, textury, sprity, mapy | `src/Domecek.Core/Wad`, `Graphics`, `Map` |
| Pravidla hry (35 tiků/s), fyzika sektorů, skok, přikrčení, míření | `src/Domecek.Core/Game` |
| Taktika monster | `src/Domecek.Core/Game/World.AI.cs` |
| Geometrie mapy, atlas povrchů, stavba stěn, ořez portály | `src/Domecek.Core/Voxel/MapGeometry.cs`, `SurfaceAtlas.cs`, `SurfaceBuilder.cs`, `PortalCuller.cs` |
| SDF tvary, voxelizace, tvorové, animace | `src/Domecek.Core/Voxel/Sdf.cs`, `Voxelizer.cs`, `Bestiary.cs`, `Creature*.cs` |
| Předměty a zbraně ze spritů, logo | `src/Domecek.Core/Voxel/SpriteVolume.cs`, `SpriteModels.cs`, `MaskVolume.cs` |
| Texty a překlady, menu | `src/Domecek.Core/Lang.cs`, `Menu.cs` |
| Hudba: OPL syntéza, bicí, efekty | `src/Domecek.Core/Audio` |
| Okno, vstup, zvuk, rozhraní | `src/Domecek.Desktop`, `Ui.cs` |
| GPU: shader voxelových povrchů, instancované modely, světla, hloubka ostrosti | `src/Domecek.Desktop/Render` |

Technické podrobnosti:

* Kolize a pohyb zůstávají po sektorech jako v DOOMu, takže mapy se hrají tak, jak byly
  navržené.
* Viditelné stěny, podlahy a stropy se staví každý snímek v mezipoloze sektorů (E1M1 je asi
  5 000 trojúhelníků za 4 ms), takže dveře, výtahy a drtiče nepotřebují nic zvláštního.
* Atlas povrchů má původní rozlišení (E1M1: 2048 × 1024) s výškou reliéfu v alfa kanálu.
  Jemné voxely vznikají až v shaderu, proto voxely 0,5 cm nestojí žádnou paměť navíc.
* Tvorové a předměty jsou stěny voxelů po 16 bajtech, vertex shader z nich staví trojúhelníky
  (instancing). Voxelizace vzorkuje jen tenkou slupku kolem povrchu, bloky 6 × 6 × 6 daleko
  od povrchu stojí jedno vyhodnocení.
* Kreslí se jen to, co je vidět skrz otvory od hráče (portály) a co leží v zorném poli.

## Licence

Kód: MIT (viz `LICENSE`). Freedoom: BSD (viz `wad/FREEDOOM-COPYING.txt`). Písma Anton a Fira
Sans: SIL Open Font License (viz `src/Domecek.Desktop/fonts`). DOOM je ochranná známka id
Software; Domeček s ní není spojen. Originální WADy se nepřikládají.
