# In-game smoke test

A small set of generated materials and textures with the expected result for each. It needs no game content:
`python3 generate.py` writes `sample-set/` (already generated here). Every texture is an 8 bit BGRA VTF made by the script, with
**marker bands** so orientation and flips are visible: a **red band along the top edge** and a **blue band along the left edge**
of the checker, a white top band and black left band on every sky face.

Run it after each release candidate, with a fresh world. Drop the files from `sample-set/` onto the Resonite window, a folder at
a time or all of `materials/sledge-smoke/*.vmt` together (a batch lays out in a grid, the first item at the bottom left, rows going up). Tick a row when the result matches.
Anything that does not match goes into the design document (section 6 or 7) with the log lines of that import.

Settings are the defaults unless the row says otherwise. Textures are found next to the `materials` folder, so keep
the folder layout.

## Status (25 December 2026)

Open rows: **A3, A13, B3 (bottom face rotation only), C3, D1** (reopened: round 2 fixes or an unresolved question, re-tick after a run), **E4, E5, E6** and **F1 to F6**.
A2 is ticked, but write down below which way the red band moved (design document question 7): ______
The smoke sky came out blank on 23 December; fixed in code, and the retest was reported successful on 25 December.
366 unit tests pass and the engine compile check passes (25 December). The release build has not been run.
Section F has the rows of stages 13 and 14 (F1 to F5, not run); section G has the particle rows (not run since the size fix).

## A. Materials

| # | Drop | Expected result | Why it is in the set | OK |
| --- | --- | --- | --- | --- |
| A1 | `s01_checker.vmt` | PBS specular orb with the grey checker; red band at the top edge, blue band at the left edge. Log lists no unread parameters. | Baseline: albedo orientation and the unread report. | [x] |
| A2 | `s02_transform.vmt` | The checker is shifted by a quarter of its height. Note which way the red band moves. If it moves **down** off the top, turn `flipTransformVertical` off. | Open question 7 (V direction of static transforms). | [x] |
| A3 | `s03_alphatest.vmt` | Checker with every second 16 px cell see-through (cutout), and **double sided** (alpha clipped `$nocull` uses `PBS_DualSidedSpecular` since 7 Dec: the cutout shows from both sides and the log says the double sided material is used). Cutout worked on 5 December. | Alpha clip and `$nocull` (`PBS_DualSidedSpecular`). | **Retest pending (7 Dec):** round 2 fix. [ ] |
| A4 | `s04_ssbump.vmt` | Imports without an error, the surface shows a smooth bumpy shading (no harsh green or purple tint). Log says the SSBump conversion ran. | SSBump role. | [x] |
| A5 | `s05_flare_unlit.vmt` | Unlit additive material, a glow that moves across the sheet in 8 steps at about 8 frames a second, as **one sprite sheet** (unlit family). | Atlas animation. | [x] |
| A6 | `s06_lit_animated.vmt` | Lit material whose texture changes 4 times a second, tiled 3 times. Neighbouring frames and empty cells must **not** show. Log says one texture per frame. | Frames mode on a tiling surface (stage 8d). Watch the frame time of the world with the stats open, compare against `animatedTextureMode` = `Atlas`. | [x] |
| A7 | `s07_refract.vmt` | Transparent material with a ripple normal map and a slight cyan tint. | Refract approximation. | [x] |
| A8 | `s08_water.vmt` | Transparent blue green water, ripples animate (10 steps a second). Works as of 4 December 2026. | Water and the multiplexer drive. | [x] |
| A9 | `s09_cable.vmt` | **Lit** material (PBS specular) with a striped rope texture **and visible ridges** from the normal map. Before 4 December it was unlit and flat. | Cable and splinerope use the lit conversion. | [x] |
| A10 | `s10_eyes.vmt` | PBS specular with the ring pattern as albedo and a **dome shaped normal map** (the cornea). Log says the cornea was used as the normal map. `$ambientoccltexture` and `$dilation` show in the unread report. | Eyes: iris and cornea. | [x] |
| A11 | `s11_teeth.vmt` | Plain lit material in the base colour. Works as of 4 December 2026. | Teeth. | [x] |
| A12 | `s12_detail.vmt` | The detail checker repeats **8 times** across the face of the material (`$detailscale` 4 times the transform scale 2), not 2 times. | Fixed bug: a static detail transform overwrote `$detailscale`. | [x] |
| A13 | `s13_specular_tint.vmt` | Lit material with highlights from the texture alpha. With setting `tintSpecular` **on** the highlights are red, with it off they are white. Failed on 5 December with `Length of data doesn't match` (mip flag on a base level only bitmap), fixed. | `tintSpecular` and the specular map from the albedo alpha. | **Retest pending (7 Dec):** round 2 fix. [ ] |

