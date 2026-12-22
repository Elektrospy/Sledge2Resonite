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

        await default(ToWorld);
        Slot root = SledgeImporter.TryCreateImportSlot("Particles: " + name);
        if (root == null)
        {
            progress.Fail("The slot could not be created");
            return;
        }

        grid.Place(root);
        await progress.AttachAsync(root);

        // The materials before the effects, because the renderers refer to them. They go straight onto slots of their own
        // below the effect, without material orbs.
        Slot materialsRoot = root.AddSlot("Materials", true);
        ContentManager content = ContentManager.ForImportedFile(PcfSelection.ContentAnchor(path), ModSettings.ContentSearchPaths, ModSettings.SearchSteamLibraries, ModSettings.SteamPath);
        List<string> materialPaths = plans.SelectMany(MaterialPaths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var materials = new Dictionary<string, IAssetProvider<Material>>(StringComparer.OrdinalIgnoreCase);
        for (int i = 0; i < materialPaths.Count; i++)
        {
            float fraction = ImportPhases.Textures.Start + (ImportPhases.Textures.End - ImportPhases.Textures.Start) * i / materialPaths.Count;
            progress.Report(fraction, $"Converting material {materialPaths[i]}");
            IAssetProvider<Material> material = await ConvertMaterialAsync(materialPaths[i], content, materialsRoot);
            if (material != null)
            {
                materials[materialPaths[i]] = material;
            }
        }

        await default(ToWorld);
        progress.Report(ImportPhases.Maps.Start, "Building the particle systems");

        Func<string, IAssetProvider<Material>> materialFor = path => materials.GetValueOrDefault(path);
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

        ModLog.Info($"{name}: {built} of {plans.Count} effects built with {materials.Count} of {materialPaths.Count} materials");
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
    /// Runs the converter of the material (the same ones a dropped .vmt uses) on a new slot below <paramref name="parent"/>.
    /// Returns null, with a line in the log, when the material cannot be found or converted; the effect then gets the
    /// placeholder material of the engine.
    /// </summary>
    private static async Task<IAssetProvider<Material>> ConvertMaterialAsync(string materialPath, ContentManager content, Slot parent)
    {
        Slot slot = null;
        IAssetProvider<Material> material = null;
        try
        {
            await default(ToBackground);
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

            await default(ToWorld);
            slot = parent.AddSlot("Material: " + materialName);
            await default(ToBackground);
            await converter.ConvertAsync(vmt, materialName, NoImportProgress.Instance, new MaterialSlot(slot));

            await default(ToWorld);
            material = slot.GetComponent<IAssetProvider<Material>>();
            if (material == null)
            {
                ModLog.Error($"The converter of {materialPath} created no material");
            }
        }
        catch (Exception ex)
        {
            ModLog.Error($"Converting the particle material {materialPath} failed: {ex}");
        }

        if (material == null && slot != null)
        {
            // Nothing refers to what a failed conversion left behind.
            await default(ToWorld);
            slot.Destroy();
        }

        return material;
    }
}
