# Sledge2Resonite: Source 1 Material and Texture Conversion

Design document · mod version 0.6.0 · status as of 7 December 2026 (311 unit tests pass and the engine compile check passes, both run on 7 December; stages 7 to 11 checked in game apart from the items in row 12b; stage 12 core done in code, in-game check pending: HDR textures, cubemap and volume `.vtf` drops; stage 13 done in code (native detail slot only, no baking; in-game rows F1 to F3 pending), stage 14 done in code (constant proxies folded, the rest reported; in-game rows F4 and F5 pending); stage 17 has an engine-free DMX/PCF reader (17a), statistics and a dump tool (17b) and the mapping of the common functions to a `ParticlePlan` (17c), 343 unit tests pass on 20 December (engine compile check not repeated that day, no game assemblies at hand), nothing of stage 17 is wired into the importer yet; what is missing to completion: section 4a)

## 1. Purpose and scope

Sledge2Resonite is a Resonite mod that imports Source engine 1 assets dropped into the world: `.vtf` textures, `.vmt` materials and `.raw` colour correction LUTs. This document describes how the importer is built, what is done, and the recommended order for the remaining work.

**Goals**

- Convert Source 1 materials and textures to the closest fitting Resonite materials, as faithfully as the Resonite material set allows.
- Never fail an import because of an unknown shader or parameter: degrade, log what was skipped, and carry on.
- Keep the conversion rules testable without a Resonite install.

**Planned beyond materials:** particle systems (`.pcf`), see stage 17. They are effects made of materials, not geometry.

**Non-goals (for now)**

- Importing geometry (BSP, MDL). Features that need mesh data, such as vertex blending and lightmaps, are out of scope unless model import is added.
- Source 2 assets.
- Reproducing Source's lighting model exactly.

## 2. Architecture

| Layer | Location | Responsibility | Engine-free |
| --- | --- | --- | --- |
| Importing | `Importing/` | Dispatch of dropped files (the six files of a sky are one item), VTF loading and cache (with concurrent saves), sprite sheet and LUT import, sky cubemap import (`SkyImporter`), native progress indicator (`ImportProgress`) and its engine-free math (`ImportProgressMath`) | Progress math: yes, rest no |
| Content | `Content/` | Game file lookup: content provider interface, case-insensitive loose folders, VPK reader, `gameinfo.txt` search paths, search order, VMT include loading | Yes |
| Patches | `Patches/` | Harmony prefix that routes `.vtf`, `.vmt` and `.raw` files to the importer | No |
| Valve | `Valve/` | KV1 lexer and parser, conditions, patch materials, typed getters, vectors, transforms, animation proxy parsing | Yes |
| Materials | `Materials/` | Converter registry, shader names and aliases, `SourceMaterialConverter` base and converters (PBS, unlit, refract, water, eyes), settings groups (alpha, specular, PBS, unlit, water), sky rules (`SkyFaces`), eye rules (`EyeMaterial`), unread parameter report, animation and scroll proxies | Rules yes, converters no |
| Textures | `Textures/` | Texture roles, pixel operations, atlas layout, texture factory with per-import cache | Partly |
| Utilities | `Utilities/` | Path resolving, reflection helpers, texture transform lookup, bitmap helpers | Partly |
| Tests | `Sledge2Resonite.Tests/` | 311 tests over the engine-free sources (7 December 2026), no packages needed | n/a |
| Tools | `tools/engine-check/` | Script that compiles the mod against the real game assemblies, see section 8 | n/a |

**Design principles**

1. Rules live in engine-free classes (`Vmt`, `AlphaUsage`, `SpecularSettings`, `PbsSettings`, `UnlitSettings`, `AtlasLayout`, `BgraPixelOps`) so they can be unit tested. Converters only apply the result to engine objects.
2. A converter decides, the importer follows. Each shader has one converter behind `IMaterialConverter`, registered by name in a registry with aliases and a fallback.
3. Textures are decoded by role, not by file. The same VTF is decoded differently as albedo, normal map or emission map, and is saved once per texture and role.
4. VMT values are read leniently, as Source does: padded vectors, stray characters and vendor typos are common in real content.

## 3. Conversion rules

### 3.1 Shader mapping

| Source shader | Resonite result | Status |
| --- | --- | --- |
| `vertexlitgeneric`, `sdk_vertexlitgeneric` | `PBS_Specular`, with phong and envmap rules; `$nocull` gives `PBS_DualSidedSpecular` when the material is alpha clipped (reported fine in game, 7 December 2026) and stays single sided otherwise, because the dual sided materials had render issues for other kinds; the setting `doubleSidedMaterials` (default off) gives it to every `$nocull` material. A material with a detail or height map is always single sided (`PbsSettings.ChooseDualSided`) | Done |
| `lightmappedgeneric` and aliases: `sdk_lightmappedgeneric`, `worldvertextransition`, `lightmappedreflective`, `lightmapped_4wayblend`, `bms_lightmapped_4wayblend` | `PBS_Specular`, envmap rules | Done, first layer only |
| `unlitgeneric`, `sdk_unlitgeneric`, `unlittwotexture`, `sprite`, `spritecard` | `UnlitMaterial` with blend, tint, culling, vertex colours, animation and scroll | Done, no second texture, no billboarding |
| `modulate`, `decalmodulate` | `UnlitMaterial`, multiply blend | Done, approximation (Source multiplies by 2) |
| `refract` | Transparent `PBS_Metallic` with two normal maps | Done, approximation |
| Six sky files (`...bk`, `dn`, `ft`, `lf`, `rt`, `up`) | One cubemap, `Projection360Material` and `Skybox` (section 3.6) | Done, orientation needs an in-game check |
| `sky` | Same as `unlitgeneric` for a single face | Done |
| `eyes`, `eyerefract` | Vertex lit conversion with `$iris` as the albedo and `$corneatexture` as the normal map (when there is none) | Done, no projection of iris or cornea, no refraction. `$ambientoccltexture`, `$lightwarptexture`, `$ambientocclcolor` are not used |
| `teeth` | Vertex lit conversion | Done, `$illumfactor` ignored |
| `cable`, `splinerope` | Vertex lit conversion (base texture and `$bumpmap`, as SourceIO makes a lit shader for it) | Done, changed on 4 December 2026 because the unlit material cannot show a normal map and the rope looked flat. No spline geometry |
| `patch` | Resolved in the VMT layer into its base shader | Done for loose files |
| `water` | Transparent `PBS_Metallic`: normal map, fog colour as tint (section 3.7) | Done, no refraction or depth fade, in-game check pending |
| Unknown shaders | Fallback: the vertex lit conversion | Done |

### 3.2 Texture roles

| Role | Colour profile | Processing |
| --- | --- | --- |
| Albedo, Detail | sRGB | none |
| Normal | Linear | green channel flipped (DirectX to OpenGL convention) |
| SsBump | Linear | converted to a normal map, then green flipped |
| Specular, Height, Mask | Linear | none |
| SpecularFromAlbedo | Linear | colour converted from sRGB to linear, alpha (the mask) kept |
| Emission | sRGB | blended over black so only the glowing parts remain |

Pixel operations work on the BGRA bytes before the bitmap is created, so the saved asset is already correct. VTF data is copied before it is edited.

### 3.3 Animation and scrolling

- The frames of a multi-frame VTF are laid out as a grid sprite sheet and imported as one texture. `AtlasLayout.For` tries every column count and keeps the grid that fits 8192 px in both directions with the lowest cost: share of empty cells plus 0.25 times the distance from a square (in pixels). So a count that divides evenly wastes nothing and an awkward count (a prime, say) takes a few empty cells rather than becoming a strip. If no grid fits, the one overflowing least is used and the importer warns.
- Cells of the grid that hold no frame (the end of the last row) stay empty. The animation never plays them: `AtlasInfo.GridFrames` (which `AtlasInfo.Frames` returns when it is not 0) and the `Repeat` of `TimeIntDriver` are set to the real frame count, not columns x rows. On `ripplingwater_normal.vtf` (256 px, 128 frames) that is a 12 x 11 grid with 4 empty cells, shown green in a normal map after the green flip, which is harmless. The log line names the frame count and the empty cells.
- **Two playback modes.** The sprite sheet shows one cell by shrinking the texture scale, so a surface whose UVs run past 0 to 1 (a large tiled water plane) shows the neighbouring cells, that is other frames and the empty cells (seen in game on `ripplingwater_normal`: patches of other frames, and the flat green of the empty cells). A single quad is fine, and an animation that only shifts the offset is too, since the whole texture wraps. This follows from the method, it is not an engine bug. The setting `animatedTextureMode` therefore has two playback styles. *Frames*: every frame is saved as a texture of its own (`TextureFactory.StartFrameSaveAsync`, all frames at once, each distinct source frame once, see `AtlasLayout.FrameSources`) and attached to a child slot `Frames <property>`; an `AssetMultiplexer<ITexture2D>` drives the texture field of the material (found by looking for the `AssetRef` that holds the first frame) and a `TimeIntDriver` (`Scale` = frame rate, `Repeat` = number of steps) drives its `Index`. The material scale and offset stay free, so `$scale` tiling and scroll proxies still apply. *Atlas*: as described below. `auto` (default) uses frames for surfaces (lit materials, water, refract) and the atlas for the unlit family (sprites and particles do not tile and one texture is cheaper); `atlas` and `frames` force one of them (`AnimationModes`, engine-free). In frames mode the maps built from other textures (emission, specular from the alpha of the albedo or normal map) are a single image of the first frame, not animated, because they are made through the layout; use `atlas` for such a material.
- `AnimatedTexture` and `MaterialModifyAnimated` proxies (atlas mode) attach `AtlasInfo` (grid size and frame count), `UVAtlasAnimator` (drives the texture scale and offset) and `TimeIntDriver` (the frame counter, at `animatedTextureFrameRate`, default 30).
- All maps of a material share one scale and offset, so they share one grid. The grid of the main textures comes from `$basetexture` if it is animated, otherwise from the first animated texture; `$detail` and `$normalmap2` have their own group. Every map of a group is imported with that grid (`AtlasLayout.SourceFrame`): a VTF with more frames than the grid skips some evenly, one with fewer repeats some, and a single image fills every cell. A normal map with 90 frames under an albedo with 60 therefore stays in step instead of showing other frames.
- Maps made from other textures follow the same grid: emission, and the specular map made from the albedo alpha, from the normal map alpha (the `$phong` default for a bump mapped material) or from `$envmapmask`. Those two are built from both textures in the grid, and the alpha is copied as raw bytes, which is fast enough for atlases of tens of millions of pixels.
- `$phongboost` is multiplied into the specular color, which then stops at 1 per channel. A boost of 15 with an `$envmaptint` of 0.9 used to give a specular color of 13.5.
- `TextureScroll` proxies attach a `Panner2D` to the texture offset. An animation wins if both want the same field.
- Static `$basetexturetransform`, `$bumptransform` (main textures) and `$detailtexturetransform`, `$bumptransform2` (detail) become the material's texture scale and offset, with `offset = centre * (1 - scale) + translate`. The first transform set wins for the main group; a differing one is logged. Rotation is logged and ignored. With the setting `flipTransformVertical` (default on, because Resonite's V runs up) the vertical centre is mirrored and the vertical translate negated. A field that an animation or scroll drives is left alone: an animation owns scale and offset, a scroll only the offset.
- Both work on any material with `TextureScale` and `TextureOffset` fields, found by name. Checked against the real engine types: 28 of 67 concrete material types qualify, including the PBS family and `UnlitMaterial`. Others are skipped with a log line.

