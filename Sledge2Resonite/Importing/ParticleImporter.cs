using Elements.Core;
using Elements.Assets;
using Sledge2Resonite.Importing;
using FrooxEngine;
using Sledge.Formats.Texture.Vtf;
using Sledge2Resonite.Content;
using Sledge2Resonite.Dmx;
using Sledge2Resonite.Materials;
using Sledge2Resonite.Particles;
using Sledge2Resonite.Particles.Plan;
using Sledge2Resonite.Pcf;
using Sledge2Resonite.Textures;
using Sledge2Resonite.Utilities;
using Sledge2Resonite.Valve;
using static Sledge2Resonite.ModLog;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using File = System.IO.File;
using Path = System.IO.Path;
using Stream = System.IO.Stream;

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
        PcfFile file = await ReadPcfAsync(path, progress);
        if (file == null)
        {
            return;
        }

        IReadOnlyList<PcfSystem> roots = await ChooseEffectsAsync(file, name, progress);
        if (roots == null)
        {
            return;
        }

        List<ParticlePlan> plans = roots.Select(root => ParticlePlanner.PlanEffect(file, root)).ToList();
        ReportPlans(plans);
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

        (var materials, var sheets, var materialPaths) = await ConvertMaterialsAsync(plans, path, root, progress);

        await default(ToWorld);
        progress.Report(ImportPhases.Maps.Start, "Building the particle systems");

        int built = BuildEffects(root, plans, materials, sheets);
        if (built == 0)
        {
            progress.Fail("No particle effect could be built, see the log");
            return;
        }

        ModLog.Info($"{name}: {built} of {plans.Count} effects built with {materials.Count} of {materialPaths.Count} materials");
        progress.Done($"Imported {built} particle effects from {name}");
    }

    private static async Task<PcfFile> ReadPcfAsync(string path, ImportProgress progress)
    {
        try
        {
            return PcfFile.Read(await File.ReadAllBytesAsync(path));
        }
        catch (Exception ex) when (ex is DmxFormatException or IOException or UnauthorizedAccessException)
        {
            ModLog.Error($"Reading {path} failed: {ex.Message}");
            progress.Fail("The particle file could not be read: " + ex.Message);
            return null;
        }
    }

    /// <summary>The effects to import: chosen in the dialog when there are several, else by the settings. Null: none.</summary>
    private static async Task<IReadOnlyList<PcfSystem>> ChooseEffectsAsync(PcfFile file, string name, ImportProgress progress)
    {
        IReadOnlyList<PcfSystem> candidates = PcfDialogRules.Candidates(file, ModSettings.PcfNameFilter);
        if (PcfDialogRules.NeedsDialog(candidates.Count, ModSettings.PcfImportDialog))
        {
            ModLog.Info($"{name}: {candidates.Count} effects, waiting for the choice in the import dialog");
            await default(ToWorld);
            IReadOnlyList<PcfSystem> chosen = await PcfImportDialog.AskAsync(name, file, candidates, ModSettings.PcfSystemLimit);
            if (chosen == null)
            {
                ModLog.Info($"{name}: import cancelled");
                progress.Done("Import cancelled");
            }

            return chosen;
        }

        PcfSelectionResult selection = PcfSelection.Select(file, ModSettings.PcfNameFilter, ModSettings.PcfSystemLimit);
        return ReportSelection(selection, file, name, progress) ? selection.Roots : null;
    }

    private static bool ReportSelection(PcfSelectionResult selection, PcfFile file, string name, ImportProgress progress)
    {
        if (selection.Roots.Count == 0)
        {
            string reason = file.Systems.Count == 0 ? "The file has no particle systems" : "No particle system matches the name filter";
            ModLog.Info($"{name}: {reason} ({file.Systems.Count} systems in the file)");
            progress.Fail(reason);
            return false;
        }

        if (selection.LeftOut > 0)
        {
            ModLog.Info($"{name}: {selection.LeftOut} more effects than the limit of {ModSettings.PcfSystemLimit}, not imported. Raise 'pcfSystemLimit' or set 'pcfNameFilter' to choose.");
        }

        return true;
    }

    private static void ReportPlans(List<ParticlePlan> plans)
    {
        foreach (ParticlePlan plan in plans)
        {
            foreach (string line in ParticleReport.DescribeAll(plan).Concat(ParticleReport.DescribeNotes(plan)))
            {
                ModLog.Info(line);
            }
        }
    }

    private static async Task<(Dictionary<string, IAssetProvider<Material>> Materials,
        Dictionary<string, SpriteSheet> Sheets, List<string> Paths)> ConvertMaterialsAsync(
        List<ParticlePlan> plans, string path, Slot root, ImportProgress progress)
    {
        Slot materialsRoot = root.AddSlot("Materials", true);
        ContentManager content = ContentManager.ForImportedFile(PcfSelection.ContentAnchor(path), ModSettings.ContentSearchPaths, ModSettings.SearchSteamLibraries, ModSettings.SteamPath);
        List<string> materialPaths = plans.SelectMany(MaterialPaths).Distinct(StringComparer.OrdinalIgnoreCase).ToList();
        var materials = new Dictionary<string, IAssetProvider<Material>>(StringComparer.OrdinalIgnoreCase);
        var sheets = new Dictionary<string, SpriteSheet>(StringComparer.OrdinalIgnoreCase);

        for (int i = 0; i < materialPaths.Count; i++)
        {
            float fraction = ImportPhases.Textures.Start + ((ImportPhases.Textures.End - ImportPhases.Textures.Start) * i / materialPaths.Count);
            progress.Report(fraction, $"Converting material {materialPaths[i]}");
            (IAssetProvider<Material> material, SpriteSheet sheet) = await ConvertMaterialAsync(materialPaths[i], content, materialsRoot,
                plans.Any(p => p.Renderer == ParticleRendererKind.Rope && string.Equals(p.Material, materialPaths[i], StringComparison.OrdinalIgnoreCase)) ? materials : null);
            if (material != null)
            {
                materials[materialPaths[i]] = material;
                if (sheet != null)
                {
                    sheets[materialPaths[i]] = sheet;
                }
            }
        }

        return (materials, sheets, materialPaths);
    }

    private static int BuildEffects(Slot root, List<ParticlePlan> plans,
        Dictionary<string, IAssetProvider<Material>> materials, Dictionary<string, SpriteSheet> sheets)
    {
        Func<string, IAssetProvider<Material>> materialFor = path => materials.GetValueOrDefault(path);
        int built = 0;

        foreach (ParticlePlan plan in plans)
        {
            try
            {
                ParticleBuildResult result = ParticleBuilder.Build(root, plan, materialFor, path => sheets.GetValueOrDefault(path));
                result.Root.LocalPosition = new float3(built * EffectSpacing, 0f, 0f);
                foreach (string note in result.Notes)
                {
                    ModLog.Info($"Particle effect '{plan.Name}': {note}");
                }

                built++;
            }
            catch (Exception ex)
            {
                ModLog.Error($"Building the particle effect '{plan.Name}' failed: {ex}");
            }
        }

        return built;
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
    private static async Task<(IAssetProvider<Material>, SpriteSheet)> ConvertMaterialAsync(string materialPath, ContentManager content, Slot parent, Dictionary<string, IAssetProvider<Material>> ropeMaterials)
    {
        Slot slot = null;
        IAssetProvider<Material> material = null;
        SpriteSheet sheet = null;
        try
        {
            await default(ToBackground);
            string text = content.LoadVmtInclude(materialPath);
            if (text == null)
            {
                ModLog.Info($"Particle material not found in the game content ({content.Description}): {materialPath}");
                return (null, null);
            }

            string materialName = Path.GetFileName(materialPath);
            Vmt vmt = Vmt.Parse(text, materialName, content.LoadVmtInclude);
            if (!vmt.IsLoaded)
            {
                ModLog.Error($"{materialPath} does not contain a material definition");
                return (null, null);
            }

            SledgeImporter.LoadReferencedTextures(vmt, content);
            IMaterialConverter converter = MaterialConverters.Default.Resolve(vmt.Shader, out bool isFallback);
            if (isFallback)
            {
                ModLog.Info($"No converter for shader '{vmt.Shader}' of {materialPath}, using {converter.GetType().Name} instead");
            }

            AtlasLayout? frameLayout;
            (sheet, frameLayout) = FindSpriteSheet(vmt, content);

            await default(ToWorld);
            slot = parent.AddSlot("Material: " + materialName);
            await default(ToBackground);
            await converter.ConvertAsync(vmt, materialName, NoImportProgress.Instance, new MaterialSlot(slot) { ParticleSheet = sheet != null, FrameLayout = frameLayout });

            await default(ToWorld);
            material = slot.GetComponent<IAssetProvider<Material>>();
            if (sheet?.Sources != null && !await RepackSheetAsync(material, sheet, vmt, slot, materialPath))
            {
                sheet = null;
            }

            await default(ToWorld);
            CropToSheet(material, sheet, materialPath);

            // A particle sprite is always blended in Source and takes the particle's colour, also when the material does
            // not say so. A texture without alpha (a beam on black) can only be added.
            if (material is UnlitMaterial particle)
            {
                if (particle.BlendMode.Value == BlendMode.Opaque)
                {
                    particle.BlendMode.Value = HasAlpha(vmt) ? BlendMode.Alpha : BlendMode.Additive;
                }

                particle.UseVertexColors.Value = true;
            }

            if (sheet == null && ropeMaterials != null)
            {
                await AddRopeMaterialAsync(material, vmt, slot, materialPath, ropeMaterials);
            }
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

        return (material, sheet);
    }

    /// <summary>
    /// Source runs a rope's texture from top to bottom, a ribbon from left to right: ropes get a copy of the material with
    /// the texture turned a quarter, stored under "rope:" and the material path.
    /// </summary>
    private static async Task AddRopeMaterialAsync(IAssetProvider<Material> material, Vmt vmt, Slot slot, string materialPath, Dictionary<string, IAssetProvider<Material>> materials)
    {
        if (material is not UnlitMaterial source || !SledgeAssetCache.TryGetTextureByPath(vmt.GetString("$basetexture"), out VtfFile vtf))
        {
            return;
        }

        await default(ToBackground);
        var image = vtf.GetBaseImage();
        byte[] turned = SheetRepack.Turn(image.GetBgra32Data(), image.Width, image.Height);
        var bitmap = BitmapFactory.CreateBgra32(turned, image.Height, image.Width, TextureFactory.GetColorProfile(TextureRole.Albedo), true, null);
        await default(ToWorld);
        Slot ropeSlot = slot.AddSlot("Rope");
        StaticTexture2D texture = await TextureFactory.AttachBitmapAsync(ropeSlot, bitmap);
        await default(ToWorld);
        var copy = ropeSlot.AttachComponent<UnlitMaterial>();
        copy.CopyValues(source);
        copy.Texture.Target = texture;
        materials["rope:" + materialPath] = copy;
    }

    /// <summary>Replaces the texture of the material with the frames of the sheet laid out in equal cells.</summary>
    private static async Task<bool> RepackSheetAsync(IAssetProvider<Material> material, SpriteSheet sheet, Vmt vmt, Slot slot, string materialPath)
    {
        if (material is not UnlitMaterial unlit || !SledgeAssetCache.TryGetTextureByPath(vmt.GetString("$basetexture"), out VtfFile vtf))
        {
            ModLog.Info($"The uneven sprite sheet of {materialPath} could not be repacked, it is not played");
            return false;
        }

        await default(ToBackground);
        var image = vtf.GetBaseImage();
        byte[] atlas = SheetRepack.Copy(image.GetBgra32Data(), image.Width, image.Height, sheet, out int width, out int height);
        var bitmap = BitmapFactory.CreateBgra32(atlas, width, height, TextureFactory.GetColorProfile(TextureRole.Albedo), true, null);
        StaticTexture2D texture = await TextureFactory.AttachBitmapAsync(slot, bitmap);
        TextureFilterConfigurator.Apply(texture, vtf);
        unlit.Texture.Target = texture;
        ModLog.Info($"Sprite sheet of {materialPath} repacked into {sheet.Columns}x{sheet.Rows} equal cells");
        return true;
    }

    private static bool HasAlpha(Vmt vmt)
    {
        string texture = vmt.GetString("$basetexture");
        if (texture == null || !SledgeAssetCache.TryGetTextureByPath(texture, out VtfFile vtf))
        {
            return true;
        }

        byte[] pixels = vtf.GetBaseImage().GetBgra32Data();
        for (int i = 3; i < pixels.Length; i += 4)
        {
            if (pixels[i] < 255)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>
    /// Scales the texture to the part the grid of the sheet covers, so the cells of the animator match the frames. The
    /// grid starts at the top of the image, which is V = 1, so the unused strip is skipped with a vertical offset.
    /// </summary>
    private static void CropToSheet(IAssetProvider<Material> material, SpriteSheet sheet, string materialPath)
    {
        if (sheet == null || (sheet.UsedWidth >= 0.999f && sheet.UsedHeight >= 0.999f))
        {
            return;
        }

        if (material is not UnlitMaterial unlit)
        {
            ModLog.Info($"The sprite sheet of {materialPath} does not fill its texture, which only the unlit material is adjusted for; the frames drift");
            return;
        }

        float2 scale = unlit.TextureScale.Value, offset = unlit.TextureOffset.Value;
        unlit.TextureScale.Value = new float2(scale.x * sheet.UsedWidth, scale.y * sheet.UsedHeight);
        unlit.TextureOffset.Value = new float2(offset.x, offset.y + ((1f - sheet.UsedHeight) * scale.y));
    }

    /// <summary>
    /// The sprite sheet of a particle material: the sheet stored in the base texture, or else the frames of the texture
    /// laid out in a grid (then <c>FrameLayout</c> says how). Call after the textures of the material are loaded.
    /// </summary>
    private static (SpriteSheet Sheet, AtlasLayout? FrameLayout) FindSpriteSheet(Vmt vmt, ContentManager content)
    {
        string texture = vmt.GetString("$basetexture");
        if (texture == null)
        {
            return (null, null);
        }

        using (Stream stream = content.Open(ContentPath.Texture(texture)))
        {
            if (stream != null)
            {
                using var buffer = new MemoryStream();
                stream.CopyTo(buffer);
                SpriteSheet stored = SpriteSheet.Read(buffer.ToArray(), out string problem);
                if (problem != null)
                {
                    ModLog.Info($"The sprite sheet of {texture} is not used: {problem}");
                }

                if (stored != null)
                {
                    ModLog.Info($"Sprite sheet of {texture}: {stored.Columns}x{stored.Rows} grid, {stored.Sequences.Count} sequence(s)");
                    return (stored, null);
                }
            }
        }

        if (!SledgeAssetCache.TryGetTextureByPath(texture, out VtfFile vtf))
        {
            return (null, null);
        }

        AtlasLayout atlas = TextureFactory.GetAtlasLayout(vtf);
        if (!atlas.IsAtlas)
        {
            ModLog.Info($"No sprite sheet in {texture}: it has no usable sheet data, and one frame or 'Generate frame atlas' is off");
            return (null, null);
        }

        // The animator runs over every cell, so the frames are spread over all of them: no empty cell is shown.
        var filled = new AtlasLayout(atlas.Columns, atlas.Rows, atlas.Columns * atlas.Rows);
        ModLog.Info($"Sprite sheet from the {vtf.GetFrameCount()} frames of {texture}: {filled.Columns}x{filled.Rows} grid");
        return (SpriteSheet.Filled(filled.Columns, filled.Rows), filled);
    }
}
