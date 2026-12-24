# Mapa projektu

GENEROVÁNO: `python3 tools/map.py` (needitovat ručně).

Souborů: 71, řádků celkem: 16071.


## src/Domecek.Core

| Soubor | Řádků | Účel |
|---|---:|---|
| `GameSession.cs` | 687 ⚠ | What the 3D renderer should show this frame. |
| `Lang.cs` | 108 | Czech and English texts of the interface and of the game's messages. |
| `Menu.cs` | 313 | The menus as data: pages of items with live values. The desktop build draws them at the window's resolution with its own fonts (and the mouse can point and click); the headless build can still render a simple version into the 320-wide canvas. |

## src/Domecek.Core/Audio

| Soubor | Řádků | Účel |
|---|---:|---|
| `MusicFx.cs` | 274 | Drum kit synthesised from scratch (General MIDI percussion keys 35–81) — punchier than the FM percussion of the original sound card. |
| `MusicScore.cs` | 186 | One channel event at an absolute time in seconds. Channel 9 is percussion (MIDI convention). |
| `OplSynth.cs` | 431 | OPL2 register settings for one FM operator, as stored in GENMIDI. |
| `SoundMixer.cs` | 164 | Decoded DMX sound lump (DS*): unsigned 8-bit mono PCM. |

## src/Domecek.Core/Game

| Soubor | Řádků | Účel |
|---|---:|---|
| `Defs.cs` | 105 | One animation frame of a map object, with an optional action called on entry. |
| `Mobj.cs` | 45 | A map object: player, monster, missile, item or decoration. |
| `Movers.cs` | 256 |  |
| `Player.cs` | 115 | One tic of player input. |
| `SaveRegistry.cs` | 81 | Stable numbering of every thing type and animation state, so a saved game can refer to them. |
| `ThingDefs.Doom2.cs` | 190 | Doom II things: new monsters, the super shotgun, megasphere, decorations and the Icon of Sin. |
| `ThingDefs.cs` | 319 | Table of every Doom 1 thing type: sprites, animation sequences, sizes and behaviour flags. |
| `WeaponDefs.cs` | 95 | Weapon overlay animations and per-weapon data. |
| `World.AI.cs` | 362 | Domeček's monster tactics on top of Doom's chase code: • navigation over a graph of the map's openings (doors and steps included), recomputed every tic, • alerts – a monster that spots the player wakes the others nearby, • flanking – each awake monster keeps its own angle and preferred distance around the target, • strafing after an attack, holding fire when an ally stands in the line of fire, • sidestepping the player's rockets and plasma. |
| `World.Combat.cs` | 395 | Lines in all blockmap cells crossed by the segment (Amanatides–Woo walk). |
| `World.Doom2.cs` | 294 | Doom II monster behaviour. |
| `World.Monsters.cs` | 415 | Monster behaviour: looking, chasing in 8 directions, attacks. |
| `World.Movement.cs` | 359 | Is (x,y) free for mo? Fills the _tm* fields. Also handles touching items and missile hits. |
| `World.Player.cs` | 593 | Player movement, weapons and item pickups. |
| `World.Save.cs` | 280 | Saving and restoring the complete level state: map changes, every object, every mover, the player and the random generator. A restored world continues exactly as the original. |
| `World.Specials.cs` | 835 ⚠ | Linedef and sector specials: doors, lifts, floors, ceilings, lights, switches, teleports. |
| `World.cs` | 285 | Receives sound events from the simulation. Origin null = non-positional. |

## src/Domecek.Core/Graphics

| Soubor | Řádků | Účel |
|---|---:|---|
| `Palette.cs` | 38 | PLAYPAL (14 palettes) and COLORMAP (34 light tables). |
| `Patch.cs` | 55 | A vertical run of opaque pixels inside a patch column. |
| `SpriteSet.cs` | 74 | Sprites between S_START/S_END, grouped by 4-letter name, frame and rotation. |
| `TextureSet.cs` | 197 | Composite wall texture, stored column-major with an opacity mask. |

## src/Domecek.Core/Hud