## B. Sky (drop all six `materials/skybox/smokesky*.vmt` together)

| # | Check | Expected result | OK |
| --- | --- | --- | --- |
| B1 | One item, "Sky: smokesky", with a preview sphere and a skybox component. The world sky does not change (`activateImportedSky` is off). | | [x] |
| B2 | Orientation of the sides (turn `activateImportedSky` on, or look at the sphere from inside) | Facing the red face (`ft`): the green face (`lf`) is on your **right**, the yellow face (`rt`) on your left, the cyan face (`bk`) behind you (this is the seam measurement of `AGENTS.md`). Reported good on 4 December 2026 with `sky_borealis01`. | [x] |
| B3 | Top and bottom rotation | Facing the red face and looking up, the white band of the purple `up` face is at the edge **next to the green face** (your right) and its black band at the edge next to the cyan face (behind you). Looking down, see the note below for the grey face. | **Open:** top face confirmed, bottom face (question 21) not. [ ] |
| B4 | Mirroring | The black bands (left edge of every image) are on the **left** when you face a side. A mirrored face has it on the right. | [x] |
| B5 | **Brightness** (reported too dark on 4 December 2026) | Faces look like their colours, lit evenly, not dark. Read the log: each face prints `linear mean ... max ...`. A mean of 0.1 to 0.5 with a dark result means the engine side is wrong (try `skyLdrAs8Bit` on/off and report which of the two looks right). Result 5 December: depends on the sky, there is no single right setting. | [x] |
| B6 | The same sky with `skyLdrAs8Bit` off | Compare B5 with the half float cubemap. Result 5 December: same, a per sky choice. | [x] |

Result for B3, 5 December, default 3 turns: the white band of the grey face is next to the yellow wall. 0 turns should put it next to the red face (design document question 21); judge with a real sky whether the floor continues the walls.

Note for B3: the bottom face is grey and its rotation default (3 clockwise turns) has never been confirmed. Report the edge the white
band is at, and the setting `skyDownQuarterTurns` that puts it next to the red face.

## C. Other file types

| # | Drop | Expected result | OK |
| --- | --- | --- | --- |
| C1 | `lut/smoke_tint.raw` | A LUT material orb appears (the 2D debug texture of earlier versions is gone, only the 3D texture is attached). A red tinted transparent ball is correct. | [x] |
| C2 | Any single `.vtf` | A texture quad. Normal maps (`s_normal.vtf`) import as data with the green channel flipped. | [x] |
| C3 | A batch of all of A (13 `.vmt`) | A grid with one progress indicator each; every indicator disappears; a failure of one item does not stop the next. Since 5 December the grid uses the size of each item: nothing overlaps, big items get more room. | **Retest pending (7 Dec):** round 2 fix. [ ] |

## D. Content lookup (needs a real game folder, not part of the generated set)

| # | Check | Expected result | OK |
| --- | --- | --- | --- |
| D1 | A `.vmt` from a game folder whose textures are inside a `.vpk` | Textures are found through the `gameinfo.txt` search paths. 5 December: an export with no game folder around it found nothing. Now the log says why, a `gameinfo.txt` directly below the dropped folder is used, and the setting `contentSearchPaths` takes the install folder or the `.vpk`. Since then the Steam libraries are searched too (`searchSteamLibraries`, `steamPath`): the same drop should now find its textures with no setting, and the log says which Steam game had them. | **Retest pending (7 Dec):** Steam fallback added after the last run. [ ] |
| D2 | The same on Linux with mixed case folder names | Found, case is ignored. | [x] |

## E. Texture formats (stage 12, drop the files of `sample-set/formats` one at a time)

