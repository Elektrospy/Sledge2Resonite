#!/bin/sh
# Compiles the mod against the real Resonite assemblies. Usage: tools/engine-check/run.sh <folder with the Resonite dlls>
#
# The game assemblies target .NET 11 and a plain .NET 8 SDK cannot reference them. This copies them, rewrites their
# references to System.* from 11.0 to 8.0 (patch/), and compiles the mod sources plus sledge-formats (as sources, so no NuGet
# package is needed) against the copies with net8.0. Needs the game's dlls, so it cannot run in CI. Not a build of the mod.
# Reflection-invoked members still need a separate look at the engine types, and anything that runs the engine needs the game.
# Extra arguments for dotnet build can be passed in DOTNET_ARGS (for example an offline restore).
set -e
ENGINE_SRC="${1:?usage: run.sh <folder with the Resonite dlls>}"
HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
WORK="${TMPDIR:-/tmp}/sledge2resonite-engine-check"
mkdir -p "$WORK"

dotnet build "$HERE/patch/patch.csproj" -o "$WORK/patch" -v q -nologo $DOTNET_ARGS
dotnet "$WORK/patch/patch.dll" "$ENGINE_SRC" "$WORK/engine" > "$WORK/patch.log"

# Intermediate output goes to the work folder, so the repo stays clean.
dotnet build "$HERE/check.csproj" -v q -nologo \
  -p:RepoRoot="$REPO" -p:EngineDir="$WORK/engine" \
  -p:BaseIntermediateOutputPath="$WORK/obj/" -p:OutDir="$WORK/out/" $DOTNET_ARGS
echo "Engine compile check passed"