| Soubor | Řádků | Účel |
|---|---:|---|
| `Automap.cs` | 54 | North-up line map of seen walls, toggled with Tab. |
| `Canvas.cs` | 192 | 2D overlay drawn over the 3D view: palette pixels plus an alpha mask, in a virtual space 200 units tall and as wide as the window's aspect (at least 320). Classic 320×200 content (menus, the classic status bar, intermission pictures) is centred through . |
| `ModernHud.cs` | 175 | Full-screen HUD for the 3D view: face, health and armour bottom-left, ammunition bottom-right, keys top-right, a crosshair in the middle. Uses the WAD's own digits, faces and item sprites. |
| `StatusBar.cs` | 120 | The classic bottom status bar: ammo, health, arms, face, armor, keys, ammo table. |

## src/Domecek.Core/Map

| Soubor | Řádků | Účel |
|---|---:|---|
| `Level.cs` | 280 | Geometry of one map (E1M1 …) loaded from the WAD map lumps. |
| `MapTypes.cs` | 114 | Heights at the start of the current tic (for smooth rendering of movers). |

## src/Domecek.Core/Voxel

| Soubor | Řádků | Účel |
|---|---:|---|
| `Bestiary.cs` | 604 ⚠ | Procedural 3D designs of the monsters, modelled after the bundled Freedoom roster (BSD licensed art) at ~0.5 cm voxels. Every creature is a skeleton of rigid parts made of smooth SDF primitives, coloured by material with noise, patterns and painted details. Model space: x forward, y left, z up, feet at z = 0, map units. |
| `Creature.cs` | 219 | A procedural creature: bones with rigid voxel parts, built from SDF primitives. |
| `CreatureAnim.cs` | 427 | Procedural animation: the state the game is in (walking, firing, in pain, dying, gibbed, rising) and how far through it is become bone rotations. Poses blend continuously between the game's 35 Hz states, so movement is smooth instead of flipping between four pictures. |
| `CreatureBuilder.cs` | 92 | Short-hand for defining creatures: bones, materials and primitives in model space. |
| `MapGeometry.cs` | 137 | The exact shape of a Doom map for rendering: one convex polygon per subsector (the region the BSP gives it, clipped by the partition lines on the way down the tree and by its own segs). Floors and ceilings are drawn from these at the sector's current heights; walls are built per frame from the linedefs, so doors, lifts and crushers need nothing special. |
| `MaskVolume.cs` | 92 | A flat picture (coverage mask) extruded into a bevelled solid: used for the title logo, which is rasterised from a TrueType font, so its edges are smooth at any voxel size. |
| `MeshData.cs` | 60 | Faces as compact 16-byte records, drawn on the GPU with instancing (one instance = one face, the vertex shader builds the two triangles). Record layout: 0  ushort x, y, z   – cell coordinates (map i, map j, map k for the world; model cells for models) 6  ushort a         – world: material id;   models: red + 256·green 8  ushort b         – world: sector index;  models: blue 10 ushort reserved 12 byte   cu, cv    – material cell (world) 14 byte   nf        – face direction 0..5 (render +X −X +Y −Y +Z −Z) + 8·flags 15 byte   ao        – four 2-bit occlusion levels (corners p0, p0+u, p0+u+v, p0+v) About a sixth of the memory of plain indexed quads. |
| `PortalCuller.cs` | 131 | Which sectors can be seen from a point: a flood through the map's openings (two-sided lines), narrowing the horizontal view window at each one — the 2D portal culling Doom-era engines used. Closed doors stop the flood (the door itself stays visible). Conservative in height, so looking up or down never hides anything. |
| `Sdf.cs` | 227 | Colour and surface character of a part of a model. |
| `SpriteModels.cs` | 53 | A pickup, decoration or weapon frame as voxel meshes at several levels of detail. |
| `SpriteVolume.cs` | 279 | A sprite picture turned into a solid at micro-voxel resolution: the silhouette is upsampled (6 voxels per pixel, edges smoothed), colours are interpolated between pixels with a little grain, and the volume is either turned on a lathe (round things: barrels, lamps, columns), inflated into a relief that is thickest in the middle (most items and decorations), or laid flat on the floor (weapons lying around). Model space: x forward, y left, z up. |
| `SurfaceAtlas.cs` | 250 | One wall texture or flat in the atlas. |
| `SurfaceBuilder.cs` | 184 | Builds the triangles of the visible walls, floors and ceilings every frame, at the interpolated heights of their sectors. Each vertex carries its surface frame (tangent, bitangent, normal), the texel coordinates, the atlas rectangle and the relief depth, so the fragment shader can trace the micro-voxels of the surface. |
| `Voxelizer.cs` | 183 | Faces of one voxelised part, ready for the instanced face shader. |