### 3.4 Content lookup

- Everything a material needs from disk is requested through `ContentManager.ForImportedFile(vmtPath)`: texture VTFs and `patch` includes. The game folder is the parent of the `materials` folder in the path of the imported VMT, as before; without one there is nothing to search.
- Requests use game-relative paths (`materials/models/foo.vtf`, built by `ContentPath`) and every provider matches ignoring case, so `Models/Foo` finds `models/foo.vtf` on a case-sensitive file system. A folder is listed once and remembered for the import.
- Search order: the dropped game folder, then the content `SearchPaths` of the nearest `gameinfo.txt` (in the game folder, up to five levels above, else directly below it), in file order, then the setting `contentSearchPaths`. When nothing is found the log says so and names the setting. Keys count as content when one of their `+` parts is `game`, `mod` or `platform`. `|gameinfo_path|` is the gameinfo folder. `|all_source_engine_paths|` and relative paths start in the folder above the game, then in the folders beside it, then in the games of a Steam `common` folder next to it. `name.vpk` stands for `name_dir.vpk`, `dir/*` adds the folder and its archives, `dir/*.vpk` the archives. The first location that has a file wins, like in Source.
- `VpkArchive` reads version 1 and 2 packages with our own code (about 200 lines), so there is no library licence to check. The directory tree is read when the archive is opened, file data when it is asked for, from the directory file or the numbered data files (found ignoring case). Preload bytes are joined to the data. Checksums and signatures are not checked.
- Textures read this way are cached by path, so `a/foo` and `b/foo` are different textures. The saved texture cache uses the same key. Textures dropped on their own have no folder and are still found by file name.

### 3.5 Import progress and speed

