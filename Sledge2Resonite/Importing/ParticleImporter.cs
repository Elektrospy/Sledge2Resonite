using Elements.Core;
using FrooxEngine;
using Sledge2Resonite.Content;
using Sledge2Resonite.Dmx;
using Sledge2Resonite.Materials;
using Sledge2Resonite.Particles;
using Sledge2Resonite.Particles.Plan;
using Sledge2Resonite.Pcf;
using Sledge2Resonite.Valve;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using File = System.IO.File;
using Path = System.IO.Path;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Imports a dropped .pcf file (design document, stage 17d): reads it, chooses the effects (<see cref="PcfSelection"/>), turns each
/// into a <see cref="ParticlePlan"/>, converts the materials the effects use with the converters of the mod, and builds the effects
/// with <see cref="ParticleBuilder"/> in one slot, side by side. Nothing here has run in the game yet.
/// </summary>
internal static class ParticleImporter
{
    /// <summary>Distance in meters between the effects of one file.</summary>
    private const float EffectSpacing = 1f;

    /// <summary>Distance in meters between the material orbs of one file.</summary>
    private const float OrbSpacing = 0.3f;

    public static async Task ImportAsync(string path, ImportProgress progress, ImportGrid grid)
    {
        string name = Path.GetFileNameWithoutExtension(path);

        progress.Report(ImportPhases.Load.Start, "Reading the particle file");
        PcfFile file;
        try
        {
            file = PcfFile.Read(File.ReadAllBytes(path));
        }
        catch (Exception ex) when (ex is DmxFormatException or IOException or UnauthorizedAccessException)
        {
            ModLog.Error($"Reading {path} failed: {ex.Message}");
            progress.Fail("The particle file could not be read: " + ex.Message);
            return;
        }

        PcfSelectionResult selection = PcfSelection.Select(file, ModSettings.PcfNameFilter, ModSettings.PcfSystemLimit);
        if (selection.Roots.Count == 0)
        {
            string reason = file.Systems.Count == 0 ? "The file has no particle systems" : "No particle system matches the name filter";
            ModLog.Info($"{name}: {reason} ({file.Systems.Count} systems in the file)");
            progress.Fail(reason);
            return;
        }

        if (selection.LeftOut > 0)
        {
            ModLog.Info($"{name}: {selection.LeftOut} more effects than the limit of {ModSettings.PcfSystemLimit}, not imported. Raise 'pcfSystemLimit' or set 'pcfNameFilter' to choose.");
        }

        List<ParticlePlan> plans = selection.Roots.Select(root => ParticlePlanner.PlanEffect(file, root)).ToList();
        foreach (ParticlePlan plan in plans)
        {
            foreach (string line in ParticleReport.DescribeAll(plan))
            {
                ModLog.Info(line);
            }
        }

        progress.Report(ImportPhases.Load.End, $"{plans.Count} effects read");

        // The materials first: the converters create their orbs in the world, and the renderers refer to them.
        ContentManager content = ContentManager.ForImportedFile(PcfSelection.ContentAnchor(path), ModSettings.ContentSearchPaths, ModSettings.SearchSteamLibraries, ModSettings.SteamPath);
        List<string> materialPaths = plans.SelectMany(MaterialPaths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var orbs = new Dictionary<string, MaterialOrbRef>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < materialPaths.Count; i++)
        {
            float fraction = ImportPhases.Textures.Start + (ImportPhases.Textures.End - ImportPhases.Textures.Start) * i / materialPaths.Count;
            progress.Report(fraction, $"Converting material {materialPaths[i]}");
            MaterialOrbRef orb = await ConvertMaterialAsync(materialPaths[i], content);
            if (orb != null)
            {
                orbs[materialPaths[i]] = orb;
            }
        }

        await default(ToWorld);
        Slot root = SledgeImporter.TryCreateImportSlot("Particles: " + name);
        if (root == null)
        {
            progress.Fail("The slot could not be created");
            return;
        }

        grid.Place(root);
        await progress.AttachAsync(root);
        progress.Report(ImportPhases.Maps.Start, "Building the particle systems");

        Slot materials = root.AddSlot("Materials", true);
        int orbIndex = 0;
        foreach (MaterialOrbRef orb in orbs.Values)
        {
            orb.Slot.SetParent(materials, false);
            orb.Slot.LocalPosition = new float3(orbIndex++ * OrbSpacing, 0f, 0f);
        }

        Func<string, IAssetProvider<Material>> materialFor = path => orbs.TryGetValue(path, out MaterialOrbRef found) ? found.Material : null;
        int built = 0;
        foreach (ParticlePlan plan in plans)
        {
            try
            {
                ParticleBuildResult result = ParticleBuilder.Build(root, plan, materialFor);
                result.Root.LocalPosition = new float3(built * EffectSpacing, 0f, 0f);
                foreach (string note in result.Notes)
                {
                    ModLog.Info($"Particle effect '{plan.Name}': {note}");
                }

                built++;
            }
            catch (Exception ex)
            {
                // An effect that fails does not stop the ones after it.
                ModLog.Error($"Building the particle effect '{plan.Name}' failed: {ex}");
            }
        }

        if (built == 0)
        {
            progress.Fail("No particle effect could be built, see the log");
            return;
        }

        ModLog.Info($"{name}: {built} of {plans.Count} effects built with {orbs.Count} of {materialPaths.Count} materials");
        progress.Done($"Imported {built} particle effects from {name}");
    }

