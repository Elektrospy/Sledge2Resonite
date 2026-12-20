#!/bin/sh
# Compiles only the particle code against the real Resonite assemblies. Usage: tools/engine-check/run-particles.sh <Resonite game folder, or a flat folder with the dlls>
#
# Same staging and patching as run.sh (the game assemblies target .NET 11, a .NET 8 SDK cannot reference them), but it needs only
# Elements.Core, Elements.Data, Elements.Quantity, FrooxEngine, FrooxEngine.Store, Renderite.Shared and PhotonDust. Use it when run.sh
# stops because Elements.Assets.dll or Renderite.Host.dll are missing. It checks the particle code and nothing else; it is not a
# replacement for run.sh, and not a build of the mod.
# Extra arguments for dotnet build can be passed in DOTNET_ARGS (for example an offline restore).
set -e
ENGINE_SRC="${1:?usage: run-particles.sh <Resonite game folder or folder with the Resonite dlls>}"
[ -d "$ENGINE_SRC" ] || { echo "error: '$ENGINE_SRC' is not a folder" >&2; exit 1; }
ENGINE_SRC="$(cd "$ENGINE_SRC" && pwd)"
HERE="$(cd "$(dirname "$0")" && pwd)"
REPO="$(cd "$HERE/../.." && pwd)"
WORK="${TMPDIR:-/tmp}/sledge2resonite-particles-check"

rm -rf "$WORK/src" "$WORK/engine" "$WORK/obj" "$WORK/out"
mkdir -p "$WORK/src"

missing=""
for need in Elements.Core Elements.Data Elements.Quantity FrooxEngine FrooxEngine.Store Renderite.Shared PhotonDust; do
  if [ -f "$ENGINE_SRC/$need.dll" ]; then cp "$ENGINE_SRC/$need.dll" "$WORK/src/"; else missing="$missing $need.dll"; fi
done
# The patch step also reads what these assemblies refer to, when the folder has it.
for f in "$ENGINE_SRC"/Elements.*.dll "$ENGINE_SRC"/FrooxEngine*.dll "$ENGINE_SRC"/Renderite.*.dll; do
  [ -f "$f" ] && cp -n "$f" "$WORK/src/" || true
done
if [ -n "$missing" ]; then
  echo "error: not found in '$ENGINE_SRC':$missing" >&2
  exit 1
fi

dotnet build "$HERE/patch/patch.csproj" -o "$WORK/patch" -v q -nologo $DOTNET_ARGS
dotnet "$WORK/patch/patch.dll" "$WORK/src" "$WORK/engine" > "$WORK/patch.log"

dotnet build "$HERE/particles.csproj" -v q -nologo \
  -p:RepoRoot="$REPO" -p:EngineDir="$WORK/engine" \
  -p:BaseIntermediateOutputPath="$WORK/obj/" -p:OutDir="$WORK/out/" $DOTNET_ARGS
echo "Particle compile check passed"
