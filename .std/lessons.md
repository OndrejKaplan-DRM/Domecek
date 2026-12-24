# Lekce projektu Domeček

Max 40 řádků. Formát: `- [rozsah] pravidlo. (důkaz, datum)`.

- [měřítko] Ondřej posuzuje detail podle původního pixelu: voxel musí být menší než pixel textury, jinak „roztažené pixely“. V 1.0 byl voxel 4 j. (~12 cm, 4× hrubší než pixel), v 2.0 1/6 j. = pixel 6 × 6 voxelů. (výtka k 1.0, 2026-12-13)
- [svět] Jemné voxely v celé mapě nejdou jako kostky (~10^12 buněk); fungují jako sledování paprsku ve fragment shaderu nad přesnou geometrií a atlasem v původním rozlišení. (2.0, atlas E1M1 2048 × 1024, 2026-12-13)
- [tvorové] Pózy ověřovat čísly po kostech (nejnižší bod každé kosti vůči podlaze, rozpětí výšky mrtvoly), ne pohledem na snímek: diagnostika v ModelTests našla 6 chyb znamének a os za sekundy na CPU. (2026-12-13)
- [tvorové] Škálování a posuny kostí jsou v osách renderu (Y nahoru), ne modelu (z nahoru); záměna dala mrtvoly pod podlahou. (2026-12-13)
- [souřadnice] Render = (mapa x, mapa z, −mapa y); model x vpřed, y vlevo, z nahoru; zepředu je +y divákovi vpravo, proto sprite `col = LeftOffset + y`. (2026-12-13)
- [raylib/rlgl] System.Numerics → Raymath přes `Matrix4x4.Transpose`; `Raymath.MatrixMultiply(a, b)` aplikuje nejdřív a. Polohy atributů shaderu brát `Raylib.GetShaderLocationAttrib`. `DrawTriangle` kreslí jen jedno vinutí (pomocník `Tri()`). (2026-12-13)
- [nastavení] Prázdný `catch { }` při načítání schoval chybu pořadí v konstruktoru (nastavení se tiše nenačítala). Test musí postavit nový objekt stejnou cestou jako aplikace; volání `LoadSettings` na hotové session chybu nenajde. (UiTests, 2026-12-24)
- [stavy DOOMu] Při klasifikaci stavů na animace projít nejdřív smyčky (See, Spawn): sekvence Raise jinak pohltí See. (ModelTests, 2026-12-13)
- [sandbox] Okno jde snímat pod Xvfb + `LIBGL_ALWAYS_SOFTWARE=1` (llvmpipe ~140 ms na snímek 960 × 540, výkon neměřit). Windows exe ve Wine padá; okno ve Windows zatím neviděl nikdo. (2026-12-13)
- [výkon] Stavba tvora trvá 0,1–5 s: stavět na pozadí a do té doby kreslit původní sprite. (2026-12-13)
