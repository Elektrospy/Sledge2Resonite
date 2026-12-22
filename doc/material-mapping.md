# Material mapping

How a Source 1 material (`.vmt`) becomes a Resonite material. Describes the code as of mod version 0.6.0.
See also [texture-mapping.md](texture-mapping.md) and [particle-mapping.md](particle-mapping.md).

## Before conversion

1. The VMT is parsed. `patch` materials load their `include` (up to 8 levels), then apply `insert` (add or overwrite) and `replace` (overwrite existing only).
2. Conditions (`$condition?$key` and blocks such as `>=dx90 { }`) are resolved as for a Windows PC with DirectX 9.
3. Constant proxies are folded into parameters: `Equals`, `Add`, `Subtract`, `Multiply`, `Divide`, `Abs`, `Clamp`, `LessOrEqual`, `SelectFirstIfNonZero`. Time driven, game driven and unknown proxies are logged, and the value in the material is used.
4. Parameters that nothing read are logged after the conversion.

## Shader → material

| Source shader | Resonite material |
| --- | --- |
| `VertexLitGeneric`, `sdk_vertexlitgeneric`, `teeth`, `cable`, `splinerope` | `PBS_Specular` (with phong rules) |
| `LightmappedGeneric`, `sdk_lightmappedgeneric`, `WorldVertexTransition`, `lightmappedreflective`, `lightmapped_4wayblend`, `bms_lightmapped_4wayblend` | `PBS_Specular` |
| `eyes`, `eyerefract` | `PBS_Specular` (with phong rules) |
| `UnlitGeneric`, `sdk_unlitgeneric`, `unlittwotexture`, `sprite`, `spritecard`, a single `sky` face | `UnlitMaterial` |
| `Modulate`, `DecalModulate` | `UnlitMaterial`, multiply blend |
| `Refract` | `PBS_Metallic` |
| `Water` | `PBS_Metallic` |
| anything else | as `VertexLitGeneric`, with a log line |

A dropped `.vmt` creates a material orb. Materials of a particle import do not.

## Lit materials (`PBS_Specular`)

### Textures

| VMT parameter | Material slot | Note |
| --- | --- | --- |
| `$basetexture` | Albedo | |
| `$bumpmap`, `$normalmap` | Normal map | if both exist, the later one in the file wins |
| `$detail` | Detail albedo | only some blend modes, see below |
| `$normalmap2` | Detail normal map | |
| `$heightmap` | Height map | |

### Values

| VMT parameter | Material value |
| --- | --- |
| `$color` | Albedo colour |
| `$detailscale` | Detail texture scale (unset: engine default) |
| `$pomscale` | Height scale |
| `$alphatest` | Blend mode cutout |
| `$alphatestreference` | Alpha cutoff |
| `$translucent` | Blend mode alpha (wins over `$alphatest`) |
| `$envmaptint` | Specular colour |
| `$phongtint` (with `$phong`) | Specular colour, replaces `$envmaptint` |
| `$phongboost` (with `$phong`) | Multiplies the specular colour, capped at 1 |
| `$selfillumtint` | Emissive colour (unset: white) |
| `$nocull` | See "Double sided" |

Colours in `[ ]` are read as 0–1, colours in `{ }` as 0–255.

### Specular map

Resonite keeps the specular colour in RGB and the smoothness in alpha. The map is built from the base colour (converted to linear) with one of these as alpha. If several apply, the last one in this table wins.

| Source of the mask | When |
| --- | --- |
| Brightness of `$envmapmask` (or `$specmap_texture`, see Known gaps) | the parameter is set |
| Alpha of `$basetexture` | `$basealphaenvmapmask`, or `$phong` with `$basemapalphaphongmask` |
| Alpha of the normal map | `$normalmapalphaenvmapmask` or `$normalalphaenvmapmask`; or `$phong` with a normal map and no base alpha mask |

The phong rows apply to `VertexLitGeneric` and eyes only. Alpha is taken as it is, never inverted.
A fully opaque normal map alpha makes no specular map.
With the setting `tintSpecular` (off by default), the map colour is multiplied by `$color`. A map that is only the base texture as a sprite sheet is not tinted.

### Emission

`$selfillum 1` makes the emissive map from the base texture: colour × alpha.

### Detail blend modes

| `$detailblendmode` | Result |
| --- | --- |
| 0 | used |
| 7 | used, approximated (Source reads only red and alpha) |
| 1–6, 8–11 | left out, logged |

