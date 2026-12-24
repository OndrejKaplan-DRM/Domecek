# Domeček: stav projektu

Aktualizováno 2026-12-24 (předávka po verzi 2.0). Repo je zdroj pravdy; předávky v projektu claude.ai jen odkazují sem.

## 1. Verze a historie

| Verze | Commit | Datum (2026) | Co přinesla |
|---|---|---|---|
| CsDoom 0.1 | 2ae3a73 | 12-13 02:32 | Klon enginu DOOM v C#: čtení WAD, softwarový BSP renderer, logika hry, HUD, menu, Raylib okno, headless testy. Hratelná E1M1. |
| CsDoom 0.2 | a4164e7 | 12-13 10:33 | Ukládání (6 pozic + rychlé, přesné obnovení vč. RNG), Doom II (monstra, zbraně, speciály), FM hudba ve stylu OPL (MUS + MIDI, GENMIDI), výběr IWADu, Freedoom 2. |
| Domeček (WIP) | 1cd7c34 | 12-13 15:29 | Přejmenování, voxelový engine, 3D modely, volný pohled, skok a přikrčení, chytřejší AI, úprava hudby. |
| Domeček 1.0 | e78112a | 12-13 15:43 | Portálové ořezávání, směrové koše, logo, uhýbání a arch-vile, testy hudby, README, CI. Voxel = 4 jednotky (~12 cm). |
| WIP | bc40375 | 12-13 16:52 | Přesná geometrie mapy a shader mikro-voxelů 0,5 cm, atlas povrchů, testy geometrie. |
| WIP | 3db35b0 | 12-13 17:19 | 18 procedurálních 3D tvorů (kostry, animace, rozmetání, LOD), předměty a zbraně z voxelů. |
| WIP | 6dbb266 | 12-13 17:46 | UI v plném rozlišení (TTF, čeština/angličtina, myš), 3D logo z písma, testy UI. |
| **Domeček 2.0** | 0bb6a0d, f036431 | 12-13 18:01, 18:03 | Vydáno Ondřejovi (zip pro Windows, zdrojáky, 3 archy snímků). CI běh 49137973049 zelený. |
| (dokumentace) | po 2.0 | 12-24 | Založení standardů (`project.json`, `.std/`), CLAUDE.md, STAV, TODO, MAP, CHANGELOG, credits. Kód beze změny. |

## 2. Měřítko a souřadnice (základ 2.0)

- 1 jednotka DOOMu ≈ 3,1 cm (hráč 56 j. = 1,75 m). Voxel = 1/6 jednotky ≈ 0,52 cm. Pixel textury = 6 × 6 voxelů.
- V 1.0 měl voxel 4 jednotky ≈ 12 cm, tedy 4× hrubší než původní pixel; to byla příčina výtky „roztažené pixely“.
- Simulace 35 Hz se sektorovou fyzikou; snímky interpolují PFloor/PCeiling, PX/PY/PZ/PAngle, PViewZ.
- Render = (mapa x, mapa z, −mapa y). Model tvora: x vpřed, y vlevo, z nahoru; `Pose.R(v) = (x, z, −y)`.
- System.Numerics (řádkové vektory) → Raymath přes `Matrix4x4.Transpose`; `Raymath.MatrixMultiply(a, b)` = nejdřív a, pak b.
- Pohled zepředu: +y tvora (vlevo) je divákovi vpravo, proto sloupec spritu `col = LeftOffset + y`.

## 3. Architektura

Podrobný seznam souborů: `docs/MAP.md`.

**Svět (src/Domecek.Core/Voxel, src/Domecek.Desktop/Render)**
- `MapGeometry`: konvexní polygony subsektorů ořezem BSP (dělicí přímky uzlů + segy, Sutherland–Hodgman).
- `SurfaceBuilder`: každý snímek stavba stěn po stranách linedefů s pegováním DOOMu (horní/dolní/střední, maskovaná střední, sky hack);
  vrchol 26 floatů (pos3, uv2, T3, B3, N3, rect4, params4 = hloubka, příznaky, světlo, 0; bounds4). Kreslené čáry označí `Mapped` pro automapu.
