# Changelog

## Unreleased

### Added
- Sprite trails and ropes: trails with the file's trail length, ribbons, no extra sprites. Not yet seen in game.
- Every particle emitter has its own slot.
- Import dialog for `.pcf` files with more than one effect (setting `pcfImportDialog`). Compiled, not yet run in game.
- Particle effects: `.pcf` files are a registered import extension; `ParticleImporter` imports the dropped file with the new settings `pcfSystemLimit` (default 30) and `pcfNameFilter` (empty imports every effect). The DMX reader (`DmxReader`, `DmxEncoding`), the PCF view (`PcfFile`, `PcfSystem`, `PcfFunction`), the plan (`ParticlePlan`) and a statistics/dump tool are in place; checked against three real Black Mesa `.pcf` files (DMX encoding 2). In game, the look of the effects is not verified yet.
- Mapping documentation (`doc/material-mapping.md`, `doc/particle-mapping.md`, `doc/texture-mapping.md`).

### Fixed
- Sprite trails were twice too wide: Source draws them one radius wide, and no wider than they are long (also with gravity, approximately).
- Particle materials use the particle colour; a texture without alpha is added, not alpha blended.
- A rope on a path has two emitters instead of one per particle.
- Particle materials are no longer opaque.
- Rope textures run along the ribbon.
- Path particles start in order, with one ribbon per pass, instead of at random places on the line.
- Sprite trails are no wider than twice their length, and the radius from "Remap Initial Distance to Control Point to Scalar" is used.
- `antlion_goop3` keeps its 9x9 grid: a few small still sprites take the cell they lie in.
- Particle systems no longer keep an unused material and duplicate initializers.
- Ropes on a control point path get a line of start positions instead of one point.
- The libraries go to `rml_mods/Sledge2Resonite/`; the mod loads them from there.
- Sprite sheets with uneven frames are repacked into equal cells instead of showing the whole texture.
- The `.pcf` import dialog faces the user and has a scroll bar.
- The handle of that scroll bar no longer sits above the window.
- Particle sprite sheets whose cells do not fill the texture (`fireball_bw`: 200 px cells in 1024 px) are played; the particle material is scaled to the grid. Not yet seen in game.
- Particles were invisible or very hard to see because their size was set on the X axis only. It is now set on all three axes.
- A particle effect no longer fails with `ArgumentOutOfRangeException` when the frames of its sprite sheet do not fit a grid. The sheet is left out.
- `Sledge.Formats.dll` and `Sledge.Formats.Texture.dll` are copied to `rml_libs` instead of `rml_mods`.
- A sky without usable HDR textures is built from its 8 bit textures again; it came out blank.
- A particle sprite sheet animation that runs once no longer plays into the unused cells of its sheet. A looping one still does, and the log says so.
- Particle sprite sheets play: the sheet is read from the VTF (or built from its frames) and a `TextureSheetAnimator` is set up. All particle modules are now added to the particle style, so that they take part in the simulation.
- Particle alpha set by `Remap Noise to Scalar` is converted, so effects such as blood drips are no longer almost invisible.
- Importing a particle file (`.pcf`) no longer spawns material orbs. The materials the effects use are still converted and kept under the `Materials` slot of the import.

### Added
- Detail blend modes (stage 13): `$detailblendmode`, `$detailblendfactor` and `$detailtint` are read (`DetailBlend`). The native detail slot is used for modes 0 and 7 (7 approximated); other modes leave the detail out, logged and without loading the texture. Materials whose detail was left out can be double sided. 12 tests, smoke rows F1 to F3 and three sample materials.
- Proxy coverage (stage 14): constant proxies (`Equals`, `Add`, `Subtract`, `Multiply`, `Divide`, `Abs`, `Clamp`, `LessOrEqual`, `SelectFirstIfNonZero`) are folded into parameters before conversion; `Sine`, `LinearRamp`, noise, game driven and unknown proxies are logged instead of ignored silently. 17 tests, smoke rows F4 and F5.

### Changed
- Alpha clipped `$nocull` materials use the double sided PBS specular material (reported fine in game); other `$nocull` materials still need `doubleSidedMaterials`.
- Documentation (7 December 2026): test counts (364 pass), the smoke test checklist (reopened rows A3, A13, B3, C3, D1; new sections F and G), the design document (section 4a lists the work left to completion) and the README settings (`doubleSidedMaterials`, `logKeepDays`).

## 0.6.0 (6 December 2026)

Includes everything planned for 0.5.0, which was not released on its own.

