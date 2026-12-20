#!/bin/sh
# Compiles the mod against the real Resonite assemblies. Usage: tools/engine-check/run.sh <Resonite game folder, or a flat folder with the dlls>
#
# The game assemblies target .NET 11 and a plain .NET 8 SDK cannot reference them. This stages the needed dlls into one flat
# folder, rewrites their references to System.* from 11.0 to 8.0 (patch/), and compiles the mod sources plus sledge-formats
# (as sources, so no NuGet package is needed) against the copies with net8.0. Needs the game's dlls, so it cannot run in CI.
# Not a build of the mod.
#
# The game folder is used as is: engine dlls are taken from its root, ResoniteModLoader.dll from Libraries/ (or libraries/),
# 0Harmony.dll from rml_libs/. A flat folder that already holds all of them also works.
# Reflection-invoked members still need a separate look at the engine types, and anything that runs the engine needs the game.
# Extra arguments for dotnet build can be passed in DOTNET_ARGS (for example an offline restore).
set -e
ENGINE_SRC="${1:?usage: run.sh <Resonite game folder or folder with the Resonite dlls>}"
[ -d "$ENGINE_SRC" ] || { echo "error: '$ENGINE_SRC' is not a folder" >&2; exit 1; }
ENGINE_SRC="$(cd "$ENGINE_SRC" && pwd)"
HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
WORK="${TMPDIR:-/tmp}/sledge2resonite-engine-check"

# Start from a clean staging area, so dlls from an earlier run against another folder cannot leak in.
rm -rf "$WORK/src" "$WORK/engine"
mkdir -p "$WORK/src"

# Engine dlls: the game root (or the flat folder). The Net11 Harmony variant is not what the mod loader ships, so it is skipped.
for f in "$ENGINE_SRC"/*.dll; do
  [ -f "$f" ] || continue
  case "$(basename "$f")" in
    Elements.*|FrooxEngine*|ProtoFlux*|Renderite.*|PhotonDust.dll|Resonite*.dll|0Harmony.dll) cp "$f" "$WORK/src/" ;;
  esac
done

# Mod loader and Harmony: these normally live in subfolders and take precedence over anything found in the root.
for dir in Libraries libraries; do
  [ -f "$ENGINE_SRC/$dir/ResoniteModLoader.dll" ] && cp "$ENGINE_SRC/$dir/ResoniteModLoader.dll" "$WORK/src/" && break
done
for dir in rml_libs; do
  [ -f "$ENGINE_SRC/$dir/0Harmony.dll" ] && cp "$ENGINE_SRC/$dir/0Harmony.dll" "$WORK/src/"
done

missing=""
for need in Elements.Core Elements.Assets Elements.Quantity Elements.Data FrooxEngine FrooxEngine.Store Renderite.Shared Renderite.Host PhotonDust ResoniteModLoader 0Harmony; do
  [ -f "$WORK/src/$need.dll" ] || missing="$missing $need.dll"
done
if [ -n "$missing" ]; then
  echo "error: not found in '$ENGINE_SRC' (also looked in Libraries/ and rml_libs/):$missing" >&2
  echo "Install ResoniteModLoader first, or point this script at a folder that has these dlls." >&2
  exit 1
fi

dotnet build "$HERE/patch/patch.csproj" -o "$WORK/patch" -v q -nologo $DOTNET_ARGS
dotnet "$WORK/patch/patch.dll" "$WORK/src" "$WORK/engine" > "$WORK/patch.log"

# Intermediate output goes to the work folder, so the repo stays clean.
dotnet build "$HERE/check.csproj" -v q -nologo \
  -p:RepoRoot="$REPO" -p:EngineDir="$WORK/engine" \
  -p:BaseIntermediateOutputPath="$WORK/obj/" -p:OutDir="$WORK/out/" $DOTNET_ARGS
echo "Engine compile check passed"