- `SurfaceAtlas`: atlas použitých textur mapy + snímky animací + partneři spínačů; `Subdiv = 6`, `Pad = 4`; výška v alfa
  (u maskovaných textur pokrytí); hloubka reliéfu podle materiálu (hrubé 6, výchozí 4, hladké 2; podlahy 4/2/1; kapaliny 0).
- Shader povrchu (`Render/Shaders.cs`): 2D DDA v prostoru textury, hloubka D ∈ {0, 2, 4, 6}, mimo okraje = plné, boční stěny,
  AO = 1 − 0,07·hloubka; barva Catmull-Rom s ořezem + zrno ze šumu 256² (r bílý, g rozmazaný 1,2, b 3,5, a bílý);
  výška = clamp(0,5 + 3·(0,7·(jas − rozmazání 1,5) + 0,5·(jas − rozmazání 6))) + zrno 0,3·D; v dálce textureLod mipmapy.
  `maxSteps` podle Detailu povrchů: 0 / 16 / 40. Obloha zvlášť přes celou obrazovku (invVP).

**Tvorové**
- `Sdf` (koule, elipsoid, kužel se zaoblením, zaoblený kvádr, barva, odečet; hladké min/max, šumové hrbolky), `Voxelizer`
  (jen slupka v blocích 6³, paralelně, AO stěn jako Minecraft, stěna 16 B instancovaně), `Creature` (kosti, `CreatureModel` se 3 LOD
  s buňkou 1/6, 0,5, 1,5), `CreatureBuilder`, `Bestiary` (18 návrhů podle Freedoomu), `CreatureAnim` (rigy Humanoid, Serpent, Worm,
  Floater, Orb, Blob, Spider, Walker), `StateClassifier` (stavy DOOMu → Idle, Walk, Attack, Melee, Pain, Death, XDeath, Raise, Heal).
- Mrtvoly z map se kreslí jako tvorové vleže (`SceneRenderer.CorpseOf`), kusy po rozmetání jsou samostatné světové transformace.
- Commander Keen a Boss Brain zůstávají jako sprity; projektily a výbuchy jako billboardy.

**Předměty a zbraně**: `SpriteVolume` (soustruh, reliéf z chamfer vzdálenosti, naplocho), `SpriteModels`, ×6 rozlišení.

**Rozhraní**: `Lang` (cs/en, překlad hlášek), `Menu` (datový model, Hover/Click), `Ui` (písma Anton, Fira Sans vložená do exe,
HUD Moderní / Jen zaměřovač / Vypnuto, automapa, mezihra), `MaskVolume` (3D logo z písma).

## 4. Čísla (ověřená 2026-12-24 v sandboxu, není-li řečeno jinak)

| Co | Hodnota |
|---|---|
| Testy Freedoom 1 / Freedoom 2 | 60 / 60 a 69 / 69, každá sada ~40 s (2 jádra) |
| Atlas E1M1 | 2048 × 1024, 171 povrchů, max. reliéf 6 voxelů, 665 ms poprvé |
| Geometrie E1M1 | 1362 kusů stěn, 657 podlah a stropů, 5110 trojúhelníků, stavba 3,9 ms |
| Stěny tvorů na 0,5 cm (13. 12.) | zombie ~210 tis., Cyberdemon 1 mil., Spider Mastermind 2,4 mil., všech 18 dohromady 8,3 mil. |
| Stavba tvora na pozadí (13. 12.) | 0,1–5 s |
| Kód | 69 souborů C#, ~15 900 řádků, ~716 kB |
| Zip pro Windows (13. 12.) | 52,7 MB (single-file exe + Freedoom) |
| Snímek v llvmpipe | ~140 ms při 960 × 540 (jen software, výkon neříká nic) |

## 5. Ověřeno / neověřeno

Ověřeno:
- Headless testy obou sad (13. 12. a znovu 24. 12.), CI na windows-latest (běhy 49137750728, 49137973049).
- Skutečné okno pod Xvfb + llvmpipe (13. 12.): titul s logem, menu, nastavení, HUD, automapa, mezihra, skok, přikrčení,
  pohled nahoru/dolů, tvorové, rozmetání raketou, reliéf zdi, podlaha zblízka.