    /// <summary>The material paths an effect and its children use, as the file has them ("particle/smoke1/smoke1").</summary>
    private static IEnumerable<string> MaterialPaths(ParticlePlan plan)
    {
        if (!string.IsNullOrEmpty(plan.Material))
        {
            yield return plan.Material;
        }

        foreach (string path in plan.Children.SelectMany(child => MaterialPaths(child.Plan)))
        {
            yield return path;
        }
    }

    /// <summary>
    /// Runs the converter of the material (the same ones a dropped .vmt uses) and finds the orb it left in the world.
    /// Returns null, with a line in the log, when the material cannot be found or converted; the effect then gets the
    /// placeholder material of the engine.
    /// </summary>
    private static async Task<MaterialOrbRef> ConvertMaterialAsync(string materialPath, ContentManager content)
    {
        try
        {
            string text = content.LoadVmtInclude(materialPath);
            if (text == null)
            {
                ModLog.Info($"Particle material not found in the game content ({content.Description}): {materialPath}");
                return null;
            }

            string materialName = Path.GetFileName(materialPath);
            Vmt vmt = Vmt.Parse(text, materialName, content.LoadVmtInclude);
            if (!vmt.IsLoaded)
            {
                ModLog.Error($"{materialPath} does not contain a material definition");
                return null;
            }

            SledgeImporter.LoadReferencedTextures(vmt, content);
            IMaterialConverter converter = MaterialConverters.Default.Resolve(vmt.Shader, out bool isFallback);
            if (isFallback)
            {
                ModLog.Info($"No converter for shader '{vmt.Shader}' of {materialPath}, using {converter.GetType().Name} instead");
            }

            await default(ToBackground);
            await converter.ConvertAsync(vmt, materialName, NoImportProgress.Instance);

            // The converters add a slot "Material: <name>" to the world and put the material on it.
            await default(ToWorld);
            return FindOrb(materialName, materialPath);
        }
        catch (Exception ex)
        {
            ModLog.Error($"Converting the particle material {materialPath} failed: {ex}");
            return null;
        }
    }

    /// <summary>The newest slot "Material: name" in the world root with a material on it. Must be called on the world thread.</summary>
    private static MaterialOrbRef FindOrb(string materialName, string materialPath)
    {
        string slotName = "Material: " + materialName;
        Slot orb = Engine.Current.WorldManager.FocusedWorld.RootSlot.Children.LastOrDefault(child => child.Name == slotName);
        IAssetProvider<Material> material = orb?.GetComponent<IAssetProvider<Material>>();
        if (orb == null || material == null)
        {
            ModLog.Error($"The converter of {materialPath} left no material ('{slotName}') in the world");
            return null;
        }

        return new MaterialOrbRef(orb, material);
    }

    private sealed record MaterialOrbRef(Slot Slot, IAssetProvider<Material> Material);
}
