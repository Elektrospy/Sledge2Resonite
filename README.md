# Sledge2Resonite

**Version:** 0.6.0

A [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader) mod for [Resonite](https://resonite.com/) 
Enables users to import their own Source engine 1 assets (textures, materials and skies) by dropping them into the world.

Source 1 materials are converted to the closest fitting Resonite material. Geometry (`.bsp`, `.mdl`) is not imported.

## Self compile
1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader).
2. Clone this Repository (Don't forget the submodules!)
3. Build the Sledge2Resonite solution (`Sledge2Resonite/Sledge2Resonite.sln`). It builds the `sledge-formats` projects it needs.
   The project looks for Resonite in the default Steam folders, set `ResonitePath` to use another one.
   In VS Code, `Ctrl+Shift+B` runs the default task, a **Release** build (`dotnet build -c Release`); the tasks `build (debug)` and
   `build (release, no copy)` are in the same menu. From a terminal, pass `-c Release` yourself, a plain `dotnet build` is Debug.
4. Place Sledge2Resonite.dll under "rml_mods", and Sledge.Formats.dll and Sledge.Formats.Texture.dll under "rml_mods/Sledge2Resonite".
  This folder should be at `C:\Program Files (x86)\Steam\steamapps\common\Resonite\rml_mods` for a default install. 
  You can create it if it's missing, or if you launch the game once with ResoniteModLoader.
  (The build copies them there when it finds the game.)
5. Start the game!

### Tests and checks
* `dotnet run` inside `Sledge2Resonite/Sledge2Resonite.Tests` runs the unit tests of everything that does not need the engine. No Resonite install and no packages needed.
* `tools/engine-check/run.sh <folder with the Resonite dlls>` compiles the mod against the real game assemblies to catch wrong engine calls. It needs the game's dlls, so it only runs on a machine that has them.
* `tools/smoke-test/` has a generated sample set and a checklist of expected in-game results.
* `AGENTS.md` and the design document (`Sledge2Resonite_Design_Document_Source_1_Material_and_Texture_Conversion.md`) describe the architecture, the conversion rules and the roadmap.

## Install prebuild
1. Install [ResoniteModLoader](https://github.com/resonite-modding-group/ResoniteModLoader).
2. Get prebuild *.dlls from release page
3. Place Sledge2Resonite.dll under "rml_mods", and Sledge.Formats.dll and Sledge.Formats.Texture.dll under "rml_mods/Sledge2Resonite". 
  This folder should be at `C:\Program Files (x86)\Steam\steamapps\common\Resonite\rml_mods` for a default install. 
  You can create it if it's missing, or if you launch the game once with ResoniteModLoader.
4. Start the game!

## Usage
Drag and drop the file you want to import onto the Resonite window.
The mod will try to do an in place conversion and spawn the result in front of you.
Several files dropped together are laid out in a grid, each with its own progress indicator.

Materials find their textures in the game folder they were dropped from: the folder above the `materials` folder of the `.vmt`,
then the search paths of its `gameinfo.txt` (loose folders and `.vpk` archives). The `gameinfo.txt` is looked for above that folder, or directly below it. File names are matched ignoring case.
Textures that are still missing are looked for in the installed Steam games (setting `searchSteamLibraries`). For anything else, add the folders or `.vpk` files that hold the textures to the setting `contentSearchPaths`.

To import a skybox, drop all six material files of the sky together (for example `sky_day01_01bk.vmt`, `dn`, `ft`, `lf`, `rt`, `up`).
They become one cubemap with a skybox component and a preview sphere. The skybox is not activated automatically (see the settings).

## Supported files
1. *.vtf - Valve Texture Format
  https://developer.valvesoftware.com/wiki/Valve_Texture_Format
  * A normal texture becomes a quad. HDR textures (half float, 16 bit, 32 bit float, and compressed HDR when the file name ends in `hdr`) keep their range as half float textures
  * A cubemap (6 faces, such as `c0_0_0.hdr.vtf`) becomes a cubemap asset with a preview sphere
  * A volume texture (several depth slices) becomes a 3D texture on a grabbable slot
2. *.vmt - Valve Material Type
  https://developer.valvesoftware.com/wiki/Material
3. *.raw - color correction LUT's
  https://developer.valvesoftware.com/wiki/Color_Correction

## Supported shaders
| Source shader | Becomes | Notes |
| --- | --- | --- |
| `VertexLitGeneric`, `LightmappedGeneric` and variants (`SDK_*`, `WorldVertexTransition`, `LightmappedReflective`, 4-way blends) | PBS Specular | Phong and envmap rules, detail, normal, specular and emission maps. Blend shaders import the first layer only. |
| `UnlitGeneric`, `UnlitTwoTexture`, `Sprite`, `SpriteCard`, `Sky` | Unlit material | Blend modes, tint, double sided, vertex colors. No second texture, no billboarding. |
| `Modulate`, `DecalModulate` | Unlit material, multiply | Approximation |
| `Refract` | Transparent PBS Metallic | Approximation, two normal maps |
| `Water` | Transparent PBS Metallic | Normal map (animated ones work), `$fogcolor` as tint, `$basetexture` for cheap water. No refraction or depth fade |
| `Eyes`, `EyeRefract` | PBS Specular with the iris texture, the cornea texture as normal map | No refraction or projection |
| `Teeth`, `Cable`, `SplineRope` | PBS Specular (rope keeps its normal map) | No rope geometry |
| Six sky files | Cubemap with skybox | Needs all six `.vmt` files in one drop, see Usage |
| `Patch` | Resolved into its base shader | |
| Anything else | PBS Specular, with what it has in common | A log line says the shader is unknown |

Animated textures (`AnimatedTexture`, `MaterialModifyAnimated`) are played either as one texture per frame swapped by a multiplexer (surfaces such as water and lit materials, which tile) or as a sprite sheet with an animator (unlit sprites and particles), see `animatedTextureMode`, `TextureScroll` a panner, and static
texture transforms a texture scale and offset. After each material the log lists the parameters nothing used.

## Settings
Settings with a fixed set of choices (`textureSaveFormat`, `animatedTextureMode`) are enums, so a settings UI that supports them shows a drop down instead of a text field. Older config files with the lower case text values still load.
* tintSpecular
  * Applies the $color values as tint directly to the specular texture rgb pixels
* textureRows
  * Defines the number of imported items per row of the grid of a batch import (0 for a square grid)
* searchSteamLibraries (default on): when a texture is not found next to the dropped material, the Source games installed through Steam are searched, in all libraries of `libraryfolders.vdf`. Games named like the dropped folder ("Black Mesa") are tried first
* steamPath: a Steam folder or library folder to include, for a Steam installed in an unusual place
* contentSearchPaths: extra folders and `.vpk` files to search for textures, separated by `;`, for exported materials with no game folder around them (a folder also adds the archives in it)
* doubleSidedMaterials (default off)
  * Alpha clipped `$nocull` materials always use the engine's dual sided PBS material. This setting gives it to every `$nocull` material (not checked for the others; not used for materials with detail or height maps)
* logKeepDays (default 7)
  * How many previous daily log files are kept in `Sledge2Resonite_logs` (0 keeps only today, negative never deletes)
* importGridSpacing
  * Distance in meters between the items of that grid. Raise it if big items overlap
* pcfSystemLimit (default 30)
  * The most particle effects imported from one `.pcf` file, 0 imports all of them. A game's file can hold hundreds
* pcfImportDialog (default true)
  * A `.pcf` file with several effects opens a dialog to choose which ones to import; `pcfSystemLimit` then only says how many start ticked.
* pcfNameFilter (default empty)
  * Import only the particle systems whose name contains one of these words, separated by commas (for example `impact_concrete, flashlight`). A system that is a child of another is imported on its own when its name matches. Empty imports every effect (the systems that no other system has as a child)
* Generate frame atlas
  * Checks if a *.vtf file contains multiple frames and tries to generate a single sprite sheet
  * If disabled, only the first frame will be imported
* SSBump auto convert
  * Checks the image flags for "SSBump" and applies a conversion (see "Borrowed Code")
* Invert normal map G
  * Flips the green channel of normal maps (DirectX to OpenGL convention)
* Import lUT as linear
  * import luts using the linear color profile
* flipTransformVertical
  * Mirrors the vertical centre and translate of static texture transforms, because Resonite's V runs up (not confirmed in game yet)
* textureSaveFormat
  * Drop down: `Webp` (lossless, small files, slower) or `Png`
* animatedTextureMode
  * Drop down. `Auto` (default): surfaces (lit materials, water, refract) play their frames as separate textures, which tile correctly; unlit sprites use a sprite sheet. `Atlas`: always a sprite sheet (cheaper, but a tiling surface shows neighbouring frames and empty cells). `Frames`: always separate textures
* skyUpQuarterTurns, skyDownQuarterTurns
  * Clockwise quarter turns of the top and bottom image of an imported sky. The defaults are not confirmed in game, change them if a sky looks wrong
* skyLdrAs8Bit
  * Stores a sky made from 8 bit textures as an 8 bit sRGB cubemap (default), instead of half floats. Turn it off if a sky looks wrong
* skyPreferHdr
  * Builds a sky from its HDR textures (floating point cubemap) when all six faces have one. Otherwise, or when off, the 8 bit textures are used
* skyBrightness
  * Multiplies the brightness of every imported sky (1 = as imported, above 1 is overdriven and shows as bloom). 8 bit skies are already shown at twice their texture so they match HDR skies, use 0.5 to undo that
* activateImportedSky
  * Makes an imported sky the skybox of the world right away

## Notes
* Materials
  * Alpha clipped `$nocull` materials are double sided, other `$nocull` materials stay single sided because the engine's dual sided PBS materials had render issues; the setting `doubleSidedMaterials` switches them on (not for materials with detail or height maps)
  * Each shader has its own conversion (see the table above), unknown shaders fall back to the PBS Specular one
* Textures
  * Image flags inside the header are partially ignored
    * We encountered a lot of texture files, with "broken" flags (e.g. albedo textures been flagged as normal map)
  * Textures that a material uses are still read as 8 bit, so an HDR texture used by a material loses range (single `.vtf` drops and skies keep it)
  * The orientation of the faces of an imported cubemap `.vtf` is not confirmed in game
	
## Known issues
* Not all material settings are been utilized
* 2 and 4 way blend materials (e.g. terrain) will only import the first layer textures
  * color splat material conversion is not implemented at this stage
  * The color mask needs to be extracted and rebuild from the vertex colors of the displacement surfaces
* Animated textures are sprite sheets, which only look right where the UVs stay inside 0 to 1 (a single quad, a sprite). On a large surface that tiles the texture (water on a big plane) the neighbouring frames and the empty cells of the sheet show next to each other. Offset-only scrolling is not affected
* Water is a tinted, transparent surface with its normal map: no refraction, reflection tint or depth fade
* Eyes (cornea, refraction) and ropes (spline geometry) need mesh data and wait for model import
* Particle systems (`.pcf`): dropping or pasting a file builds its effects from the engine's particle system components, side by side in one slot, with the materials the effects use. **This has never run in the game yet**, so treat it as a first try and send the log (`Sledge2Resonite_logs`) when something is off. Effects use what a file says on its own: colours, sizes and paths that the game feeds in at run time (control points) are not imported, nor are collisions, forces, noise, models or the start delay of child effects. Every approximation is written to the log, one line per effect
* Detail maps use Resonite's native detail slot only (no baking, so textures stay shared). `$detailblendmode` 0 works, 7 is approximated, every other mode leaves the detail out; `$detailblendfactor` below 1 and `$detailtint` are not applied. Each case is logged
* Proxies: animated textures and scrolling work; `Equals`, `Add`, `Subtract`, `Multiply`, `Divide`, `Abs`, `Clamp`, `LessOrEqual` and `SelectFirstIfNonZero` are calculated once and used as fixed values. Proxies that change over time (`Sine`, `LinearRamp`, noise) or depend on the game cannot be imported: the material keeps its own value and the log names the proxy. Other proxies are logged as not supported
* In-game checks still open: cubemap and volume `.vtf` files, the rotation of the bottom sky face, and a retest of cutout materials, the specular tint and the batch grid
* Sky face orientation is confirmed for the sides and the top; the rotation of the bottom face is not (see the settings)
* With separate frame textures, maps made from other textures (emission, specular from an alpha channel) show the first frame only. Use `animatedTextureMode` = `Atlas` for such a material
* Specular color tints look weird
  * This is a Resonite specific issue, since the tint doesn't only affect the reflective parts.
  * Instead the rgb part of the specular is applied like a detail texture and will just be overlaid on top the albedo

### Contributors
Thanks go to these wonderful people
<!-- prettier-ignore-start -->
<!-- markdownlint-disable -->
<table>
	<tbody>
		<tr>
			<td align="center"><a href="https://github.com/dfgHiatus"><img src="https://avatars.githubusercontent.com/u/51272212?v=4?s=100" width="100px;" alt="dfgHiatus"/><br /><sub><b>dfgHiatus</b></sub></a><br/></td>
			<td align="center"><a href="https://github.com/ukilop"><img src="https://avatars.githubusercontent.com/u/1341270?v=v?s=100" width="100px;" alt="ukilop"/><br /><sub><b>ukilop</b></sub></a><br/></td>
			<td align="center"><a href="https://github.com/marsmaantje"><img src="https://avatars.githubusercontent.com/u/60362806?v=4?s=100" width="100px;" alt="marsmaantje"/><br /><sub><b>marsmaantje</b></sub></a><br/></td>
		</tr>
	</tbody>
</table>
<!-- markdownlint-restore -->
<!-- prettier-ignore-end -->

### Borrowed Code
* ssbumpToNormal-Win
	* SSBumpmap to NormalMap conversion
	* https://github.com/rob5300/ssbumpToNormal-Win
* SourceIO
	* Behavioural reference for VMT parsing, see `Sledge2Resonite/THIRD_PARTY_NOTICES.md`