### Added
- Sky: six `.vmt` files of a sky become one cubemap with a skybox and a preview sphere (HDR when the faces have HDR textures, otherwise 8 bit or half float). Settings for brightness, face rotation, HDR use. Faces without a texture use their `$color`, and 8 bit skies are brightened to match HDR ones.
- Material conversion rebuilt around a parsing layer in the style of SourceIO (VMT parsing, `$`-conditions, patch includes), typed per-shader converters with a registry, and a report of the parameters nothing used. Texture roles decide the colour profile and the pixel conversion (sRGB to linear, normal maps, SSBump).
- Phong and envmap specular rules, with the alpha channel rules for specular masks.
- Materials: water, eyes, teeth, cable and spline rope, refract, unlit and sprite shaders, animated textures (frames or sprite sheet), static texture transforms, `tintSpecular`.
- Animated textures play as one texture per frame or as a sprite sheet. The sheet layout wastes as few cells as possible and stays squarish (after feedback from @marsmaantje), and works for any material, not only unlit ones.
- Content lookup: textures are found through the `gameinfo.txt` search paths (loose folders and `.vpk` archives), also from a folder below the dropped one, from the setting `contentSearchPaths`, and as a last resort in the Source games of all Steam libraries (`searchSteamLibraries`, `steamPath`).
- Textures: HDR `.vtf` files (half float, 16 bit, 32 bit float, compressed HDR) keep their range; cubemap `.vtf` files become cubemap assets; volume `.vtf` files become 3D textures.
- Progress indicator for every import, and texture saving was optimised.
- Settings with a fixed set of choices (`textureSaveFormat`, `animatedTextureMode`) are enums and show as a drop down.
- In-game smoke test: a generated sample set (`tools/smoke-test/`) with a checklist of the expected result of each item; `v02_volume_lut_changed.vtf` was added for the volume texture check.
- Batch imports are laid out in a grid from the bottom left upwards. Each cell is as big as its item (`importGridSpacing` is the smallest distance).
- An engine independent reader for DMX particle files (not used by the importer yet).
- `sample-set/formats` and checklist section E in the smoke test.
- Log: one file a day (`Sledge2Resonite-yyyy-MM-dd.log` in the folder `Sledge2Resonite_logs` next to the mod DLL), every line starts with the date, and the setting `logKeepDays` (default 7) says how many previous days are kept; older files, and the daily files and the old single `Sledge2Resonite.log` that earlier versions left next to the DLL, are deleted when the mod starts and when the day changes. 0 keeps only today, a negative number never deletes.
- Sky: an HDR sky that is much darker than its 8 bit version is brightened to the same level (the log line says the factor).

### Changed
- The mod and assembly version are 0.6.0. The VS Code launch and settings files use `workspaceFolder` paths, the build tasks and the engine check script were reworked (tasks for debug, release and release without copying).
- Logging writes to a file next to the mod DLL as well as to the mod loader log.
- `$nocull` keeps the single sided PBS material. The double sided material has render issues, `doubleSidedMaterials` switches it on.
- A texture that cannot be found is an info line, not an error with a stack trace.
- The CS1591 warnings (missing XML comments) of the `sledge-formats` projects are muted by a `Directory.Build.targets` at the repo root, the submodule itself is untouched.
- `VmtRegexTesting` is no longer part of the solution, so `dotnet build` works in the solution folder.

### Fixed
- Importing `.vtf` and `.vmt` files failed under the .NET 11 runtime-async `ImportTask`.
- A specular map made from the albedo alpha threw `Length of data doesn't match` (the mipmap flag was set for a base level only bitmap).
- A static detail transform overwrote `$detailscale`.

### Known issues
- Textures used by a material are still decoded to 8 bit.
- Detail factor and tint are not applied (the detail slot has neither). Time driven proxies cannot be imported and are only logged.
- Not yet checked in game: cubemap and volume `.vtf` files, the bottom sky face rotation, the round 2 fixes of 5 December.

## 0.4.0 (28 November 2026)

First version for the .NET 11 build of Resonite (tag `v0.4.0`, made on 4 December 2026).

### Changed
- Updated to .NET 11 and to the newest master of `sledge-formats`.
- The importer was split into focused classes, and the Harmony `PatchAll` warning was fixed.
- The description of the attribute `$specmap_mode` was added. A change to the colour profile and mipmap generation of 25 August 2025 was undone the next day, because it stopped materials from being created at all.

## 0.3.1 (23 August 2025)

### Changed
- The order of texture and material processing was changed, to stop assets from stalling in the background.

## 0.3.0 (21 August 2025)

Rebuild for the Resonite "splittening" release.

### Changed
- All assembly references point to the new paths.
- Sledge format library updated to the newest version.
- Processing steps were split into several methods, and a copy script for the Sledge library DLLs was added. (A change that exposed the VTF mipmap count was reverted.)

## 0.1.2 (19 October 2024)

### Fixed
- LUT import.
- The "invert normal map green" option.

### Added
- Option to import LUTs as sRGB or linear.

## Earlier history (2023 to 2024)

Commits before `v0.1.2` have no version tags except `2023-12-09`, `2024-01-01_hotfix` and `2024-05-28_Recompile`, so they are listed by date.

### 1 January 2024 (`2024-01-01_hotfix`, recompile of 28 May 2024)
- Hotfix for normal map textures imported through `.vmt` files, and README updates.

### December 2023 (`2023-12-09`)
- Fixes for breaking changes of a Resonite update, and automatic building of the dependencies.

### October 2023
- Initial port from NeosVR to Resonite, README updated for Resonite.

### February to June 2023 (as a NeosVR mod, "Sledge2NeosVR")
- Initial commit and reading of `.vtf` files with Sledge formats (February 2023).
- `.vtf` textures are imported and spawned in front of the user, with basic flag parsing. Normal maps get their green channel flipped (DirectX to OpenGL).
- A VMT preprocessor for faulty `.vmt` files and generic material parsers (by dfgHiatus), then material property parsing with a specular parser, tint colours and float parsing.
- Emission textures, the color channel order of the specular map, and a regex whitespace replacer.
- Reworked LUT importer (March 2023).
- SSBump to normal map conversion (March 2023).
- A basic sprite sheet generator for multi-frame textures (April 2023).
- Height map attribute and material assignment (June 2023); the invert-green option for normal maps was fixed.
- A left over loading indicator slot was removed.