Neověřeno:
- **Běh na skutečném Windows a GPU** (exe nikdo z nás nespustil; Wine v sandboxu padá). Výkon shaderu a 8,3 mil. stěn tvorů
  na slabé grafice (Intel HD 520) je největší riziko.
- Zvuk a hudba v 2.0 (sandbox nemá výstup).
- Kompatibilita uložených her 1.0 → 2.0 (otisk registru stavů může staré pozice odmítnout).
- Test „settings are saved and loaded“ volá `LoadSettings` až na hotové `GameSession`, takže **nehlídá** původní chybu
  (načítání v konstruktoru před vytvořením `Sound`) a nekontroluje hlasitosti. Viz `TODO.md`.
- Rozestavení tvorů v laboratorních snímcích (`Gallery()`) je nepravidelné; jen kosmetika testu.

## 6. Standardy (sw-standardy 1.3.0, etapa S1)

`std check` 2026-12-24 po založení: S1 splněna (12 počítaných, křivka 83 / 83 / 100 %, cíl 10 / 25 / 50 %; před doplněním
manifestu, credits a deníku 70 / 70 / 90 %). Základna ráčny uložena (`std accept`). Katalog ale C# nečte: kategorie B vidí jen
`tools/*.py`, takže zelená B1 a B5 v reportu nic neříká o kódu hry. Ruční měření C# stejnými mezemi (`python3 tools/cs_audit.py .`):

| ID | Měření | Mez (cíl / tvrdá) | Stav |
|---|---|---|---|
| B1 | 5 souborů nad 600 řádků: World.Specials 834, GameSession 686, SceneRenderer 638, DesktopApp 614, Bestiary 603 | 0 / 8 | částečně |
| B2 | 14 funkcí nad 80 řádků; nejdelší kód: Level.Load 144, Voxelizer.Build 119, CreatureAnim.Humanoid 114, World.Save.Load 104, SceneRenderer.DrawThings 102 (ThingDefs 217 a DefineDoom2 143 jsou tabulky dat) | 3 / 30 | částečně |
| B5 | žádný blok zakomentovaného kódu | 0 / 10 | splněno |
| C1 | nastavení na 5 místech (pole, SaveSettings, ApplySetting, Menu, Lang), žádné schéma ani „obnovit výchozí“ | schéma | nesplněno |
| C2 | voxel 1/6 napsaný 4× + `Subdiv = 6`; 35 Hz ve 3 souborech; `LodCell` dvakrát (Creature, SpriteModels) | 5 / 25 hodnot | částečně |
| E2 | klávesy čtou 2 soubory (DesktopApp, IwadPicker), ale bez registru; stránka Klávesy je jen text, přemapování není | registr | částečně |
| E3 | `-fps`, `-autoshots`, `DOMECEK_SHOTS=lab`; souhrnný vývojářský režim chybí | 1 | částečně |
| G5 | 9 volání Console mimo testy | 10 / 60 | splněno |
| H2 | stránka O aplikaci (verze, commit, datum, licence) chybí | 1 | nesplněno |
| A3 | `wad/freedoom1.wad` a `freedoom2.wad` po 27,5 MB v gitu, CI je umí stáhnout samo | 10 / 50 MB | částečně |

Výjimky (`.std/waivers.json`, do 2027-03-31): G1 (testy jsou v C#, `tools/Domecek.Headless`), D3 (řízený konec existuje:
`QuitRequested` → `CloseWindow`). Podnět pro hlavní sešnu STANDARDS: `STANDARDS/denik/podnety/domecek.md`.

## 7. Git a CI

- Remote `https://github.com/OndrejKaplan-DRM/Domecek.git`, větev `main`. Ondřej dal úplnou moc nad repem.
- Commit: `git -c user.name="Ondřej Kaplan" -c user.email="ondrej@localhost" commit …`; push `git -c push.negotiate=true push origin main`.
- CI: build, testy obou sad, publish win-x64 single-file, artefakty `Domecek-win-x64` a `test-screenshots`.
  Když chybí WADy v repu, CI stáhne Freedoom 0.13.0 z GitHubu.