- **Progress.** Every dropped file gets its own indicator in Resonite's own import progress display, spawned with `EntityHelper.SpawnProgressIndicator` (the one the native importers use, found by inspecting the engine) on a slot of its own, a non-persistent child of the slot that is created for the file, so it is not saved with the object. The indicator does not remove itself: its slot is destroyed 2 seconds after the import is done and 8 seconds after a failure (the reason stays readable). The indicator hands changes to the world thread itself, so converters report from the background thread. The range is 0 to 1. The file's bar is split into phases (`ImportPhases`: load 10 %, textures 70 %, maps 15 %, finish 5 %) and the detail line names the step and, for batches, the file (`Saving (2/3)`). Converters get an `IImportProgress` (engine-free, so the converter interface stays testable) and attach the indicator to the slot they create. Every failure to show progress is logged and ignored. A file that fails is reported as failed and the files after it are still imported.
- **Batch layout (5 December 2026).** A cell is as big as its item (measured with `ComputeBoundingBox`, progress indicator hidden) plus 0.05 m, never smaller than `importGridSpacing` (0.25 m by default). A new item is placed using the sizes of the finished ones, and `ImportGrid.FinishAsync` lays everything out again at the end of the batch. Earlier text: The files of one drop are laid out in one grid (`GridLayout`, engine-free, and `ImportGrid`): left to right, then **bottom to top** (the first item is at the bottom left, changed 6 December 2026), the same distance between neighbours, centred on the spot in front of the user. Textures, materials and LUTs share it (materials used to be put in front of the user one by one, so a batch of VMTs stacked on one spot). The spot and the facing direction are taken once, when the first slot is placed, so the grid does not move when the user looks around during a long import. The settings are `textureRows` (items per row, 5 by default, 0 for a square grid) and `importGridSpacing` (meters between neighbours, 0.5 by default, scaled with the user's size). The spacing is the same for every item, so it has to be large enough for the biggest item of the batch.
- **Concurrent saves.** Converting a texture (decoding all frames, role processing) and saving it (encoding) is the slow part. `TextureFactory.StartSaveAsync` starts that as a task that is cached per texture, role and grid in `SledgeAssetCache`, so the PBS converter starts all its textures, including the emission map, at once and then waits for each result. Two requests for the same texture share one task.
- **Parallel pixel work.** Frames are decoded and copied into their atlas cells in parallel, and the pixel operations (`BgraPixelOps`) run in parallel chunks above 4 MB. Tests compare big arrays with the same operation done one pixel at a time.
- **Timing and format.** Every texture logs how long it took to convert and to save. The setting `textureSaveFormat` (an enum, `Webp` or `Png`, shown as a drop down) chooses the saved format: `webp` (the engine default, lossless, small files) or `png`. The default is unchanged because the encoder time could not be measured outside the game: compare the logged save times for both before changing it.

### 3.6 Sky import

- **Finding a sky.** Source stores a sky as six materials named after the sky and a face suffix: `sky_day01_01bk.vmt` (back), `dn` (down), `ft` (front), `lf` (left), `rt` (right), `up` (up). When a drop has all six `.vmt` files of one sky in one folder (names compared ignoring case), `SkyFaces.Plan` makes them one item of the batch, placed where the first of them was dropped, and `SkyImporter` imports them together. Anything less than six stays a set of single unlit materials, as before. Only `.vmt` files form a sky; dropped `.vtf` files are textures as before.
- **Building the cubemap.** Each face takes the `$basetexture` of its material (`$hdrbasetexture` or `$hdrcompressedtexture` when there is none) and the VTF is read through the content manager like every other texture. All faces are rescaled to one edge, the biggest face edge rounded up to a power of two and at most 4096 (`SkyFaces.CubeSize`), rotated, and filled into a `BitmapCube`. The cube is saved with `LocalDB.SaveAssetAsync(BitmapCube)`, which has no format or quality arguments, so the setting `textureSaveFormat` does not apply to skies.
- **Storage.** An HDR sky is a linear half float cubemap. A sky made from 8 bit textures is stored as an **8 bit sRGB cubemap** by default (`skyLdrAs8Bit`, on), the form the engine's own cubemap import makes; the half float form is kept behind the setting. Reason: the first in-game imports of `sky_borealis01` came out too dark to see the textures, and the half float storage of an 8 bit sky is the one part of that path never checked in game (question 18). Every face logs `linear mean ... max ...` so a dark texture can be told from a dark import.
- **Result.** One slot with the saved `StaticCubemap`, a `Projection360Material` that shows it, a `Skybox` component that uses the material and the engine's preview sphere (`CubemapImporter.CreateSphere`). The skybox is not made active unless the setting `activateImportedSky` is on, since it changes the whole world for everybody.
- **Face mapping.** Front, back, left and right become +Z, -Z, +X and -X, up and down become +Y and -Y. Sides are not rotated. The top and bottom images are turned clockwise by `skyUpQuarterTurns` (default 1) and `skyDownQuarterTurns` (default 3) quarter turns. This comes from reading other converters and from the engine's own `CubemapCreator`, which rescales to a power of two and turns faces by 90 and 180 degrees before it builds a `BitmapCube`; a first import of the `inboundsky` sky in game showed two sides swapped, so left and right were exchanged (left = +X, right = -X, like Unity's six sided skybox); the result is not yet re-checked, and the top and bottom rotation is still untested. If a sky shows wrong, the two settings are the first thing to change, and a mirrored side would need a flip that does not exist yet.
- **Faces without a texture.** Some skies have no `$basetexture`: the Black Mesa `greenscreen` sky is six `unlitgeneric` materials with only `$color "{ 0 0 0 }"`. Such a face is a solid color face (its `$color`, white without one), and a sky made only of them gets a 16 px cube. Found by a real import, which first failed with "has no texture".
- **Tint.** The `$color` of the textured faces is the `Tint` of the sky material and is not clamped: Source skies often use `[1.2 1.2 1.2]`, and Resonite shows colors above 1 as bloom. There is one tint per material, so the first textured face's is used and a log line says when the faces disagree.
- **HDR.** A face material may name an HDR texture besides `$basetexture`: `$hdrbasetexture` (half float, read as it is) or `$hdrcompressedtexture` (8 bit; rgb is the color divided by its scale, alpha is the scale, `color = rgb * alpha * 16`, linear; an alpha of 16 is a scale of one and a floor texture of Valve's `sky_day01_01` is exactly that, its sun reaches about 6). When every textured face has an HDR texture that loads and the setting `skyPreferHdr` is on (default), the sky is a floating point cubemap (half floats, linear, at most 2048 a face), otherwise the 8 bit cubemap of `$basetexture`; the log says which and why. A set missing one HDR face (say its `up` texture) falls back to 8 bit as a whole, never half and half. Not tested against the Source shader or in game, see question 13.
- **Face transform.** The `$basetexturetransform` of a face is applied to its image (`uv * scale + offset`, bilinear, clamped). Valve's skies keep the upper half of a face in a 512 x 256 texture with `scale 1 2`, the rest is the last row repeated, which a plain rescale would have stretched. The cube edge counts the transform, so that texture gives a 512 face.

### 3.7 Water

- **Conversion.** `WaterParser` builds a transparent `PBS_Metallic` from `WaterSettings`, which reads the VMT through the typed getters: normal map from `$normalmap`, else `$bumpmap`; tint from `$fogcolor` (the colour of deep water), else `$refracttint`, else `$color`, as the albedo colour with alpha 0.6; `$basetexture` as albedo; smoothness 0.9, metallic 0. A material with a base texture and no normal map is cheap water and opaque. Animated normal maps (`AnimatedTexture` on `$bumpframe`), scroll and static transforms use the shared `TextureProxies` step, as for every PBS conversion.
- **Why not `RefractMaterial` or `FresnelMaterial`.** Both were inspected in the supplied engine build. `RefractMaterial` has one normal map, no tint and `NormalTextureScale`/`NormalTextureOffset`; `FresnelMaterial` has near and far colours but no refraction, and `FarTextureScale` and similar. The animation, scroll and transform helpers find a `TextureScale`/`TextureOffset` pair by name, which neither has, so water on either would lose its animated ripples, the main thing about Source water. A true refraction material is possible later if the helpers learn the other field names.
- **Not reproduced:** refraction (`$refractamount`), `$reflecttint` and `$reflectamount`, the fog depth fade (`$fogenable`, `$fogstart`, `$fogend`), `$bottommaterial`, `$abovewater`/`$underwater` volumes. They show in the unread parameter report.

## 4. Current progress

| Stage | Content | Status |
| --- | --- | --- |
| 0 | Refactor into focused classes, fix the `PatchAll` warning | Done |
| 1 | VMT layer: KV1 parser, conditions, patch materials, lenient getters, vector fix (`{}` is 0-255, `[]` is 0-1), test project | Done |
| 2 | Texture roles, correct sRGB and linear profiles, pixel-level SSBump and normal conversion, per-import cache, version 0.4.0 | Done |
| 3 | Converter registry with aliases and fallback, alpha rules moved out of the parser | Done |
| 4 | Phong and specular settings rules | Done |
| 5 | Importer hook for the runtime-async `ImportTask` on .NET 11, file logging | Done |
| 6 | Animated textures as sprite sheets, refract conversion | Done |
| 7 | `MaterialModifyAnimated`, material-agnostic animator and scroll, emission and specular follow the atlas, unlit family, shader aliases | Done, checked in game (smoke test A5) |
| 8 | Static texture transforms: engine-free `StaticTransformSettings` with tests, applied by all converters after animation and scroll | Done in code, 13 new tests. Smoke test A2 is ticked but the result for the vertical direction was not written down: record it, then settle question 7 |
| 8b | Squareness-aware atlas layout: least waste first, compact shape, both directions within the limit | Done, in-game check of a long animation pending |
| 8c | Shared animation grid: every map of a material is imported with the grid of the material, specular maps from normal map or `$envmapmask` alpha become sprite sheets, phong boost clamped | Done, compiled against the engine, in-game check pending |
| 9 | Content manager: `Content/` with case-insensitive loose folders, VPK v1/v2 reader, `gameinfo.txt` search paths, VMT include loading; textures cached by path | Done. 15 new tests pass, loose files with mixed-case paths verified in game on Linux. VPK and gameinfo were unit tested only at first; smoke test D1 and D2 (real game folder, Linux) are ticked since. D1 is to be repeated after the Steam fallback of 5 December |
| 10 | Typed converters: PBS converter reads the VMT only through the typed getters (`PbsSettings`), shared `SourceMaterialConverter` base logs the parameters nothing consumed (`UnreadParameterReport`) after each conversion, shared `TextureProxies` end step | Done. The 16 new tests pass and the mod compiles against the engine (1 December 2026). In-game check of the behaviour changes pending |
| 10b | Native import progress indicator per file, per file error handling, concurrent texture saves, parallel frame decoding and pixel operations, `textureSaveFormat` setting, timing log per texture | Done, compiled against the engine, 8 new tests, in game check pending (indicator position and look, speed) |
| 10c | Batch grid: one shared grid for textures, materials and LUTs with even spacing and a fixed origin, `importGridSpacing` setting, 9 new tests | Done, compiled against the engine, in game check pending (spacing against item sizes) |
| 11a | Skies: six VMTs become one cubemap with a skybox (`SkyFaces`, `SkyImporter`), `Plan` makes the six files one batch item. Eyes (`$iris`), teeth, cable, splinerope and `sky` shader names. Settings `skyUpQuarterTurns`, `skyDownQuarterTurns`, `activateImportedSky` | Done, 37 new tests, compiled against the engine, in-game check pending (face orientation and rotation, preview sphere, skybox look) |
| 12a | In-game round of 4 December 2026. Reported: water works, teeth fine, sky face orientation good, skies too dark (`sky_borealis01`), cable flat, eyes only albedo. Changes (written without a .NET SDK; compiled and run in the later rounds, see 12b and the verification of 7 December): cable and splinerope use the lit conversion; eyes take `$corneatexture` as the normal map; 8 bit skies as 8 bit sRGB cubemap with per face brightness log; `$detailscale` folded into a static detail transform; `tintSpecular` implemented; the LUT debug texture removed | Done: compiled and tested (12b, 7 December). Its in-game rows (A9 to A11, A13) are in the checklist |
| 12b | In-game round of 5 December 2026 (239 tests passed first, engine check passed). Findings and fixes, all compiled, checked with `tools/engine-check/run.sh` and 252 passing tests: `$nocull` now gives `PBS_DualSidedSpecular` (`PbsTarget` wraps the two classes; materials with a detail or height map stay single sided, the dual sided material has no slots for them); the specular map made from the albedo alpha built a bitmap with the mip flag set but only the base level (`Length of data doesn't match ... Expected 21844, Got 16384`), fixed; batch placement measures each item and lays out the grid again when the batch is done (`GridLayout.Pack`, `ImportGrid.FinishAsync`); content lookup also finds a `gameinfo.txt` directly below the dropped folder, logs what it searched, and has the setting `contentSearchPaths`; a missing texture is an info line instead of an error with a stack trace; `VmtRegexTesting` removed from the solution (it targeted net9.0 and broke `dotnet build`). Result: A3 cutout works, B5 and B6 depend on the sky (use `skyLdrAs8Bit` per sky), B3 grey face: white band was next to the yellow wall with the default of 3 turns (0 puts it next to red, not applied, see question 21), C1 ball is the red tinted LUT | Retest A3, A13, C3 and D1 in game (their checklist rows are open again since 7 December, section 4a) |
| 12c | Stage 12 core (6 December 2026, compiled with the engine check, 266 tests): `HdrPixels` decodes RGBA16161616F, RGBA16161616, R32F, RGB323232F, RGBA32323232F and compressed HDR (name ends in `hdr`) to linear floats, the VTF library tone maps the first and cannot read the 32 bit ones; a single `.vtf` drop with such a format becomes a half float `Bitmap2D` (first frame only); a cubemap VTF (6 faces) becomes a `BitmapCube` with `StaticCubemap` and a preview sphere, the faces mapped like the sky faces without the quarter turns of the separate sky images (question 22); a volume VTF (several slices) becomes a `Bitmap3D` / `StaticTexture3D`; the smoke test set has `sample-set/formats` (h01, h02, h03, c01, c02, v01) | Section E of the checklist: E1 to E3 (HDR textures) are ticked, E4 to E6 (cubemap, half float cubemap, volume) are still open |
| 15b | In-game smoke test set: `tools/smoke-test/generate.py` writes 13 materials, 6 sky faces and a LUT with marker bands, `CHECKLIST.md` gives the expected result of each | Done (set generated, header layout compared with the VTF reader of `sledge-formats`), not yet run in game |
| 17a | Engine-free DMX binary reader (`Dmx/`) and PCF model (`Pcf/`), 13 tests with a test writer | Written, compiled with the engine check and the 13 DMX tests pass (7 December 2026); the format rules (string table sizes per version, where names live) are from memory and **unchecked against a real .pcf**, see question 19. Not wired in: no `.pcf` extension is registered and nothing calls the reader |
| 15a | Engine compile check as a script in the repo (`tools/engine-check/`) | Done |
| 17 | Particle systems from `.pcf` files (DMX reader, plan, PhotonDust components) | Planned, see section 5. `PhotonDust.dll` is supplied; fields still to list, no real `.pcf` yet |
| 13 | Detail layer and blend modes | Done in code (7 December 2026), 12 new tests, compiled. Decision: the native detail slot only, no baking, so one texture is shared and no extra GPU memory is used. `DetailBlend.Plan` reads `$detailblendmode`, `$detailblendfactor` and `$detailtint`: mode 0 is native, mode 7 and any factor below 1 or tint are approximated (slot applies the detail in full, untinted; one log line each), every other mode and a factor of 0 leave the detail out (not loaded, not saved, a log line), which also allows `$nocull` double sided again. In-game rows F1 to F3 pending: the slot is assumed to modulate like mode 0 |
| 14 | Proxy coverage | Done in code (7 December 2026), 17 new tests, compiled. `ProxyFolder` (engine-free, `Valve/ProxyFolder.cs`) runs before every conversion in `SourceMaterialConverter`: `Equals`, `Add`, `Subtract`, `Multiply`, `Divide`, `Abs`, `Clamp`, `LessOrEqual` and `SelectFirstIfNonZero` are evaluated and written back as parameters; `Sine`, `LinearRamp`, the noise proxies and the game driven ones are logged with the reason and the material keeps its own value; anything computed from them is logged too; unknown proxies are logged as not supported. The animation and scroll proxies stay with their own steps. Rows F4 and F5 of the checklist pending |
| 17b | Statistics and dump tool for particle files (20 December 2026): `PcfStatistics` counts functions and parameters over files and gives the share of function uses that have a mapping rule, `PcfDump` lists a file, `PcfScan` reads files and folders and records the ones it cannot read, `tools/pcf-dump` is the command line over them (needs no Resonite install, only a .NET SDK) | Done, engine-free, tested on synthetic files. The real counts need real `.pcf` files |
| 17c | `ParticlePlan` and `ParticlePlanner` (20 December 2026, engine-free, `Particles/Plan/`): emit_continuously, emit_instantaneously, initial particles, Lifetime Random, Radius Random, Alpha Random, Color Random, Rotation Random, Rotation Speed Random, Sequence Random, Position Within Sphere/Box Random, Movement Basic, Radius Scale, Alpha Fade and Decay, Color Fade, the renderer kinds, children with delays (cycle and depth safe). Everything in a plan is already in metres, seconds, degrees and Resonite axes. A function without a rule lands in `Unsupported` with its list and a reason, parameters nothing read are reported per function (`ParticleReport`) | Done in code, 32 new tests (343 in all). Parameter names and defaults are from memory of the Source SDK, tested only against synthetic files (question 23). Not compiled against the engine: the files use only `System.*` types and are included by the project's default globbing, but `tools/engine-check/run.sh` was not run |
| 8d | Animated textures as one texture per frame, swapped by an `AssetMultiplexer` (`animatedTextureMode`, an enum shown as a drop down: Auto, Atlas, Frames). Auto: frames for surfaces, sprite sheet for the unlit family. Fixes tiling surfaces, which showed neighbouring frames and empty cells with the sprite sheet | Done, 4 new tests, compiled against the engine, in-game check pending (the multiplexer drive, load time and memory of 100+ small textures) |
| 11c | Water: own converter (`WaterParser`, engine-free `WaterSettings`), decision against `RefractMaterial`/`FresnelMaterial` written down (section 3.7). Closes stage 11 in code; eye refraction and rope geometry moved to stage 16 | Done, 6 new tests, compiled against the engine, in-game check pending (look, animated ripples, tint) |
| 11b | HDR skies: half float cubemap from `$hdrcompressedtexture` and `$hdrbasetexture`, face `$basetexturetransform`, settings `skyPreferHdr` and `skyBrightness` | Done, 41 sky tests, compiled against the engine. 8 bit skies were half as bright as HDR ones and stretched, fixed from a measurement (stage 11), in-game check pending |

**Verification status**

- **Run of 20 December 2026: 343 unit tests pass, 0 fail** (.NET 8.0.134 SDK, offline restore), the 32 new ones cover stages 17b and 17c. `tools/pcf-dump` builds with 0 warnings and 0 errors and was run on a synthetic binary `.pcf` (listing, statistics, missing file, no arguments). The engine compile check was **not** run (the game assemblies were not available), so the mod project itself was not compiled that day.
- Run of 7 December 2026: **311 unit tests pass, 0 fail** (`dotnet run --no-restore` with a .NET 8 SDK, offline restore from an empty folder) and **`tools/engine-check/run.sh` passes** against the supplied `Resonite_dlls` (0 errors; the 2 warnings are in the untouched `sledge-formats` submodule). The 13 DMX/PCF tests are included. Nothing in this paragraph needs the game; nothing in game was run on that date.
- Earlier count, 219 unit tests (run on 2 December 2026): the 146 of stages 9 and 10 (the 16 of stage 10 included), 8 for progress and big pixel arrays, 9 for the batch grid, 44 for skies, eyes and the new shader names (the earlier count of 204 was 3 short) 6 for water, 1 for the frame count of a grid with empty cells, 1 for the animation of the shipped `water02.vmt`, 1 for the frame sources and 3 for the animation mode.
- The engine compile check passes with water included (2 December 2026). The `RefractMaterial` and `FresnelMaterial` fields were listed with a reflection tool over the patched copies.
- The whole mod compiles with no errors against the real `FrooxEngine.dll`, `Elements.*`, `Renderite.Shared`, `ResoniteModLoader` and `0Harmony.dll`, by `tools/engine-check/run.sh`. It copies the game assemblies, rewrites their .NET 11 `System.*` references to 8 and compiles the sources with net8.0. The Harmony stub is no longer needed, since the real `0Harmony.dll` is used, which also checks the Harmony call signatures. A deliberately wrong call was caught, so the check is real; the sky code failed it several times on the way (a missing using, a wrong save overload, a name clash with the engine's `ImportItem`).
- The calls made by name through reflection were checked against the engine: `AssetHelper.associatedExtensions`, its `ImportExtension` struct, `UniversalImporter.Import` and `ImportTask`, and the animation component members.
- The calls of the progress indicator (`EntityHelper.SpawnProgressIndicator`, `IProgressIndicator`, `LocalDB.SaveAssetAsync` with extension and quality) compile against the engine. The range (0 to 1) and the thread safety of the indicator come from reading the engine IL of `ProgressBarInterface`.
- The sky code uses `BitmapCube`, `LocalDB.SaveAssetAsync(BitmapCube)`, `SlotAssets.AttachCubemap`, `Projection360Material.Cubemap`, `Skybox.Material` and `CubemapImporter.CreateSphere`; their signatures were read from the engine and compile.
- Not verified: anything that needs the running engine, including that the Harmony patch runs and that a `BitmapCube` built with the constructor `(size, size, format, mipmaps, profile)` without an allocator saves and loads correctly.

### 4a. Remaining work to completion (7 December 2026)

**What "complete" means here.** Release 0.7.0 is the materials and textures importer finished: stages 13, 14 and 15 done and every in-game check below closed. Release 0.8.0 adds particle systems (stage 17). Stage 16 (geometry) is on demand and not part of completion. Stages 0 to 12 are done in code; the mod compiles against the engine and the engine-free rules are tested (section 4, verification status). What is missing falls in four groups.

**A. In-game checks still open** (no code unless one fails; rows are in `tools/smoke-test/CHECKLIST.md`)

| Item | Check | Settles |
| --- | --- | --- |
| A3, A13, C3, D1 | Retest the round 2 fixes of 5 December: cutout single sided (A3), specular map from the albedo alpha (A13), batch grid sized by item bounds (C3), `contentSearchPaths` and the Steam fallback (D1). Their rows were reopened | Row 12b |
| B3 | Rotation of the bottom sky face (`skyDownQuarterTurns`), judged with a real sky: the floor must continue the wall seams. The top face is confirmed | Question 21 |
| E4, E5, E6 | Cubemap `.vtf` (8 bit and half float) and volume `.vtf`, including `v02_volume_lut_changed.vtf` in a `LUT_Material`; orientation of up and down of cubemap files | Question 22, stage 12 |
| A2 | The result of the vertical shift was not written down. Record which way the red band moved, then keep or drop `flipTransformVertical` | Question 7 |
| Sky brightness | Same sky with `skyPreferHdr` off and on; does the factor 2 for 8 bit skies hold for skies of other games; does a saved half float cubemap reload (B1 and B6 passed, which suggests the cubemap save works without an allocator, question 12, but a saved and reloaded world was not tried) | Questions 12, 13, 16 |
| Speed | `textureSaveFormat` `png` against `webp` (logged save times); frame swapping cost of animated surfaces against `Atlas`; load time of 100+ frame textures | Questions 9, 17, 20 |
| Rows 8b, 8c, 10b, 10c of section 4 | Still say "in-game check pending". If the smoke test covered them, mark them done; if not, add a checklist row | Section 4 |

**B. Code still to write for 0.7.0**

| Item | State today | Size |
| --- | --- | --- |
| Stage 13, detail blend modes | Code done (`Materials/DetailBlend.cs`, `DetailBlendTests.cs`). Left: smoke rows F1 to F3 in game (does the slot modulate like mode 0?); if it does not, adjust the table in `DetailBlend` | S |
| Stage 14, proxies | Code done (`Valve/ProxyFolder.cs`, `ProxyFolderTests.cs`). Left: smoke rows F4 and F5 in game. Not folded yet, reported as not supported: the `TextureTransform` proxy (translate, scale and rotate variables), `Exponential`, `Int`, `Frac`, `Cosine`, `Cycle`... and every other proxy not listed in section 4. Decide per proxy whether real content needs it, using the log of a real game folder | S |
| Dual sided for other kinds | Done for alpha clip (7 December, 282 tests). Check opaque and translucent `$nocull` materials with `doubleSidedMaterials` on; if fine, make it the default and drop the setting | S |
| Limits to decide: fix or accept | `$additive` for lit shaders, `unlittwotexture` `$texture2`, `$ignorez`, teeth `$illumfactor`, eyes `$ambientoccltexture` (the field of `PBS_Specular` was not checked), rotation of static transforms, HDR textures used by a material (decoded to 8 bit), animated HDR frames, water refraction and depth fade, second and further layers of blend shaders (needs vertex colours, so geometry). Each gets a fix or a written, accepted limit in section 7 and the README | S each |
| Stage 15, release gate | Smoke test rows for stages 13 and 14 (section F of the checklist), README and this document in step with section 3.1, version 0.7.0 in five places (`Sledge2Resonite.csproj` twice, `Properties/AssemblyInfo.cs` twice, `ModVersion` in `Sledge2Resonite.cs`), `CHANGELOG.md`, tag and release DLLs | S |

**C. Particle systems for 0.8.0 (stage 17)**

| Step | State | Needs |
| --- | --- | --- |
| 17a, reader and model | Done: `DmxReader`, `PcfFile`, `PcfSystem`, `PcfFunction`; 13 tests pass. The version rules in `DmxEncoding.For` are unchecked (question 19; SourceIO only writes DMX, through an external library, so it cannot settle them) | A real `.pcf` of version 2 and one of version 5 |
| 17a, PhotonDust fields | Type names are listed, fields are not. `PhotonDust.dll` is supplied and a .NET SDK was available on 7 December, so a reflection dump is possible now | One session with a small reflection tool |
| 17b | Done: `PcfStatistics`, `PcfDump`, `PcfScan` and `tools/pcf-dump` (20 December), the used-functions report of the plan is `ParticleReport`. Left: run it on real files, read which functions are `no rule`, order the next rules by count | Real `.pcf` files |
| 17c | First set done (20 December): see section 4, row 17c, and question 23 for what is unchecked. Left: rules for the functions the counts of 17b show, forces and noise, once PhotonDust has something to map them to | 17a fields, 17b counts |
| 17d | `ParticleImporter`; register `pcf` in `ImportExtensionRegistrar` and `UniversalImporterPatch` (both list only `vtf`, `vmt` and `raw`); five reference effects | Compile check, in game |
| 17e, 17f | Children with delays, control points, trails, `render_models` placeholder; settings `pcfSystemLimit`, `pcfNameFilter`, effect scale; docs; question 15 (`$additive`, `$overbrightfactor`, `$vertexcolor` for particle materials) | In game |

**D. Needed from outside this repo**

- Real `.pcf` files: one from a Source 2013 game (Team Fortress 2, Black Mesa, Half-Life 2) and one from a newer one (CS:GO, Portal 2).
- A note of which of the open rows in group A were already run, and with what result.
- A Resonite build that matches the supplied dlls for the in game rows. Compile checks do not replace them.

## 5. Recommended next stages

Effort: S is under a day, M is a few days, L is a week or more.

### Stage 8: static texture transforms (S), implemented

Apply `$basetexturetransform`, `$bumptransform` and `$detailtexturetransform` as a fixed scale and offset on the material. Source's centre, scale and translate map to Resonite's `uv * scale + offset` as `offset = centre * (1 - scale) + translate`. Rotation has no equivalent and is logged. Skip a field that an animation or scroll already drives. Check the vertical direction in game with a test material (a translate of 0.25 on a texture with a marked top edge) and flip the `flipTransformVertical` setting if the shift runs the wrong way.

### Stage 9: content manager and case-correct lookup (M), implemented

Replace the `materials` folder heuristic with an `IContentProvider` abstraction: loose files, `gameinfo.txt` search paths and VPK archives (check the licence of any VPK library first). Source paths are case-insensitive, so lookups must correct the case on case-sensitive file systems. Texture and include resolution both go through it. This is the biggest unlock for real game content, and it matters most on Linux.

Implemented in `Content/` (section 3.4). Verified: tests pass, and loose files with mixed-case paths import in game on Linux. Still to try: a real game folder with a `gameinfo.txt` and VPKs. The VPK reader is tested only against archives written by the test suite.

### Stage 10: typed converters and an unsupported-parameter report (M), implemented

Move the PBS converter from a plain dictionary to the typed `Vmt` getters, so `UnreadKeys` works. After each import, log the parameters nothing consumed. This shows what is left to support and prevents silent regressions. Introduce a shared converter base with mixins (detail, bump, phong, envmap) in the style of SourceIO.

Implemented as follows. `PbsSettings.FromVmt` reads everything the PBS conversion uses (textures in file order, `$ssbump`, `$color`, `$detailscale`, `$selfillum` and its tint, `$pomscale`) through the typed getters and composes the existing `AlphaUsage` and `SpecularSettings` groups, which already hold the envmap and phong rules. C# has no multiple inheritance, so the mixins are these composable engine-free settings groups rather than base classes. `SourceMaterialConverter` is the shared base: it runs `ConvertCoreAsync` and then logs `UnreadParameterReport.Describe` (one line with shader, count and keys, cut at 30 keys). The report is skipped when a conversion throws, since everything after the failure would look unread. Compile tool flags (`%...`) and `$surfaceprop`, `$model` and `$flags*` are not reported. Only parameters a converter really converts count as read, so `$detailblendmode`, `$envmap` and the like show up as the work left for stages 11 to 14. `TextureProxies.ApplyAsync` replaces the animation, scroll and static transform sequence that each converter repeated.

Behaviour changes to check in game: `$selfillum` and `$ssbump` now accept values like `1.0` (they needed exactly `1`), an unreadable `$selfillumtint` gives an untinted glow instead of keeping the default emissive color, and `$detailscale` also accepts a bare pair without brackets. Open: the unlit and refract converters still read their parameters inline (`$basetexture`, `$refracttint`), so their unread lists are complete but they have no settings class yet.

### Stage 11: remaining shaders (M to L), done in code

- **Sky (done in code, in-game check pending):** the six `UnlitGeneric` materials (`bk`, `rt`, `ft`, `lf`, `dn`, `up`) are combined into a cubemap with a skybox, see section 3.6. HDR skies (separate `_hdr` variants) wait for stage 12. Decision taken: build the cubemap with `BitmapCube` and save it like the engine's own `CubemapCreator`, rather than using six textures and its creator component, which is a UI tool with a button.
- **Sky brightness (measured and fixed, in-game check pending):** the 8 bit faces and the `_hdr` faces of Valve's `sky_day01_01` (supplied as a test sky) are the same picture. Compared at their native 512 x 256, the HDR faces decode to **exactly twice** the 8 bit faces in linear light: correlation 1.000 on three faces and 0.956 on the sun face, and a ratio of 2.00 to 2.04 in every band of rows (2.01 median on unclipped pixels). So the HDR decode and the 8 bit sky differed by a constant factor of two, which matches Source's LDR overbright factor of 2. The 8 bit sky is therefore shown at twice its texture (`SkyFaces.LdrSkyBrightness`, applied to the tint of the sky material, only when the 8 bit textures are used and some face has a texture), and the HDR decode is kept as it is, since the sun of the HDR faces needs the range and the two now agree. The setting `skyBrightness` multiplies both, and 0.5 undoes the boost for an 8 bit sky. If in game both skies still differ, check the sRGB handling of the 8 bit cubemap first. The measurement is a ratio of the two texture sets, not a statement about what Source's shader does.
- **Half height faces without a transform (fixed):** Valve's 8 bit sides of `sky_day01_01` are also 512 x 256 and their plain materials have no `$basetexturetransform`; only the `_hdr` materials say `scale 1 2`. An 8 bit sky was therefore stretched over the whole face while the HDR sky showed the image in the upper half with the last row repeated below, so the two did not even have the same horizon. A side face whose texture is exactly twice as wide as high and whose material has no transform is now taken as the upper half of the face (`SkyFaceMaterial.TransformFor`); top and bottom faces and square sides are unchanged. This is a heuristic: a cube face is square, so a 2:1 image cannot be meant to fill it.
- **Eyes, eyerefract, teeth (done, minimal; the rest is stage 16):** the iris is the albedo of the vertex lit conversion, teeth are vertex lit. Open: the cornea (`$corneatexture`) and a refraction effect. Both need the eye geometry, which is a mesh matter and belongs to model import.
- **Cable and splinerope (done, minimal):** the unlit conversion with the rope texture. The spline geometry is mesh data.
- **Water (done in code, in-game check pending):** decided and built, see section 3.7. A transparent PBS metallic with the normal map and the fog colour, chosen over `RefractMaterial` and `FresnelMaterial` because only the PBS material keeps animated ripples. `refract` stays as it was.
- **Moved to stage 16:** the eye cornea and refraction and the rope spline geometry need mesh data, so they wait for model import.

### Stage 12: texture formats (M)

**Status 6 December 2026: core done in code, in-game check pending (row 12c).** Not done: HDR textures that a material uses (they stay 8 bit), animated HDR frames, mipmaps of imported HDR textures, a preview for volume textures.

HDR and floating point VTF formats, cubemap faces and volume textures. First check what `Sledge.Formats.Texture` decodes, since `GetBgra32Data` is 8 bit. Cubemaps are needed for stage 11 skyboxes, and for environment maps if they are ever supported.

### Stage 13: detail layer and blend modes (S to M)

Decided and done on 7 December 2026: use Resonite's native detail slot only and never bake the detail into the albedo, because baking costs GPU memory and loses the sharing of one detail texture between materials. The slot (`DetailAlbedoTexture`, `DetailTextureScale`, `DetailTextureOffset`) has no mode, strength or tint, and is assumed to modulate like mode 0.

| Mode (Valve names) | Handling |
| --- | --- |
| 0 DecalModulate | Native |
| 7 Two-pattern DecalModulate | Slot used, approximated (Source reads only red and alpha of the detail) |
| 1 Additive, 2 Translucent detail, 3 Blend factor fade, 4 Translucent base, 5 Unlit additive, 6 Unlit additive threshold fade, 8 Multiply, 9 Base mask via detail alpha, 10 SSBump bump, 11 SSBump albedo | Detail left out and logged. Not loaded or saved either |
| Not 0 to 11 | Left out and logged |

`$detailblendfactor` below 1 and a `$detailtint` other than white cannot be done by the slot, so the detail is applied in full and untinted and one line per difference is logged; a factor of 0 leaves the detail out. A material whose detail is left out is no longer held to the single sided material (`NeedsDetailOrHeight`). `$detailtexturetransform` was already handled with the other static transforms (stage 8). The rules live in `DetailBlend.Plan` and are tested engine-free.

### Stage 14: proxy coverage (S to M)

Proxies that resolve to a constant (`Equals`, `Add`, `Multiply`, `selectfirstifnonzero`) can be folded into static values. Time-driven ones (`Sine`, `LinearRamp`) have no direct equivalent and should be logged as unsupported, not ignored silently.

Done in code on 7 December 2026 (`Valve/ProxyFolder.cs`): operands are numbers, vectors (a scalar is repeated, `{}` colours become 0 to 1) or `$variables` of the material; the proxies run in file order once per material; a result that depends on a time or game driven proxy is itself reported, not folded. Source's `TextureTransform` proxy is not folded yet (see section 4a).

### Stage 15: quality gates and release (S)

- Keep the verification build as a script in the repo, done: `tools/engine-check/run.sh`. It cannot run in CI because it needs the game's assemblies.
- Add an in-game smoke test: a small set of sample VMTs and VTFs (the animated flare, an SSBump, an alpha-tested material, a refract material) with the expected result for each.
- Document supported shaders and limits in the README (done, 1 December 2026; keep it in step with section 3.1).
- Version 0.5.0 after stages 7 to 10 (not released on its own, shipped with 0.6.0).

### Stage 16: geometry-dependent shaders (L, only on demand)

Vertex blending (`WorldVertexTransition`, 4-way blend) and lightmaps need mesh data. This only makes sense together with BSP or MDL import. Eye geometry (cornea, refraction) and rope splines (`cable`, `splinerope`) belong here too.

### Stage 17: particle systems (XL, not started)

**Goal.** Dropping a Source `.pcf` file (a particle configuration file) spawns the effects in it as Resonite particle systems that look like the original: a fire, steam, sparks, muzzle flash, smoke. An exact match is not the goal. Source simulates with its own operators and random numbers, so the aim is the same size, speed, lifetime, colour change and material. Source 2 `.vpcf` files are out of scope. Games such as Black Mesa, Team Fortress 2 and Left 4 Dead ship their effects as PCF.

**What Source has.** A PCF is a binary DMX file (Valve's datamodel format: a header comment line `<!-- dmx encoding binary N format pcf 1 -->`, a string table, a list of typed elements with GUIDs, then their attributes). The root holds an array of particle system definitions. Each definition has fixed attributes (`material`, `max_particles`, `initial_particles`, `radius`, `color`, `rotation`, `sequence_number`, `group_id`, `maximum_time_step`) and seven lists of function elements: **renderers**, **operators**, **initializers**, **emitters**, **forces**, **constraints** and **children**. A function element has a `functionName` (for example `emit_continuously`, `Lifetime Random`, `Position Within Sphere Random`, `Movement Basic`, `Alpha Fade and Decay`, `render_animated_sprites`) and attributes specific to that function. A child is another definition plus a start delay. Control points (CP0, CP1, ...) are the places effects attach to, set by the game at run time. The attribute and function names above are from memory of the format and of the Valve Developer Community pages, so **the first step is to read real files and list what they contain** (17b), not to trust this list.

**What Resonite has** (read from the supplied assemblies, namespace `FrooxEngine.PhotonDust`): `ParticleSystem` (`MaxParticleCount`, `Style`, `SimulationSpace`), `ParticleStyle` (`Renderer`, a list of `Modules`, `UseSystemLocalScale`), `ParticleEmitter`, and three renderers: `BillboardParticleRenderer`, `MeshParticleRenderer` and `PointCloudParticleRenderer`. There are also `Legacy...Adapter` classes (gravity, rotation, trails ribbon, alignment, lights) that carry the older particle system's settings over. **The module classes themselves (emission shape, lifetime, colour over life and so on) are not in the supplied assemblies**: they live in a `PhotonDust.dll` that the field types refer to, which could not be loaded here. Getting that file is the first action of this stage, because the mapping below cannot be finished without the real module list and their fields.

**Tentative mapping** (to be corrected by 17b and the module list):

| Source | Resonite idea | Notes |
| --- | --- | --- |
| `emit_continuously` (rate, duration) | emitter with a rate | Duration then stop; Source's `emission_rate` is per second |
| `emit_instantaneously` (count) | burst | |
| `Lifetime Random`, `Lifetime From Sequence` | lifetime range | |
| `Radius Random`, `Radius Scale`, `Radius Start/End` | size and size over life | Source radius is half the sprite size, check |
| `Position Within Sphere/Box/Cylinder Random` | emission shape | Hollow shapes and distance bias need care |
| `Velocity Random`, `Initial Velocity Noise` | start speed and direction | |
| `Movement Basic` (gravity, drag) | gravity and drag | Source gravity is in units per second squared |
| `Alpha Fade In/Out`, `Alpha Fade and Decay`, `Color Fade` | colour and alpha over life | Needs a gradient or curve module |
| `Rotation Basic`, `Rotation Random`, `Rotation Speed Random` | rotation and spin | |
| `Sequence Random`, `Sequence From Life` | sprite sheet frame | Uses the animated sheets of stage 7 |
| `render_animated_sprites` | `BillboardParticleRenderer` | Orientation options (`orientation_type`) map to alignment |
| `render_sprite_trail`, `render_rope` | trails or ribbons | The legacy trails adapter suggests the engine has them |
| `render_models` | `MeshParticleRenderer` | Needs MDL import, so only a placeholder mesh |
| forces (`Pull towards control point`, `Random Force`, `Turbulence`, `Twist around axis`) | force modules if they exist | Else logged as unsupported |
| constraints (collisions, `Prevent passing through a plane`) | not supported | Source traces against the world, Resonite has no such data |
| children | one particle system per child on a child slot, delayed | Or sub-emitters if PhotonDust has them |
| control points | child slots of the effect root | CP0 is the root |
| `material` | the existing material converter | Particle materials are `SpriteCard` or `UnlitGeneric` VMTs, already converted, with sprite sheets |

**Architecture** (same split as the rest of the mod: engine-free rules with tests, a thin engine part):

- `Dmx/` (written, 4 December 2026; the folder is at the top of the mod project, not under `Particles/`): the binary DMX reader (engine-free): header, string table, element table, attribute values and arrays, element references. Own code from the format description, not copied from another project (check the licence of SourceIO before borrowing anything, see `THIRD_PARTY_NOTICES.md`). It reads only; it never has to write, apart from a small test writer that builds files for the tests, as the VPK tests do.
- `Pcf/` (started: `PcfFile`, `PcfSystem`, `PcfFunction` with typed getters, children with delays, root systems, cycle safe descendants; the used-functions report is still to do): the PCF model (`ParticleSystemDefinition` with its function lists, `FunctionCall` with a name and a typed attribute bag, children with delay), and a report of used functions in the style of `UnreadParameterReport`: after each import the log says which functions and attributes nothing consumed.
- `Particles/Plan/`: an intermediate `ParticlePlan` per system (emission rate and bursts, lifetime range, size range and curve, colour and alpha gradient, speed, gravity and drag, shape, renderer kind, material path, sheet frames, children with delays, a list of unsupported functions). The mapping from definitions to plans is engine-free and unit tested. This is where the Source arithmetic lives, so a change in the module list only touches the engine part.
- `Importing/ParticleImporter.cs`: builds the components from a plan on the world thread, spawns the effect in front of the user (a preview, like the sky sphere), imports its material through the existing converters. Dispatch: `.pcf` gets added to the dropped extensions like `.vtf`.

**Large files.** One PCF can hold hundreds of systems (children included). Default: import only the root systems (those that are nobody's child) into the batch grid, capped by a setting (`pcfSystemLimit`, default 64) with a log line about the rest, and import children with their parent. A name filter setting (`pcfNameFilter`) allows picking effects out of a big file.

**Steps.**

| Step | Content | Size | Verified by |
| --- | --- | --- | --- |
| 17a | **`PhotonDust.dll` is now supplied (4 December 2026).** Names found in its metadata, not yet checked for fields: emitters `PointEmitter`, `BoxEmitter`, `SphereEmitter`, `CircleEmitter`, `ConeEmitter`, `CylinderEmitter`, `LineEmitter`, `MeshEmitterBase`, `SkinnedMeshEmitter`; initializers `SpeedConstant/RangeInitializer`, `RotationConstant/RangeInitializer`, `AngularVelocity...Initializer`, `ColorListInitializer`, `ConstantValueInitializer<T>`, `RangeValueInitializer<T>`; modules `PositionSimulatorModule`, `RotationSimulatorModule`, `AlphaOverLifetimeGradient`, `ColorOverLifetimeGradient`, `TextureSheetAnimator`, `ParticleTrailsModule`, `ParticleRibbonsModule`, `ParticleLightsModule`, `RibbonSplitterModule`; sub-emitters `ParticleBirthSubEmitter`, `ParticleDeathSubEmitter`, `ParticleLifetimeSubEmitter`. So the mapping table has targets for emission shapes, speed, rotation, colour and alpha over life, sprite sheets, trails and sub-emitter children. Still to do: list the fields with a reflection tool (needs .NET) and decide the mapping. Original text: Get `PhotonDust.dll`, list its module types and fields (as was done for the sky) and decide the mapping table; write down which Source functions have no module | S | A reflection dump committed to the repo notes |
| 17b | DMX binary reader and a dump tool that lists the systems, functions and attributes of a PCF, with a count per function over a set of files | M | Tests on synthetic files, and a real PCF from the user; the counts set the order of 17c |
| 17c | `ParticlePlan` and the mapping for the most used functions (emission, lifetime, size, colour and alpha over life, movement, sphere and box shapes, sprite sheet frames) | M | Unit tests per function with numbers taken from real effects |
| 17d | Engine part: one system with a billboard renderer and the material, preview in front of the user, unsupported report in the log | M | Compiles against the engine; in game with five reference effects (steam, smoke, fire, sparks, muzzle flash) |
| 17e | Children with delays, control points, trails and ropes, `render_models` placeholder | M | In game |
| 17f | Limits, name filter, README and `AGENTS.md`, release 0.8.0 | S | Docs match the code |

**Risks and decisions to take early.**

- **PhotonDust is internal.** Its module classes may change between Resonite builds, and a mod that adds components by type breaks when they do. Keep all component names in one place (a table in the engine part), add them through the type name lookup rather than a compile time reference where that is possible, and log a clear message when a module is missing instead of failing the import.
- **Units and scale.** Source units are inches-ish (one unit is about 1.9 cm). Use one constant shared with any later model import, and make the effect scale a setting.
- **Time and randomness.** Source steps its simulation at a fixed rate and uses its own random sequences, so a one to one match is impossible. Compare with screen captures, not with numbers per particle.
- **Look of the sprites.** Most of an effect's look is its material: additive blending, the sprite sheet and the colour tint. The material conversion exists, but particle materials depend on `$additive`, `$overbrightfactor` and `$vertexcolor`, which are partly unsupported today (see stages 11 and 13). Check them with the reference effects.
- **Format variants.** Games use different DMX encoding versions (older files store strings inline, newer ones use a string table). Support what the target games' files need, found by testing, and reject the rest with a clear message. Text (keyvalues2) DMX is not needed for PCF.
- **Dependencies.** Effects refer to materials and sometimes to models by path. Materials go through the content manager (stage 9). Models are not imported, so such a renderer shows a placeholder and says so in the log.

**Out of scope.** Source 2 `.vpcf`, world collision, lighting of particles (`lit` sprites), view model effects, per-particle scripting by the game, and exporting.

**Status 20 December 2026.** 17b and 17c exist as engine-free code with tests (section 4, rows 17b and 17c): `Particles/Plan/ParticlePlan.cs` (the plan, with `SourceSpace` for the units and axes), `ParticlePlanner.cs` (the mapping and `ParticleReport`), `CurveMath.cs`, and `Pcf/PcfStatistics.cs`, `Pcf/PcfScan.cs`, `tools/pcf-dump`. Still not done: the PhotonDust field listing, any real `.pcf` file, `ParticleImporter`, the `.pcf` registration and the settings. The unit and axis conversion (`MetersPerUnit` 0.01905, `SpriteSizePerRadius` 2, Source to Resonite axes as (-y, z, x)) and every parameter name and default in `ParticlePlanner` are unchecked (question 23). Next actions in order: run `tools/pcf-dump` on real files and add rules for the most used functions it reports as `no rule`; list the PhotonDust fields; then 17d.

**Status 7 December 2026.** The engine-free half of 17a and the model of 17b exist and are tested (13 tests); nothing is wired into the importer, the `.pcf` extension is not registered, and there are no settings yet. Next actions in order: list the PhotonDust fields, get real `.pcf` files and check `DmxEncoding`, then 17b (dump tool) and 17c. See section 4a, group C.

### Suggested order

| Release | Stages | Theme |
| --- | --- | --- |
| 0.5.0 | 7, 8, 9, 10 | Correct and complete for the common shaders, real content paths |
| 0.6.0 | 11, 12 | Sky, water, HDR and cubemaps (11 and 12 done in code, in-game check of 12 pending). The version in the code is 0.6.0 |
| 0.7.0 | 13, 14, 15 | Detail layers, proxies, polish |
| 0.8.0 | 17 | Particle systems (`.pcf`) |

## 6. Open questions

1. **Alpha colour profile.** `ColorProfile` has a third value, `sRGBAlpha`. Colour textures whose alpha is data (masks, translucency) may be more correct with it than with `sRGB`. Test in game before changing.
2. **Detail texture profile (stage 13 uses the slot, so this stays sRGB until F1 says otherwise).** `$detail` is imported as sRGB because it is a colour layer in Resonite's material. SourceIO treats it as data because it blends in its own shader. Revisit with stage 13.
3. **Patch `replace` semantics.** `replace` currently only overwrites parameters the base already has, as Valve documents. SourceIO applies it to everything. Pick one deliberately.
4. **Engine animation helper.** `AtlasInfo` has an `AnimateTarget` method that builds the same driver setup. Using it would remove the reflection wiring, but its behaviour is unverified.
5. **Unknown shaders.** Fallback to the PBS conversion (current) or skip with a clear message. The fallback usually gives something usable, but can look wrong.
6. **Import hook.** The current workaround patches every `UniversalImporter` method that takes a file list, because Harmony cannot patch the runtime-async `ImportTask`. Revisit if Resonite exposes an official hook.
7. **Transform V direction.** `flipTransformVertical` defaults to on on the reasoning that Resonite's V runs up. Smoke test A2 is ticked but the result was not recorded (7 December 2026). Write down which way the red band moved, then drop the setting if one value is clearly right.
8. **Engine folders of a mod.** `|all_source_engine_paths|` is guessed from the folders around the game. **Answered 5 December 2026:** a drop from an export folder with no game around it found no archives. The setting `contentSearchPaths` now adds folders (with their archives), `.vpk` files and paths relative to the dropped folder, a `gameinfo.txt` directly below the dropped folder is used too, and as the last place the Steam games are searched (`SteamLibraries`, `SteamFallbackProvider`: Steam folders, every library of `libraryfolders.vdf`, games with a `gameinfo.txt`, games named like the dropped path first, opened lazily, setting `searchSteamLibraries`, `steamPath`). Windows registry is not read, only the usual folders and `steamPath`.
17. **Animation mode default.** `Auto` uses one texture per frame for surfaces. Check in game that the `AssetMultiplexer` drives the material texture, that 100+ small textures load acceptably (the atlas is one file), and the memory against the atlas (about the same pixels, more overhead). If frames are slow for long animations, cap the frame count or fall back to the atlas above a limit.
9. **Save format.** Lossless WebP (engine default) is probably the slowest step for big atlases. Compare the logged save times with `textureSaveFormat` set to `png`, then pick the default. A lossy format would be faster still but changes the pixels, which data maps (normals, masks) do not tolerate.

10. **Sky face orientation.** Measured on the six `inboundskyhdr_*` images (matching the pixel columns along the seams): going to the right from the front face you meet `lf`, then `bk`, then `rt` (best seams about 5 against 19 to 23 for the others), so with +X on the right when facing +Z, `lf` is +X and `rt` is -X, which is the mapping now used. The top image fits above the front face after one clockwise quarter turn (its right edge meets `ft`, its top edge `lf`, its left edge `bk`, its bottom edge `rt`), the default of `skyUpQuarterTurns`. The bottom image of that sky is black, so its rotation could not be checked. Still to confirm in game after the swap, and the settings stay until then. The old text follows. The mapping of Source faces to cube faces and the default quarter turns of the top and bottom images (1 and 3) are unconfirmed. Test with a known sky, fix the defaults, and drop the settings when one value is clearly right. A mirrored image would also need a flip.
11. **Sky activation.** Imported skies are not made the world skybox unless `activateImportedSky` is on. Revisit if users find the extra step annoying.
13. **HDR sky decode and storage.** Checked on the six `sky_day01_01_hdr*` images (the `up` one is 512 x 512 without a transform, `dn` is 4 x 4 and constant): after the decode the pixel columns along the side seams differ by only 0.003 to 0.008 in linear light, although every face has a different alpha scale, and the top face meets the sides with 0.005 to 0.007 along the same edges and rotation as the `inboundskyhdr_*` sky (so the default `skyUpQuarterTurns` of 1 holds). A wrong scale or a gamma curve would break those seams, so the relative decode is right; the absolute brightness is still open. Unverified: the compressed HDR formula (`rgb * alpha * 16`, linear, taken from the data of `sky_day01_01_hdr*` and `inboundskyhdr_*`, not from the Source shader), the brightness of the result against the 8 bit sky (compare the same sky both ways with `skyPreferHdr` off and on), that the engine saves and loads a half float `BitmapCube` (and makes a BC6H variant), and how Resonite shows the values above 1 (bloom).
12. **Cubemap save without an allocator.** `BitmapCube` is built with the constructor that takes no allocator. Sky imports (B1, B6) work in game, so saving and showing it does; still to confirm that it survives saving the world and loading it again. Use the constructor with the six bitmaps if it does not.

17. **Tiled animated materials.** Sprite sheets show neighbouring frames when the UVs pass 0-1. Option: import every frame as its own texture and drive the material's map with a `ReferenceMultiplexer` from the frame counter (the type exists in the supplied build). Untested: that it can drive an asset reference, and how 128 separate assets load. Build only if the limitation hurts in practice.
14. **PhotonDust modules.** Which module classes exist, whether they can be added from a mod without a compile time reference, and what they are called. Needs `PhotonDust.dll` (stage 17a).
15. **Particle materials.** Do `$additive`, `$overbrightfactor` and `$vertexcolor` need support in the unlit converter before particle effects look right? Decide with the reference effects of stage 17d.
16. **Sky brightness.** Answered by measurement: the HDR faces of `sky_day01_01` are exactly twice the 8 bit ones, so 8 bit skies get a factor of two. Open: whether the factor holds for skies of other games (the `inboundsky` set has no 8 bit/HDR pair to check against), and whether Resonite shows the 8 bit cubemap as the sRGB data it is. Compare in game.

18. **Dark skies (4 December 2026).** `sky_borealis01` (an `UnlitGeneric` sky with 8 bit textures, no `$color`) imported so dark that the faces could not be seen, orientation was good. The 8 bit path made a linear half float cubemap with the 2x gain applied, which should be brighter than the texture, so either the textures really are dark (a night sky with an aurora) or the engine treats the saved half float cubemap wrongly. Not decidable without the VTFs. Changed: 8 bit skies are stored as 8 bit sRGB by default (`skyLdrAs8Bit`), and each face logs its mean and maximum linear value. Update 5 December 2026: how a sky looks depends on the sky, there is no single right brightness, so `skyLdrAs8Bit` stays a per sky choice. Next: import the same sky with `skyLdrAs8Bit` on and off, read the `Sky face ...` log lines (a mean of 0.1 or more with a dark result puts the fault in the engine side), and compare with the checklist sky of `tools/smoke-test`, whose faces are mid bright colours. If both storage forms are dark, test the sRGB handling of the preview sphere and `Projection360Material`, and a tint above 1.
19. **DMX binary versions.** The reader was written from memory. Unchecked against a real file: the size of the string count (int16 below version 4) and of string indices (int16 below version 5), whether element names are table strings (assumed from version 4) and whether string attribute values are (assumed from version 4, array items inline). All of it is in `DmxEncoding.For`, one place. Needs one real `.pcf` of version 2 (Source 2013 games) and one of version 5 (CS:GO, Portal 2). The SourceIO copy in the repo cannot settle it: it only writes DMX, through an external library. The test `DMX: a truncated file ...` and the format exception show where a wrong rule breaks.
20. **CPU cost of frame swapping.** Water and other frame animated surfaces change the texture reference of the material every frame step (`TimeIntDriver` into an `AssetMultiplexer`), at the rate the VMT names in `animatedTextureFrameRate` (30 only when the proxy names none, `AnimatedTextureProxies.DefaultFramerate`). Not measured. Each step is a small update of one material property and no upload, but it scales with the number of animated materials in view. Measure with the world stats (`s06_lit_animated`, water) against `animatedTextureMode` = `Atlas`; if it matters, cap the rate at the display rate, lower the 30 fallback, and cap the frame count.
21. **Rotation of the bottom sky face (5 December 2026).** With the default of 3 clockwise turns the white top band of the grey `dn` test face sits next to the yellow (`rt`) wall. By the cube face geometry 0 turns would put it next to the red (`ft`) wall, but that band marks the top of the Source image, and the default follows the usual Source convention (top and bottom turned against each other), so the checklist expectation may simply be wrong. Decide with a real sky: the floor must continue the wall seams. Change `skyDownQuarterTurns` only if it does not.
22. **Orientation of imported cubemap files (6 December 2026).** The faces of a cubemap `.vtf` (right, left, back, front, up, down) are mapped like the sky faces, with 0 quarter turns for up and down. The reasoning: the separate sky images of up and down are cut from a cubemap with those faces turned, so the sky defaults of 1 and 3 turns cancel that and a cubemap face needs none. Not tested with a real cubemap. If a real `.hdr.vtf` shows up or down turned, add settings like `skyUpQuarterTurns` for it.
23. **Particle mapping constants and names (20 December 2026).** Written from memory of the Source SDK and the Valve Developer Community pages, tested only against synthetic files: (a) the parameter names and defaults of every rule in `ParticlePlanner` (for example `emission_rate` 100, `radius_min` 1 and `radius_max` 20, `rotation_offset_max` 360, the fade times of `Alpha Fade and Decay`, the spaces in `animation rate`); (b) `SpriteSizePerRadius` = 2, that is, that a sprite spans minus to plus radius; (c) the axis mapping of `SourceSpace.ToResonite`, (-y, z, x), which follows the sky face reasoning and is untested in game; (d) that the sprite `animation rate` means cycles a second unless `use animation rate as FPS` is set (the plan hands the raw rate over). Settle them with real `.pcf` files and the five reference effects of stage 17d, and change them only in `ParticlePlanner` and `SourceSpace`.

## 7. Known limitations

- Blend shaders import only the first layer.
- `unlittwotexture` ignores `$texture2`.
- Sprites are not billboarded, and `$ignorez` is not mapped.
- Modulate is approximated with the multiply blend mode.
- Static texture transform rotation is ignored, and the main textures share one transform (base wins over bump). The vertical direction of the translate is unconfirmed in game.
- Atlas animation only works where the UVs stay inside 0 to 1. On a surface that tiles the texture (seen in game with `water02` on a big plane) neighbouring frames and the empty cells of the sheet show, and the tile scale of the transform is lost. A single quad is fine and offset-only scrolling is not affected. Possible fix, not built (decision of 2 December 2026): one texture per frame driven by a `ReferenceMultiplexer`, see question 17.
- In frames mode, maps built from other textures (emission, specular from an alpha channel) show the first frame only (see section 3.3).
- Animation drives one scale and offset per material (atlas mode). Maps with a different frame count than the grid are resampled onto it, so they stay in step, but Source would cycle them with their own period. A static map under an animated one is repeated in every cell, which costs memory. When a specular map is taken from a smaller normal map alpha, the whole atlas is rescaled, so the mask bleeds a few pixels across frame borders.
- `$additive` is not mapped for lit shaders.
- Content lookup needs a `materials` folder in the path of the imported VMT to find the game folder. Engine folders that a mod's `gameinfo.txt` refers to are guessed from the folders around the game (section 3.4); a game installed somewhere else is not found.
- VPK checksums are not verified, and Respawn style or encrypted packages are not supported.
- The batch grid has one spacing for all items. A very large item (a big texture quad) can overlap its neighbours, raise `importGridSpacing`.
- Textures of one VMT are read from the content sequentially, only their conversion and saving run in parallel. The VPK reader and the content manager were not checked for concurrent use.
- Textures used by a material are decoded to 8 bit, so an HDR VTF used by a material loses range. Single `.vtf` drops, `_hdr` skies and cubemap files keep it (stage 12).
- HDR skies keep their range only when all six faces have an HDR texture, and the compressed HDR decode is an assumption (question 13).
- A sky needs all six `.vmt` files in one drop; the faces are not searched for in the game content. A sky face that is dropped alone becomes an unlit material.
- A sky's faces share one cube edge (the biggest face, power of two, at most 4096); smaller faces are scaled up. The saved cubemap has no format setting.
- Particle systems (`.pcf`) are not imported yet (stage 17).
- Detail maps use the native detail slot only: modes other than 0 and 7 leave the detail out, and `$detailblendfactor` and `$detailtint` are not applied (all logged, stage 13). Proxies that change over time or depend on the game (`Sine`, `LinearRamp`, noise, player and entity driven ones) are not applied: the material keeps its own value and the log names the proxy (stage 14).
- Eyes have no cornea projection or refraction (the cornea is only a normal map over the mesh UVs, like the iris), `$ambientoccltexture` is not used (the occlusion map field of `PBS_Specular` was not checked against the engine), teeth ignore `$illumfactor`, cable and splinerope have no geometry.
- `tintSpecular` multiplies the specular maps made at import (from albedo or normal map alpha, or from a mask). A specular map taken over as an animated atlas is not tinted.
- Water has no refraction, reflection tint or depth fade, and `refract` shares the same limits. The water look and its animated ripples are not seen in game.

## 8. Testing approach

- **Unit tests** (343 pass, run on 20 December 2026 after stage 17c; 311 on 7 December after stage 14; the counts 219, 238, 252, 256 and 266 in older texts were earlier states) cover everything engine-free: parsing, static texture transforms, content lookup (loose folders, VPK files built by a test writer, gameinfo, search order), conditions, patches, vectors, transforms, roles, pixel operations, atlas layout, alpha and specular rules, PBS settings, the unread parameter report, the converter base, unlit rules, the shader name table, the progress phases, big pixel arrays, the batch grid, sky naming, grouping, layout and cube size, the eye iris rule and the water settings. They run with `dotnet run` in the test project and need no packages (offline: `dotnet restore --source <empty folder>` once, then `dotnet run --no-restore`).
- **Compile check against the real engine** (`tools/engine-check/run.sh <folder with the Resonite dlls>`) catches wrong engine calls. Reflection-based calls are checked separately against the assemblies. The engine types to build against can be listed with a throwaway reflection or metadata tool over the patched copies, and the engine's own code can be read as a list of the calls in a method (that is how the `CubemapCreator` was studied).
- **In-game checks** remain manual, which is why stage 15 adds a sample set with expected results.
- New rules should be added as engine-free classes with tests first, then wired into a converter.

## 9. References

- SourceIO (MIT), the Blender add-on used as a behavioural reference for VMT parsing, conditions, patch materials and shader handling. Its notice is in `THIRD_PARTY_NOTICES.md`.
- sledge-formats (MIT), C# parsers and formats for Half-Life 1 and related engines. https://github.com/LogicAndTrick/sledge-formats/
- Valve Developer Community: shader parameter lists and proxy documentation, and for stage 17 the pages on the Particle System (PCF), the particle operators and the DMX format.
- Resonite engine types inspected from the supplied assemblies: `UnlitMaterial`, `PBS_Specular`, `AtlasInfo`, `UVAtlasAnimator`, `TimeIntDriver`, `Panner2D`, `AssetHelper`, `UniversalImporter`, and for stage 17 `FrooxEngine.PhotonDust.ParticleSystem`, `ParticleStyle`, `ParticleEmitter` and the three particle renderers.
