# Particle system mapping

How a Source particle file (`.pcf`) becomes PhotonDust particle systems. Describes the code as of mod version 0.6.0.
See also [material-mapping.md](material-mapping.md) and [texture-mapping.md](texture-mapping.md).

> **Status:** the engine part runs in game, but its look is not verified; the particle size fix of 25 December 2026 has not been seen there. Parameter names and defaults come from the Source SDK as remembered and from the Valve Developer Community, checked against synthetic files and a few real Black Mesa files.

## Import flow

1. Read the file and choose effects: all root systems, or with `pcfNameFilter` every system whose name contains one of the words. `pcfSystemLimit` caps the number (default 30, 0 = all).
2. Turn each effect and its children into a plan in Resonite units.
3. Convert the materials as described in [material-mapping.md](material-mapping.md), without material orbs.
4. Build the effects 1 m apart.

```
Particles: <file>
├─ Materials
│  └─ Material: <name>
├─ <effect>
│  └─ <child effect>
└─ <effect>
```

## Units and axes

| Source | Resonite |
| --- | --- |
| 1 unit | 0.01905 m |
| axes (x forward, y left, z up) | (x, y, z) → (−y, z, x) |
| sprite radius | size = 2 × radius |
| colour 0–255 | 0–1, sRGB |

## System properties

| `.pcf` property | Meaning | If absent |
| --- | --- | --- |
| `material` | renderer material | engine placeholder |
| `max_particles` | maximum particle count | 1000 |
| `initial_particles` | burst at start | 0 |
| `radius` | size | 5 |
| `color` | colour and alpha | white |
| `rotation`, `rotation_speed` | roll and spin | 0 |
| `sequence_number` | sprite sheet sequence | 0 |
| `children` (with `delay`) | child effects, up to 16 deep | none |

## Function mapping

Initializers override the system properties.

### Emitters

| Source | PhotonDust |
| --- | --- |
| `emit_continuously` | emitter rate (several are added up) |
| `emit_instantaneously` | burst on start, with minimum and maximum count |

### Initializers

| Source | PhotonDust |
| --- | --- |
| `Lifetime Random` | lifetime range (without it: 5 s) |
| `Radius Random` | size range |
| `Alpha Random` | start alpha range (skipped if an earlier initializer set the alpha) |
| `Remap Noise to Scalar`, output field 7 (alpha) | start alpha range, the middle half of the output range cut to 0–1; other output fields are not converted |
| `Color Random` | start colour range |
| `Rotation Random` | `RotationRangeInitializer` |
| `Rotation Speed Random` | angular speed range |
| `Position Within Sphere Random` | `SphereEmitter`, speed range, local start velocity |
| `Position Within Box Random` | `BoxEmitter` |
| `Position Modify Offset Random` | moves the emitter; enlarges a box |
| `Sequence Random` | chooses the sprite sheet sequence (see Sprite sheets) |
| `Trail Length Random` | read, not used by the builder |

Without a sphere or box the emitter is a `PointEmitter`, or a box as large as the random offset.

### Operators

| Source | PhotonDust |
| --- | --- |
| `Movement Basic` | gravity → `LinearForce` (in the effect's local space, so it turns with the effect), drag → `VelocityDrag` |
| `Radius Scale` | `UniformSizeOverLifetimeStartEnd` |
| `Alpha Fade and Decay`, `Alpha Fade In Random`, `Alpha Fade Out Random` | `AlphaOverLifetimeLinearGradient` (curves multiplied) |
| `Color Fade` | `ColorOverLifetimeStartEnd` |
| `Rotation Spin Roll` | added to the spin |
| `Lifespan Decay`, `Rotation Basic` | covered by the system itself |

### Renderers

| Source | PhotonDust |
| --- | --- |
| `render_animated_sprites` | billboards |
| `render_sprite_trail` | `ParticleTrailsModule`, billboards stay |
| `render_rope` | `ParticleRibbonsModule`, billboards stay |
| `render_models` | billboards instead (models are not imported) |
| none | billboards |

### Not converted

Each is logged by name.

- All **constraints** (collision) and **forces**.
- Functions driven by **control points**, such as `Remap Control Point …`, `Position Along Path …` and `Movement Lock to Control Point`.
- Any other function without a rule.

## Sprite sheets

The sheet comes from the sheet resource inside the base texture (`.vtf` 7.3 or newer). A texture without one but with several frames is laid out as a grid instead, with frames repeated to fill every cell. The particle material does not animate itself; a `TextureSheetAnimator` in the particle style does.

| Case | Animator |
| --- | --- |
| one animation | whole sheet |
| chosen sequences are full rows | single row; random row if the system can pick any of them |
| every sequence is one still picture | random start cell, no animation |

Cycles over a particle's life: 1 with `animation_fit_lifetime`; with frames per second, rate ÷ frames × lifetime; otherwise rate × lifetime.

When a sequence starts at the first cell, leaves cells unused and runs at most once, the cycles are multiplied by frames ÷ cells, because the animator counts cycles of the whole grid.

A grid that does not fill its texture is read too; the unlit particle material is then scaled and offset to the covered part (not yet checked in game).

Limits: sheets whose frames are not equal grid cells are repacked: each frame is stretched into an equal cell of a new texture, one row per animation when there are several. Other sequence layouts, unused cells in looping sheets and stop-on-last-frame animations are approximated and logged.

## Emitters

Each emitter has its own `Emitter` child slot.

## Paths

`Position Along Path ...` becomes a `LineEmitter` of 1 m (the file has no end point; edit `Point1`). Bulge and the particle order along the path are not applied.

## Trail width

One radius, limited by speed times trail length at birth and at death, linear between (`ParticlePlan.TrailWidths`).

## Approximations

| Source behaviour | In Resonite |
| --- | --- |
| `lifetime from sequence` | not converted, 5 s |
| `render_sprite_trail` | trails of the path lasting the trail length (default 0.1 s), no sprites; `min length`, `max length` and `length fade in time` not applied |
| `render_rope` | a ribbon through the particles; subdivision and texture scroll not applied |
| Sprite sheet on a trail or rope | first frame only |
| Rates that start late or stop | run all the time |
| Delayed bursts | happen at the start |
| Child start delay | children start with the parent |
| Random spin direction | always one way |
| Random exponents, distance bias | not applied |
| Hollow sphere with a wide inner radius | filled sphere (a thin one becomes a shell) |
| Velocity range per axis | one direction and a speed range |
| Size curves with more than two points | first and last only |
| Colour fade with its own times | white → target over the whole life, first fade only |
| Easing and bias | straight lines |
| Trail length and width limits | default trail settings |
| Other control points than 0 | the effect root |

## Unverified in game

- Whether rotation values are expected in degrees (passed as degrees) or radians.
- Whether `LinearForce` and `VelocityDrag` behave like Source gravity and drag.
- Whether size and colour start/end values act as multipliers.
- The axis conversion and the sprite size factor.

## Log

Look for `Particle system '…'` (functions and parameters not converted, and what the mapping assumed or approximated) and `Particle effect '…'` (approximations made while building).
