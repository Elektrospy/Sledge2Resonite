# Sledge2Resonite: Source 1 Material and Texture Conversion

Design document · mod version 0.4.0 · status as of 29 November 2026 (stage 10 and 9 as before; native import progress indicator and faster texture import added)

## 1. Purpose and scope

Sledge2Resonite is a Resonite mod that imports Source engine 1 assets dropped into the world: `.vtf` textures, `.vmt` materials and `.raw` colour correction LUTs. This document describes how the importer is built, what is done, and the recommended order for the remaining work.

**Goals**

- Convert Source 1 materials and textures to the closest fitting Resonite materials, as faithfully as the Resonite material set allows.
- Never fail an import because of an unknown shader or parameter: degrade, log what was skipped, and carry on.
- Keep the conversion rules testable without a Resonite install.

**Non-goals (for now)**

- Importing geometry (BSP, MDL). Features that need mesh data, such as vertex blending and lightmaps, are out of scope unless model import is added.
- Source 2 assets.
- Reproducing Source's lighting model exactly.

## 2. Architecture

| Layer | Location | Responsibility | Engine-free |
| --- | --- | --- | --- |
| Importing | `Importing/` | Dispatch of dropped files, VTF loading and cache (with concurrent saves), sprite sheet and LUT import, native progress indicator (`ImportProgress`) and its engine-free math (`ImportProgressMath`) | Progress math: yes, rest no |
| Content | `Content/` | Game file lookup: content provider interface, case-insensitive loose folders, VPK reader, `gameinfo.txt` search paths, search order, VMT include loading | Yes |
| Patches | `Patches/` | Harmony prefix that routes `.vtf`, `.vmt` and `.raw` files to the importer | No |
| Valve | `Valve/` | KV1 lexer and parser, conditions, patch materials, typed getters, vectors, transforms, animation proxy parsing | Yes |
| Materials | `Materials/` | Converter registry, shader names and aliases, `SourceMaterialConverter` base and converters (PBS, unlit, refract), settings groups (alpha, specular, PBS, unlit), unread parameter report, animation and scroll proxies | Rules yes, converters no |
| Textures | `Textures/` | Texture roles, pixel operations, atlas layout, texture factory with per-import cache | Partly |
| Utilities | `Utilities/` | Path resolving, reflection helpers, texture transform lookup, bitmap helpers | Partly |
| Tests | `Sledge2Resonite.Tests/` | 163 tests over the engine-free sources, no packages needed | n/a |

**Design principles**

1. Rules live in engine-free classes (`Vmt`, `AlphaUsage`, `SpecularSettings`, `PbsSettings`, `UnlitSettings`, `AtlasLayout`, `BgraPixelOps`) so they can be unit tested. Converters only apply the result to engine objects.
2. A converter decides, the importer follows. Each shader has one converter behind `IMaterialConverter`, registered by name in a registry with aliases and a fallback.
3. Textures are decoded by role, not by file. The same VTF is decoded differently as albedo, normal map or emission map, and is saved once per texture and role.
4. VMT values are read leniently, as Source does: padded vectors, stray characters and vendor typos are common in real content.

## 3. Conversion rules

### 3.1 Shader mapping