| # | Drop | Expected result | OK |
| --- | --- | --- | --- |
| E1 | `h01_hdr_half.vtf` | A texture quad. Left half a gray ramp up to white, right half **brighter than white** (overbright, not clamped; bloom if the world has it). Red band on top, blue band on the left. Log: `HDR texture ...: linear mean ..., max 7.8`. | [x] |
| E2 | `h02_hdr_float32.vtf` | The same picture as E1 (32 bit floats were not readable before). | [x] |
| E3 | `h03_compressed.hdr.vtf` | A gray ramp that is overbright on most of the width. Log says `HDR texture` with `CompressedBgra8` (the name ends in `hdr`). | [x] |
| E4 | `c01_cubemap.vtf` | A preview sphere that shows the cubemap, 8 bit. Seen from inside, facing the red face: green on the right, yellow on the left, cyan behind, purple above, grey below (like the sky, B2). Orientation of up and down is **not confirmed**, report the edge of the white and black bands. | [ ] |
| E5 | `c02_cubemap_half.vtf` | The same sphere as E4 but HDR: the white bands are 4 times brighter than the faces. Log has a `Cubemap face ...: linear mean ..., max 4.000` line for each face. | [ ] |
| E6 | `v01_volume.vtf` | A grabbable slot with a `StaticTexture3D`, **nothing to look at** (a 3D texture has no picture of its own). Log says `Volume texture ...: 16x16x16`. `v01` is an identity colour correction LUT (red grows to the right, green downwards, blue with depth, output equals input), so in a `LUT_Material` it changes nothing and the orb is invisible. Drop `v02_volume_lut_changed.vtf` and plug that into a `LUT_Material` instead: the orb must visibly shift the colours behind it (inverted, with red, green and blue swapped around). | [ ] |

## Before reporting

Send the mod log of the run with the rows that failed. The lines that matter are the shader line, the "unread parameters" line,
the per texture timing lines, and for skies the `Sky face ...` lines.

## F. Release 0.7.0 rows (F1 to F3 written with stage 13, F4 and F5 with stage 14)

| # | Drop | Expected result | Why it is in the set | OK |
| --- | --- | --- | --- | --- |
| F1 | `f01_detail_mode0.vmt` | The detail checker repeats over the face: white cells brighten the base, the grey cells darken it slightly (the slot modulates like mode 0). No line about the detail in the log. **If the slot does not modulate (for instance it only multiplies), note how and adjust `DetailBlend`.** | Stage 13 | [ ] |
| F2 | `f02_detail_additive.vmt` | Plain base colour with **no** detail layer; the log says `$detail is not used: $detailblendmode 1 (additive)`; the material is double sided (`$nocull`) because it has no detail map any more; the `s_detail` texture is not saved. | Stage 13 | [ ] |
| F3 | `f03_detail_factor_tint.vmt` | Same picture as F1 (full strength, untinted); the log has two lines, one for `$detailblendfactor 0.5` and one for `$detailtint`. | Stage 13 | [ ] |
| F4 | `f04_proxy_fold.vmt` | The material is tinted like `$color [0.5 0.2 0.2]` (a `Multiply` proxy of `$basecolor` and 0.5 is folded into `$color`), not like `$color 1 1 1`. | Stage 14 | [ ] |
| F5 | `f05_proxy_sine.vmt` | Translucent at the fixed value 0.6, no animation, and the log says `Proxy sine ($alpha): changes over time and has no static value`. | Stage 14 | [ ] |
| F6 | Every limit accepted in design document section 4a, group B, still listed in the README | Docs match behaviour | Release | [ ] |

## G. Release 0.8.0 rows (stage 17d)

Use a build with the size fix and import each `.pcf` again (effects imported earlier keep the wrong size).

| Row | File | Expected | Done |
| --- | --- | --- | --- |
| G1 | any | `SizeRangeInitializer` has equal X, Y and Z; particles are visible | [ ] |
| G2 | `c1a0x_particles.pcf` (steam) | No exception; faint dark steam. Note whether the whole `smoke1` texture shows on each particle | [ ] |
| G3 | `env_smoke.pcf` (smoke) | 5 of 5 effects; several are faint because of low alpha in the file | [ ] |
| G4 | `blooddrip1_fast.pcf` | Small dark red drops with trails falling | [ ] |
| G5 | `npc_baby_headcrab.pcf` | No exception; burst of goop. Lifetime is 5 s (known gap) | [ ] |
| G6 | `c0a0x_vatslimeleak.pcf` | 4 of 4 effects; leak falls downward | [ ] |
| G7 | fire, sparks, muzzle flash | Files still to be chosen | [ ] |
| G8 | `c4a4a_nihilanth.pcf` | The dialog opens in front of you, the list scrolls, Select all and none work, Import builds only the ticked effects, Cancel and closing import nothing. A file with one effect opens no dialog. The panel faces you; the scroll bar moves with the list and moves it | [x] |
| G9 | `c4a3x_interloper_particles.pcf` | `aneurysm_explode_b` shows one goop frame per particle, animated; each system has an `Emitter` child slot | [ ] |
| G10 | `blooddrip1_fast.pcf`, `c4a3x_interloper_particles.pcf` (`bloodleak_ceiling_d`), `c4a4a_nihilanth.pcf` (`nihilanth_heal_beam_b`) | Trails follow the drops without extra sprites; the texture lies along the trail the right way; the rope is one ribbon | [ ] |
