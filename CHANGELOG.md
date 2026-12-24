# Changelog

Formát podle Keep a Changelog, verze podle SemVer (MAJOR rozbije uložené hry nebo formát, MINOR přidá, PATCH opraví).
Verze 0.x se jmenovaly CsDoom. Podrobnosti a čísla: `docs/STAV.md`.

## [Nevydáno]

### Přidáno
- Standardy projektu: `project.json`, `.std/` (deník, výjimky), `credits.json`, `CLAUDE.md`, `docs/STAV.md`, `TODO.md`,
  `docs/MAP.md` (`tools/map.py`), ruční audit C# (`tools/cs_audit.py`). Kód hry beze změny.

## [2.0.0] – 2026-12-13

### Přidáno
- Povrchy světa z voxelů 0,5 cm (1/6 jednotky) počítané v shaderu na přesné geometrii mapy: reliéf −3…+3 voxely
  podle materiálu, boční stěny, zákryt, AO, plynulé barvy se zrnem, filtrovaná textura v dálce, nastavení Detail povrchů.
- 18 procedurálních 3D tvorů (SDF díly na kostře, 3 úrovně detailu), animace z herního stavu, mrtvoly vleže,
  rozmetání na kusy; mrtvoly z map jako tvorové.
- Předměty, dekorace a zbraň v ruce z voxelů ve 6× rozlišení (soustruh, naplocho, reliéf).
- Rozhraní v plném rozlišení: písma Anton a Fira Sans, čeština a angličtina, ovládání myší, nastavení po sekcích,
  stránka Klávesy, nový HUD, automapa, mezihra, 3D logo z písma.
- Testy geometrie, atlasu, tvorů, předmětů a rozhraní (Freedoom 1: 60, Freedoom 2: 69).

### Změněno
- Klasický status bar nahrazen HUDem (Moderní / Jen zaměřovač / Vypnuto).

### Odstraněno
- Voxelový svět z 1.0 (VoxelWorld, WorldMesher, MaterialAtlas, MaterialLibrary, VoxelRaycaster, ModelBuilder).

### Opraveno
- Nastavení se nenačítala (načítání běželo před vytvořením zvuku a chybu spolkl prázdný catch).

## [1.0.0] – 2026-12-13

### Přidáno
- Přejmenování na Domeček. Voxelový engine (voxel 4 jednotky), 3D modely, volný pohled, skok a přikrčení,
  chytřejší nepřátelé (obcházení, uhýbání, buzení sousedů), portálové ořezávání, logo, úprava hudby, README, CI na Windows.

## [0.2.0] – 2026-12-13 (CsDoom)

### Přidáno
- Ukládání a načítání (6 pozic + rychlé, přesné obnovení včetně RNG), Doom II (monstra, zbraně, speciály, Freedoom 2),
  hudba MUS a MIDI přes FM syntézu ve stylu OPL2 z banky GENMIDI, výběr IWADu při startu.

## [0.1.0] – 2026-12-13 (CsDoom)

### Přidáno
- Klon enginu DOOM v C#: čtení WAD, softwarový BSP renderer, logika hry, HUD, menu, Raylib okno, headless testy. Hratelná E1M1.