| Source shader | Resonite result | Status |
| --- | --- | --- |
| `vertexlitgeneric`, `sdk_vertexlitgeneric` | `PBS_Specular`, with phong and envmap rules | Done |
| `lightmappedgeneric` and aliases: `sdk_lightmappedgeneric`, `worldvertextransition`, `lightmappedreflective`, `lightmapped_4wayblend`, `bms_lightmapped_4wayblend` | `PBS_Specular`, envmap rules | Done, first layer only |
| `unlitgeneric`, `sdk_unlitgeneric`, `unlittwotexture`, `sprite`, `spritecard` | `UnlitMaterial` with blend, tint, culling, vertex colours, animation and scroll | Done, no second texture, no billboarding |
| `modulate`, `decalmodulate` | `UnlitMaterial`, multiply blend | Done, approximation (Source multiplies by 2) |
| `refract` | Transparent `PBS_Metallic` with two normal maps | Done, approximation |
| `patch` | Resolved in the VMT layer into its base shader | Done for loose files |
| `water`, `eyes`, `eyerefract`, `teeth`, `cable`, `splinerope`, sky shaders | None | Not started |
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
- `AnimatedTexture` and `MaterialModifyAnimated` proxies attach `AtlasInfo` (grid size and frame count), `UVAtlasAnimator` (drives the texture scale and offset) and `TimeIntDriver` (the frame counter, at `animatedTextureFrameRate`, default 30).
- All maps of a material share one scale and offset, so they share one grid. The grid of the main textures comes from `$basetexture` if it is animated, otherwise from the first animated texture; `$detail` and `$normalmap2` have their own group. Every map of a group is imported with that grid (`AtlasLayout.SourceFrame`): a VTF with more frames than the grid skips some evenly, one with fewer repeats some, and a single image fills every cell. A normal map with 90 frames under an albedo with 60 therefore stays in step instead of showing other frames.
- Maps made from other textures follow the same grid: emission, and the specular map made from the albedo alpha, from the normal map alpha (the `$phong` default for a bump mapped material) or from `$envmapmask`. Those two are built from both textures in the grid, and the alpha is copied as raw bytes, which is fast enough for atlases of tens of millions of pixels.
- `$phongboost` is multiplied into the specular color, which then stops at 1 per channel. A boost of 15 with an `$envmaptint` of 0.9 used to give a specular color of 13.5.
- `TextureScroll` proxies attach a `Panner2D` to the texture offset. An animation wins if both want the same field.
- Static `$basetexturetransform`, `$bumptransform` (main textures) and `$detailtexturetransform`, `$bumptransform2` (detail) become the material's texture scale and offset, with `offset = centre * (1 - scale) + translate`. The first transform set wins for the main group; a differing one is logged. Rotation is logged and ignored. With the setting `flipTransformVertical` (default on, because Resonite's V runs up) the vertical centre is mirrored and the vertical translate negated. A field that an animation or scroll drives is left alone: an animation owns scale and offset, a scroll only the offset.
- Both work on any material with `TextureScale` and `TextureOffset` fields, found by name. Checked against the real engine types: 28 of 67 concrete material types qualify, including the PBS family and `UnlitMaterial`. Others are skipped with a log line.

### 3.4 Content lookup

- Everything a material needs from disk is requested through `ContentManager.ForImportedFile(vmtPath)`: texture VTFs and `patch` includes. The game folder is the parent of the `materials` folder in the path of the imported VMT, as before; without one there is nothing to search.
- Requests use game-relative paths (`materials/models/foo.vtf`, built by `ContentPath`) and every provider matches ignoring case, so `Models/Foo` finds `models/foo.vtf` on a case-sensitive file system. A folder is listed once and remembered for the import.
- Search order: the dropped game folder, then the content `SearchPaths` of the nearest `gameinfo.txt` (in the game folder or up to five levels above), in file order. Keys count as content when one of their `+` parts is `game`, `mod` or `platform`. `|gameinfo_path|` is the gameinfo folder. `|all_source_engine_paths|` and relative paths start in the folder above the game, then in the folders beside it, then in the games of a Steam `common` folder next to it. `name.vpk` stands for `name_dir.vpk`, `dir/*` adds the folder and its archives, `dir/*.vpk` the archives. The first location that has a file wins, like in Source.
- `VpkArchive` reads version 1 and 2 packages with our own code (about 200 lines), so there is no library licence to check. The directory tree is read when the archive is opened, file data when it is asked for, from the directory file or the numbered data files (found ignoring case). Preload bytes are joined to the data. Checksums and signatures are not checked.
- Textures read this way are cached by path, so `a/foo` and `b/foo` are different textures. The saved texture cache uses the same key. Textures dropped on their own have no folder and are still found by file name.

### 3.5 Import progress and speed