`$detailblendfactor 0` also leaves it out. A factor below 1 and `$detailtint` are logged but not applied.

### Double sided

`$nocull` uses `PBS_DualSidedSpecular` when the material has no `$detail`, `$normalmap2` or `$heightmap` in use, **and** either `$alphatest` is set or the setting `doubleSidedMaterials` is on. Otherwise it stays single sided.

## Eyes

- `$iris` is used as the base texture if there is none.
- `$corneatexture` is used as the normal map if there is none.
- Cornea projection and refraction are not reproduced.

## Unlit materials (`UnlitMaterial`)

| VMT parameter | Material value |
| --- | --- |
| `$basetexture` | Texture |
| `$color` | Tint |
| `$alpha` | Tint alpha, only with a blending mode |
| `$additive`, `$translucent`, `$alphatest` | Blend mode, in that order of priority |
| `$alphatestreference` | Alpha cutoff |
| `$nocull` | Double sided |
| `$vertexcolor` | Use vertex colours |

`spritecard` (the particle shader) always uses vertex colours, and blends with alpha unless a flag says otherwise.
The second texture of `unlittwotexture` is skipped.

## Refract and Water (`PBS_Metallic`)

Both get metallic 0 and smoothness 0.9. Refraction and depth fade are not reproduced.

| | Refract | Water |
| --- | --- | --- |
| Normal map | `$normalmap`, `$bumpmap` (`$bumpmap` wins) | same |
| Detail normal map | `$normalmap2` | — |
| Albedo texture | `$refracttinttexture` | `$basetexture` |
| Albedo colour | `$refracttint`, else white | `$fogcolor`, else `$refracttint`, else `$color`, else white |
| Alpha | 0.6 | 0.6; opaque with a base texture and no normal map |

## Animation, scrolling and transforms

Applied in this order. A field that an earlier step drives is not overwritten.

Particle materials with a sprite sheet do not animate themselves, see [particle-mapping.md](particle-mapping.md#sprite-sheets).

**1. `AnimatedTexture` / `MaterialModifyAnimated`** (default 30 frames per second). Setting `animatedTextureMode`:

| Mode | How it plays |
| --- | --- |
| `Auto` (default) | lit, water and refract: one texture per frame; unlit: sprite sheet |
| `Atlas` | sprite sheet (`AtlasInfo`, `UVAtlasAnimator`, `TimeIntDriver`) |
| `Frames` | one texture per frame (`AssetMultiplexer`, `TimeIntDriver`) |

**2. `TextureScroll`** becomes a `Panner2D`. `texturescrollrate` is the speed, `texturescrollangle` the direction in degrees.
`$basetexturetransform`, `$bumptransform` and `$texturetransform` scroll the main offset; `$bumptransform2` and `$detailtexturetransform` the detail offset.

**3. Fixed transforms** set texture scale and offset from the same parameters. There is one transform for the main textures (first of `$basetexturetransform`, `$bumptransform`, `$texturetransform`) and one for detail. Rotation is ignored. The vertical direction is mirrored (setting `flipTransformVertical`).

## Skies

Six dropped `.vmt` files of one folder ending in `rt`, `lf`, `up`, `dn`, `ft`, `bk` become one cubemap with a `Projection360Material`, a `Skybox` and a preview sphere.

| Face | `rt` | `lf` | `up` | `dn` | `ft` | `bk` |
| --- | --- | --- | --- | --- | --- | --- |
| Cubemap | −X | +X | +Y | −Y | +Z | −Z |
| Quarter turns | 0 | 0 | 1 | 3 | 0 | 0 |

- HDR textures (`$hdrbasetexture`, else `$hdrcompressedtexture`) are used when every textured face has one (setting `skyPreferHdr`). A dim HDR sky is brightened to match its 8 bit version, at most 16×.
- 8 bit skies are shown at twice their texture brightness.
- A face without a texture is filled with its `$color`.
- Settings: `skyBrightness`, `skyUpQuarterTurns`, `skyDownQuarterTurns`, `skyLdrAs8Bit`, `activateImportedSky`.

## Known gaps

- `$specmap_texture` is read as a mask, but the importer does not load the file with the material. It only works if the texture was loaded another way (dropped in the same batch, or already loaded by another reference).
- `$selfillummask` and `$selfillumtexture` are loaded but not used. Glow always comes from the base texture alpha.
- `$alpha` is not applied to lit materials.
- `$phongexponent` and `$phongexponenttexture` are not converted.
- Second textures of blend shaders (for example `$basetexture2`) are not used.
