using Elements.Assets;
using Elements.Core;
using FrooxEngine;
using HarmonyLib;
using Sledge2Resonite.Importing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;

namespace Sledge2Resonite.Patches;

/// <summary>
/// Intercepts Resonite's import pipeline and routes Source engine assets to <see cref="SledgeImporter"/>.
/// </summary>
[HarmonyPatch(typeof(UniversalImporter), "ImportTask",
    typeof(AssetClass), typeof(IEnumerable<string>), typeof(World),
    typeof(float3), typeof(floatQ), typeof(float3), typeof(bool))]
internal static class UniversalImporterPatch
{
    private static readonly string[] SledgeExtensions = { ".vtf", ".vmt", ".raw" };

    // Returns true so the original importer still runs for everything else in the batch.
    private static bool Prefix(IEnumerable<string> files, ref Task __result)
    {
        List<string> sledgeFiles = files.Where(IsSledgeAsset).ToList();

        if (sledgeFiles.Count > 0)
        {
            ModLog.Info("Importing sledge asset");
            __result = SledgeImporter.ImportAsync(sledgeFiles);
        }

        return true;
    }

    private static bool IsSledgeAsset(string path) =>
        SledgeExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
}