- **Progress.** Every dropped file gets its own indicator in Resonite's own import progress display, spawned with `EntityHelper.SpawnProgressIndicator` (the one the native importers use, found by inspecting the engine) on a slot of its own, a non-persistent child of the slot that is created for the file, so it is not saved with the object. The indicator does not remove itself: its slot is destroyed 2 seconds after the import is done and 8 seconds after a failure (the reason stays readable). The indicator hands changes to the world thread itself, so converters report from the background thread. The range is 0 to 1. The file's bar is split into phases (`ImportPhases`: load 10 %, textures 70 %, maps 15 %, finish 5 %) and the detail line names the step and, for batches, the file (`Saving (2/3)`). Converters get an `IImportProgress` (engine-free, so the converter interface stays testable) and attach the indicator to the slot they create. Every failure to show progress is logged and ignored. A file that fails is reported as failed and the files after it are still imported.
- **Batch layout.** The files of one drop are laid out in one grid (`GridLayout`, engine-free, and `ImportGrid`): left to right, then top to bottom, the same distance between neighbours, centred on the spot in front of the user. Textures, materials and LUTs share it (materials used to be put in front of the user one by one, so a batch of VMTs stacked on one spot). The spot and the facing direction are taken once, when the first slot is placed, so the grid does not move when the user looks around during a long import. The settings are `textureRows` (items per row, 5 by default, 0 for a square grid) and `importGridSpacing` (meters between neighbours, 0.5 by default, scaled with the user's size). The spacing is the same for every item, so it has to be large enough for the biggest item of the batch.
- **Concurrent saves.** Converting a texture (decoding all frames, role processing) and saving it (encoding) is the slow part. `TextureFactory.StartSaveAsync` starts that as a task that is cached per texture, role and grid in `SledgeAssetCache`, so the PBS converter starts all its textures, including the emission map, at once and then waits for each result. Two requests for the same texture share one task.
- **Parallel pixel work.** Frames are decoded and copied into their atlas cells in parallel, and the pixel operations (`BgraPixelOps`) run in parallel chunks above 4 MB. Tests compare big arrays with the same operation done one pixel at a time.
- **Timing and format.** Every texture logs how long it took to convert and to save. The setting `textureSaveFormat` chooses the saved format: `webp` (the engine default, lossless, small files) or `png`. The default is unchanged because the encoder time could not be measured outside the game: compare the logged save times for both before changing it.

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
| 8 | Static texture transforms: engine-free `StaticTransformSettings` with tests, applied by all converters after animation and scroll | Done in code, 13 new tests, vertical direction needs an in-game check |
| 8b | Squareness-aware atlas layout: least waste first, compact shape, both directions within the limit | Done, in-game check of a long animation pending |
| 8c | Shared animation grid: every map of a material is imported with the grid of the material, specular maps from normal map or `$envmapmask` alpha become sprite sheets, phong boost clamped | Done, compiled against the engine, in-game check pending |
| 9 | Content manager: `Content/` with case-insensitive loose folders, VPK v1/v2 reader, `gameinfo.txt` search paths, VMT include loading; textures cached by path | Done. 15 new tests pass, loose files with mixed-case paths verified in game on Linux. VPK and gameinfo are unit tested only, real game folder still to try |
| 10 | Typed converters: PBS converter reads the VMT only through the typed getters (`PbsSettings`), shared `SourceMaterialConverter` base logs the parameters nothing consumed (`UnreadParameterReport`) after each conversion, shared `TextureProxies` end step | Done in code, 16 new tests written but not yet run (no .NET SDK in the authoring sandbox), engine compile check pending |
| 10b | Native import progress indicator per file, per file error handling, concurrent texture saves, parallel frame decoding and pixel operations, `textureSaveFormat` setting, timing log per texture | Done, compiled against the engine, 8 new tests, in game check pending (indicator position and look, speed) |
| 10c | Batch grid: one shared grid for textures, materials and LUTs with even spacing and a fixed origin, `importGridSpacing` setting, 9 new tests | Done, compiled against the engine, in game check pending (spacing against item sizes) |
| 7 | `MaterialModifyAnimated`, material-agnostic animator and scroll, emission and specular follow the atlas, unlit family, shader aliases | Delivered as a patch, needs an in-game test and a commit |

**Verification status**

- 163 unit tests pass: the 146 of stages 9 and 10 (all pass, the 16 of stage 10 included), 8 for progress and big pixel arrays and 9 for the batch grid.
- The whole mod compiles with no errors against the real `FrooxEngine.dll`, `Elements.*`, `Renderite.Shared` and `ResoniteModLoader`. This was done by rewriting the .NET 11 assembly references in copies to 8 and stubbing Harmony. A deliberately wrong call was caught, so the check is real.
- The calls made by name through reflection were checked against the engine: `AssetHelper.associatedExtensions`, its `ImportExtension` struct, `UniversalImporter.Import` and `ImportTask`, and the animation component members.
- The calls of the progress indicator (`EntityHelper.SpawnProgressIndicator`, `IProgressIndicator`, `LocalDB.SaveAssetAsync` with extension and quality) compile against the engine. The range (0 to 1) and the thread safety of the indicator come from reading the engine IL of `ProgressBarInterface`.
- Not verified: the Harmony API signatures (stubbed from memory of Harmony 2.x) and anything that needs the running engine.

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

### Stage 11: remaining shaders (M to L)

- **Sky:** six `UnlitGeneric` materials (`bk`, `rt`, `ft`, `lf`, `dn`, `up`) combined into a cubemap, with the face rotations fixed up. HDR skies use separate `_hdr` variants.
- **Water and refract:** evaluate Resonite's `RefractMaterial` and `FresnelMaterial`, which exist in the engine, instead of the transparent PBS approximation.
- **Eyes, eyerefract, teeth:** iris and basic textures only.
- **Cable and splinerope:** unlit conversion with the rope texture.

Decide the Resonite target material for each before building. The reflection dump of the engine types is the reference.

### Stage 12: texture formats (M)

HDR and floating point VTF formats, cubemap faces and volume textures. First check what `Sledge.Formats.Texture` decodes, since `GetBgra32Data` is 8 bit. Cubemaps are needed for stage 11 skyboxes, and for environment maps if they are ever supported.

### Stage 13: detail layer and blend modes (S to M)

Map `$detailblendmode` and `$detailblendfactor`. Either use Resonite's native detail slot where the material has one, or bake the detail into the albedo at import time. Baking changes how tiling behaves, so decide that first.

### Stage 14: proxy coverage (S to M)

Proxies that resolve to a constant (`Equals`, `Add`, `Multiply`, `selectfirstifnonzero`) can be folded into static values. Time-driven ones (`Sine`, `LinearRamp`) have no direct equivalent and should be logged as unsupported, not ignored silently.

### Stage 15: quality gates and release (S)

- Keep the verification build (assembly reference rewrite and Harmony stub) as a script in the repo. It cannot run in CI because it needs the game's assemblies.
- Add an in-game smoke test: a small set of sample VMTs and VTFs (the animated flare, an SSBump, an alpha-tested material, a refract material) with the expected result for each.
- Document supported shaders and limits in the README.
- Version 0.5.0 after stages 7 to 10.

### Stage 16: geometry-dependent shaders (L, only on demand)

Vertex blending (`WorldVertexTransition`, 4-way blend) and lightmaps need mesh data. This only makes sense together with BSP or MDL import.

### Suggested order

| Release | Stages | Theme |
| --- | --- | --- |
| 0.5.0 | 7, 8, 9, 10 | Correct and complete for the common shaders, real content paths |
| 0.6.0 | 11, 12 | Sky, water, HDR and cubemaps |
| 0.7.0 | 13, 14, 15 | Detail layers, proxies, polish |

## 6. Open questions

1. **Alpha colour profile.** `ColorProfile` has a third value, `sRGBAlpha`. Colour textures whose alpha is data (masks, translucency) may be more correct with it than with `sRGB`. Test in game before changing.
2. **Detail texture profile.** `$detail` is imported as sRGB because it is a colour layer in Resonite's material. SourceIO treats it as data because it blends in its own shader. Revisit with stage 13.
3. **Patch `replace` semantics.** `replace` currently only overwrites parameters the base already has, as Valve documents. SourceIO applies it to everything. Pick one deliberately.
4. **Engine animation helper.** `AtlasInfo` has an `AnimateTarget` method that builds the same driver setup. Using it would remove the reflection wiring, but its behaviour is unverified.
5. **Unknown shaders.** Fallback to the PBS conversion (current) or skip with a clear message. The fallback usually gives something usable, but can look wrong.
6. **Import hook.** The current workaround patches every `UniversalImporter` method that takes a file list, because Harmony cannot patch the runtime-async `ImportTask`. Revisit if Resonite exposes an official hook.
7. **Transform V direction.** `flipTransformVertical` defaults to on on the reasoning that Resonite's V runs up. Confirm in game, then drop the setting if one value is clearly right.
8. **Engine folders of a mod.** `|all_source_engine_paths|` is guessed from the folders around the game. A setting with extra content folders (for a game installed in another library) would be exact. Add it if the guess fails for real installs.
9. **Save format.** Lossless WebP (engine default) is probably the slowest step for big atlases. Compare the logged save times with `textureSaveFormat` set to `png`, then pick the default. A lossy format would be faster still but changes the pixels, which data maps (normals, masks) do not tolerate.

## 7. Known limitations

- Blend shaders import only the first layer.
- `unlittwotexture` ignores `$texture2`.
- Sprites are not billboarded, and `$ignorez` is not mapped.
- Modulate is approximated with the multiply blend mode.
- Static texture transform rotation is ignored, and the main textures share one transform (base wins over bump). The vertical direction of the translate is unconfirmed in game.
- Animation drives one scale and offset per material. Maps with a different frame count than the grid are resampled onto it, so they stay in step, but Source would cycle them with their own period. A static map under an animated one is repeated in every cell, which costs memory. When a specular map is taken from a smaller normal map alpha, the whole atlas is rescaled, so the mask bleeds a few pixels across frame borders.
- `$additive` is not mapped for lit shaders.
- Content lookup needs a `materials` folder in the path of the imported VMT to find the game folder. Engine folders that a mod's `gameinfo.txt` refers to are guessed from the folders around the game (section 3.4); a game installed somewhere else is not found.
- VPK checksums are not verified, and Respawn style or encrypted packages are not supported.
- A static `$detailtexturetransform` overwrites the detail scale that `$detailscale` set, because it is applied last. Source combines both.
- The batch grid has one spacing for all items. A very large item (a big texture quad) can overlap its neighbours, raise `importGridSpacing`.
- Textures of one VMT are read from the content sequentially, only their conversion and saving run in parallel. The VPK reader and the content manager were not checked for concurrent use.
- Only 8 bit textures are decoded, so HDR VTFs lose range (stage 12).

## 8. Testing approach

- **Unit tests** (163) cover everything engine-free: parsing, static texture transforms, content lookup (loose folders, VPK files built by a test writer, gameinfo, search order), conditions, patches, vectors, transforms, roles, pixel operations, atlas layout, alpha and specular rules, PBS settings, the unread parameter report, the converter base, unlit rules, the shader name table, the progress phases, big pixel arrays and the batch grid. They run with `dotnet run` in the test project and need no packages.
- **Compile check against the real engine** catches wrong engine calls. Reflection-based calls are checked separately against the assemblies.
- **In-game checks** remain manual, which is why stage 15 adds a sample set with expected results.
- New rules should be added as engine-free classes with tests first, then wired into a converter.

## 9. References

- SourceIO (MIT), the Blender add-on used as a behavioural reference for VMT parsing, conditions, patch materials and shader handling. Its notice is in `THIRD_PARTY_NOTICES.md`.
- sledge-formats (MIT), C# parsers and formats for Half-Life 1 and related engines. https://github.com/LogicAndTrick/sledge-formats/
- Valve Developer Community: shader parameter lists and proxy documentation.
- Resonite engine types inspected from the supplied assemblies: `UnlitMaterial`, `PBS_Specular`, `AtlasInfo`, `UVAtlasAnimator`, `TimeIntDriver`, `Panner2D`, `AssetHelper`, `UniversalImporter`.
