# Changelog

## 0.6.0 (6 December 2026)

Includes everything planned for 0.5.0, which was not released on its own.

### Added
- Sky: six `.vmt` files of a sky become one cubemap with a skybox and a preview sphere (HDR when the faces have HDR textures, otherwise 8 bit or half float). Settings for brightness, face rotation, HDR use.
- Materials: water, eyes, teeth, cable and spline rope, refract, unlit and sprite shaders, animated textures (frames or sprite sheet), static texture transforms, `tintSpecular`.
- Content lookup: textures are found through the `gameinfo.txt` search paths (loose folders and `.vpk` archives), also from a folder below the dropped one, from the setting `contentSearchPaths`, and as a last resort in the Source games of all Steam libraries (`searchSteamLibraries`, `steamPath`).
- Textures: HDR `.vtf` files (half float, 16 bit, 32 bit float, compressed HDR) keep their range; cubemap `.vtf` files become cubemap assets; volume `.vtf` files become 3D textures.
- Batch imports are laid out in a grid from the bottom left upwards. Each cell is as big as its item (`importGridSpacing` is the smallest distance).
- An engine independent reader for DMX particle files (not used by the importer yet).
- `sample-set/formats` and checklist section E in the smoke test.

### Changed
- `$nocull` keeps the single sided PBS material. The double sided material has render issues, `doubleSidedMaterials` switches it on.
- A texture that cannot be found is an info line, not an error with a stack trace.
- The CS1591 warnings (missing XML comments) of the `sledge-formats` projects are muted by a `Directory.Build.targets` at the repo root, the submodule itself is untouched.
- `VmtRegexTesting` is no longer part of the solution, so `dotnet build` works in the solution folder.

### Fixed
- A specular map made from the albedo alpha threw `Length of data doesn't match` (the mipmap flag was set for a base level only bitmap).
- A static detail transform overwrote `$detailscale`.

### Known issues
- Textures used by a material are still decoded to 8 bit.
- The orientation of imported cubemap files and of the bottom sky face is not confirmed in game.