## src/Domecek.Core/Wad

| Soubor | Řádků | Účel |
|---|---:|---|
| `WadFile.cs` | 90 | One directory entry of a WAD file. |

## src/Domecek.Desktop

| Soubor | Řádků | Účel |
|---|---:|---|
| `DesktopApp.cs` | 615 ⚠ | Window, input and audio via raylib. The game runs at a fixed 35 tics per second; frames in between are interpolated. The 3D view fills the window, the HUD and menus are an overlay. |
| `Fatal.cs` | 20 | Shows a startup error even when there is no console window (WinExe). |
| `IwadPicker.cs` | 55 | Start screen that lets the player pick which game (IWAD) to run when several are present. |
| `MusicDeck.cs` | 85 | Recorded soundtrack (e.g. tracks made with Suno): put files into a "music" folder next to the game, named after the original music lump — D_E1M1.ogg, D_RUNNIN.mp3, D_INTRO.ogg … (the "D_" may be left out; ogg, mp3, wav, flac and qoa work). When a track exists it plays instead of the synthesiser, looping; missing tracks fall back to the synthesiser. |
| `Options.cs` | 90 | Command-line options in the style of the original executable. |
| `Program.cs` | 17 | Domeček – desktop entry point. |
| `Ui.cs` | 520 | Interface fonts, rasterised by raylib at the exact pixel size needed (no scaled bitmaps). |

## src/Domecek.Desktop/Render

| Soubor | Řádků | Účel |
|---|---:|---|
| `CreatureCache.cs` | 87 | GPU parts of one creature at three levels of detail. |
| `Gpu.cs` | 303 | Instanced face buffer on the GPU (see  for the 16-byte layout). |
| `SceneRenderer.cs` | 639 ⚠ | Draws the voxel world: chunk meshes (instanced faces), the moving slabs of doors and lifts, sky faces, voxel models of things, sprites for projectiles and effects, the first-person weapon, and the post pass (depth of field, tints, vignette). |
| `Shaders.cs` | 398 | GLSL 330 sources. Faces are instanced: one instance per face, six vertices built from gl_VertexID. |

## tools

| Soubor | Řádků | Účel |
|---|---:|---|
| `cs_audit.py` | 59 |  |
| `map.py` | 65 | nebo komentáře. |

## tools/Domecek.Headless

| Soubor | Řádků | Účel |
|---|---:|---|
| `CreaturePreview.cs` | 104 | CPU splatting of voxel faces: contact sheets of the procedural creatures (front, ¾, side, poses). |
| `Doom2Tests.cs` | 176 | Scenario tests for Doom II monsters and weapons (run with a Doom II format IWAD such as freedoom2.wad). |
| `GeometryTests.cs` | 133 | Map geometry for the renderer: subsector polygons, surface atlas, per-frame wall and flat building. |
| `ModelTests.cs` | 168 | Procedural creatures, their animation, and items/decorations voxelised from sprites. |
| `MusicTests.cs` | 222 | Objective checks of the music path (parsers, sequencer, FM synthesis) without listening. |
| `PngWriter.cs` | 66 | Minimal RGB PNG encoder (no external dependencies). |
| `Program.cs` | 432 | Domeček headless runner: renders frames to PNG and runs gameplay scenario tests |
| `Tests3D.cs` | 222 | Domeček's new gameplay: jumping, crouching, free-look aiming and the monster tactics. |
| `UiTests.cs` | 81 | Menus: every page can be reached, every text has a Czech translation, values change and come back. |

⚠ = nad 600 řádků (mez B1 katalogu sw-standardy).
