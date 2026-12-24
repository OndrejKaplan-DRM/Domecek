# TODO

Pořadí je doporučené (2026-12-24). Nahoře ověření, pak úklid podle standardů, pak nové funkce.
Úklid nemění chování: po každém kroku oba testy zelené a stejné počty v testech jako v `docs/STAV.md` → Čísla.

## P0 Ověřit, co 2.0 slibuje (bez toho nemá smysl ladit vzhled)

- [ ] **Ondřej: spustit `Domecek-win-x64` na svém PC (a na Lenovu T460, je-li po ruce)** s `-fps`. Na E1M1 u startu a
      v místnosti s tvory napsat FPS pro Detail povrchů Vysoký / Střední / Nízký. Podle čísel nastavit výchozí detail,
      prahy LOD (`SceneRenderer.LodFor`, dnes 0,55 px) a případně počet kroků shaderu.
- [ ] **Snímky skutečného okna z Windows CI.** Krok ve workflow: exe s `-autoshots` (scénář jako v Linuxu), výsledky
      (snímky, časy snímků, log) jako artefakt nebo do větve `ci-results`. Runner nemá GPU s OpenGL 3.3: zkusit Mesa
      llvmpipe pro Windows (`opengl32.dll` vedle exe jen v CI). Ověří písma, cesty `%APPDATA%`, češtinu v cestách.
- [ ] **Test nastavení, který hlídá skutečnou chybu z 13. 12.**: uložit nastavení (i hlasitosti), postavit *nové*
      `GameSession` nad stejnou složkou a zkontrolovat všechny hodnoty. Dnešní test volá `LoadSettings` reflexí na hotové
      session, takže chybu pořadí v konstruktoru by nenašel. Potřebuje složku nastavení jako parametr konstruktoru.
- [ ] **Prázdné `catch { }` (5×: GameSession 4, Fatal 1)** nahradit zápisem do `%APPDATA%\Domecek\log.txt`;
      právě prázdný catch schoval chybu, kvůli které se nastavení nenačítala.
- [ ] Ondřej: poslech zvuku a hudby v 2.0 (sandbox zvuk nemá).
- [ ] Uložené hry 1.0 → 2.0: zjistit, zda se načtou, a zapsat výsledek (CHANGELOG, MAJOR = rozbité savy).

## P1 Učesat podle standardů (S1 → připravit na S2)

- [ ] **C1 + E4: jedno schéma nastavení.** Tabulka položek (klíč, text, nápověda, druh, rozsah, krok, výchozí, get/set)
      generuje `SaveSettings`, `ApplySetting`, položky `Menu` a novou akci „Obnovit výchozí“. Test: každá položka projde
      uložením a načtením v novém procesu. Dnes 5 míst na jedno nastavení.
- [ ] **E2: registr kláves.** Jedna tabulka akce → klávesy, ze které čte vstup v `DesktopApp`, stránka Klávesy i tabulka
      v README; test kolizí. Pak přemapování v nastavení (uložit do settings.ini).
- [ ] **C2: konstanty na jednom místě** (`Domecek.Core/Scale.cs`): voxel 1/6 j. (dnes 4× literál + `Subdiv = 6`),
      3,1 cm na jednotku, 35 tiků/s (3 soubory), `LodCell` (Creature a SpriteModels).
- [ ] **B1: rozdělit soubory nad 600 řádků** (partial třídy, bez změny logiky): World.Specials 834 (čáry / sektory /
      spínače), GameSession 686 (Settings, Flow), SceneRenderer 638 (věci, zbraň, svět), DesktopApp 614 (vstup, autoshoty),
      Bestiary 603 (lidé, démoni, velcí).
- [ ] **B2: zkrátit nejdelší funkce**: Level.Load 144, Voxelizer.Build 119, CreatureAnim.Humanoid 114,
      World.Save.Load 104 a Save 97, SceneRenderer.DrawThings 102 a Render 85, Ui.DrawMenu 83.
- [ ] **G2 + I5: sestavení jedním příkazem** (`tools/build.py` nebo `build.sh`): build, obě sady testů, publish,
      zip, `SHA256SUMS`; CI volá totéž.
- [ ] **H2: stránka O aplikaci** v menu: verze, commit a datum sestavení (MSBuild `SourceRevisionId`), licence
      z `credits.json` (Freedoom BSD, písma OFL, raylib Zlib).
- [ ] **E3: režim `-dev`**: FPS a p95 času snímku, počet kreslených stěn tvorů, LOD, fronta stavby tvorů, trojúhelníky
      světa. Dá zároveň čísla pro F2/F3 atestace z Ondřejova PC.
- [ ] Rozhodnout s Ondřejem (A3): Freedoom WADy (2 × 27,5 MB) z gitu ven a stahovat skriptem (CI to umí), nebo nechat
      a zapsat výjimku s důvodem „hra musí běžet hned po klonu“.

## P2 Funkce (nabídka z 13. 12., čeká na Ondřejovo písmeno)

- [ ] a) vzhled tvorů: tváře, tlamy, Mancubus a Demon jsou nejjednodušší; archy `creatures` k posouzení.
- [ ] b) projektily a výbuchy ve 3D (dnes billboardy).
- [ ] c) výkon podle FPS z Ondřejova PC (navazuje na P0).
- [ ] d) hudba ze Suno do `music/` (názvy v `music/README.txt`).
- [ ] Commander Keen a Boss Brain jako 3D (dnes sprity).
- [ ] Laboratorní snímky: pravidelné rozestavení tvorů v `Gallery()`.
