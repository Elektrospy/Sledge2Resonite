# Texture mapping

How Source 1 textures (`.vtf`, `.raw`) become Resonite assets. Describes the code as of mod version 0.6.0.
See also [material-mapping.md](material-mapping.md) and [particle-mapping.md](particle-mapping.md).

## What a dropped file becomes

| File | Result |
| --- | --- |
| `.vtf`, one image | Grabbable quad with a `StaticTexture2D` |
| `.vtf`, several frames | Quad showing the whole sprite sheet, not animated (setting `Generate frame atlas`, on by default) |
| `.vtf`, cubemap (6 or more faces) | `StaticCubemap` with a preview sphere |
| `.vtf`, volume (more than one slice) | `StaticTexture3D` on a grabbable slot, with nothing to look at |
| `.raw` colour correction LUT | 32×32×32 `StaticTexture3D`, a `LUT_Material` and a material orb |

## Texture roles

Every converted texture gets a role. The role sets the colour profile and the pixel processing.

| Role | Used for | Profile | Processing |
| --- | --- | --- | --- |
| Albedo | `$basetexture`, `$iris`, `$refracttinttexture`, most dropped textures | sRGB | none |
| Detail | `$detail` | sRGB | none |
| Normal | `$normalmap`, `$bumpmap`, `$normalmap2`, `$corneatexture` | Linear | green channel inverted |
| SsBump | Normal maps detected as SSBump | Linear | converted to a normal map, then green inverted |
| Height | `$heightmap` | Linear | none |
| SpecularFromAlbedo | Specular map built from the base texture | Linear | colour converted sRGB → linear, alpha kept |
| Emission | `$selfillum` glow map | sRGB | colour multiplied by alpha (blended over black) |
| Mask | Alpha or brightness donor for a specular map | Linear | none |

- **Green inversion:** Source normal maps point green down, Resonite's point up. Setting `Invert normal map G ` (the name ends with a space).
- **SSBump detection in a material:** `$ssbump 1`, or the VTF has the SSBump flag and `_ssbump` or `_bump` in its name. Setting `SSBump auto convert`; when off, the texture is treated as a plain normal map.
- **Dropped on its own:** SSBump as above (flag and name). Normal map if the VTF has the normal flag and `_normal` or `_bump` in its name. Everything else is albedo.

## Pixel formats and sampling

- Only the full resolution image is used. The mipmaps stored in the VTF are not.
- Textures are saved as lossless WebP, or PNG (setting `textureSaveFormat`).
- A converted texture is cached by path and role for one import, so shared textures are converted once.

| VTF flag | Filter mode |
| --- | --- |
| Point sample | Point |
| Trilinear | Trilinear |
| neither | Anisotropic, level 8 |

## HDR textures

| VTF format | Read as |
| --- | --- |
| `RGBA16161616F` | four half floats |
| `RGBA16161616` | 16 bit integers, 0–65535 → 0–1 |
| `R32F` | one float, grey |
| `RGB323232F`, `RGBA32323232F` | floats |
| `BGRA8888` with a name ending in `hdr` | compressed HDR: colour × alpha × 16 |

Dropped textures, cubemaps and volume textures stay HDR (linear half floats). A dropped HDR texture uses its first frame only.
**Textures used by a material are decoded to 8 bit.**

## Sprite sheets (several frames)

- Frames are laid out left to right, then top to bottom. Frame 0 is top left.
- The grid is chosen to waste few cells and stay close to square, within 8192 pixels if possible.
- All animated maps of a material share one grid. A map with another frame count is resampled onto it.

How materials play frames is described in [material-mapping.md](material-mapping.md#animation-scrolling-and-transforms).

## Cubemap and volume textures

- **Cubemap:** faces up to 4096 pixels. VTF face order is right, left, back, front, up, down; they go to Resonite's −X, +X, −Z, +Z, +Y, −Y. The face orientation of cubemap `.vtf` files is not confirmed in game.
- **Volume:** all slices are stacked into one 3D texture.

## Colour correction LUTs (`.raw`)

The file must be exactly 98,304 bytes (32×32×32 RGB). The bytes are used unchanged as an `RGB24` volume.
Setting `Import lUT as linear ` (on by default, the name ends with a space) picks the colour profile and `UseSRGB`.

## Where material textures are looked up

This needs a `materials` folder in the path of the dropped file. The first hit wins:

1. The game folder that contains that `materials` folder.
2. The search paths of `gameinfo.txt` (folders and `.vpk` archives), found in that folder, up to five folders above it, or directly below it.
3. The setting `contentSearchPaths`.
4. Source games in the Steam libraries (settings `searchSteamLibraries`, `steamPath`).

A `.vtf` dropped together with the material is also found by its file name. A missing texture is logged, and the material is imported without it.
