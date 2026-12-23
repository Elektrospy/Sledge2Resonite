using FrooxEngine;
using HarmonyLib;
using Sledge2Resonite.Importing;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;

namespace Sledge2Resonite.Patches;

/// <summary>
/// Intercepts Resonite's import pipeline and routes Source engine assets to <see cref="SledgeImporter"/>.
/// <para>
/// <c>UniversalImporter.ImportTask</c> is a runtime-async method on .NET 11 and Harmony refuses to
/// patch those. So instead of patching it directly, every other method of <see cref="UniversalImporter"/>
/// that takes the file list and returns <see cref="Task"/> or <c>void</c> is patched, found by reflection.
/// Methods Harmony cannot patch are logged and skipped.
/// </para>
/// </summary>
internal static class UniversalImporterPatch
{
    private static readonly string[] SledgeExtensions = [".vtf", ".vmt", ".raw", ".pcf"];

    public static void Apply(Harmony harmony)
    {
        const BindingFlags flags = BindingFlags.Public | BindingFlags.NonPublic |
                                   BindingFlags.Static | BindingFlags.Instance | BindingFlags.DeclaredOnly;

        HarmonyMethod taskPrefix = new(typeof(UniversalImporterPatch), nameof(PrefixTask));
        HarmonyMethod voidPrefix = new(typeof(UniversalImporterPatch), nameof(PrefixVoid));
        int patched = 0;

        foreach (MethodInfo method in typeof(UniversalImporter).GetMethods(flags))
        {
            if (method.Name == "ImportTask" || method.IsAbstract || method.IsGenericMethodDefinition)
            {
                continue;
            }

            if (method.Name.Contains('<') || !method.GetParameters().Any(IsFileList))
            {
                continue;
            }

            bool returnsTask = method.ReturnType == typeof(Task);
            if (!returnsTask && method.ReturnType != typeof(void))
            {
                continue;
            }

            try
            {
                harmony.Patch(method, prefix: returnsTask ? taskPrefix : voidPrefix);
                patched++;
                ModLog.Info($"Patched UniversalImporter.{method}");
            }
            catch (Exception ex)
            {
                ModLog.Error($"Could not patch UniversalImporter.{method}: {ex.Message}");
            }
        }

        if (patched == 0)
        {
            ModLog.Error("No UniversalImporter method could be patched. Dropped vtf, vmt, raw and pcf files will not be converted. " +
                         "Candidates were:\n" + string.Join("\n", typeof(UniversalImporter).GetMethods(flags).Select(m => m.ToString())));
        }
    }

    private static bool IsFileList(ParameterInfo parameter) =>
        parameter.ParameterType == typeof(IEnumerable<string>);

    private static bool PrefixTask(object[] __args, ref Task __result)
    {
        Task sledgeTask = HandleArgs(__args, out bool runOriginal);
        if (sledgeTask != null && !runOriginal)
        {
            __result = sledgeTask;
        }

        return runOriginal;
    }

    private static bool PrefixVoid(object[] __args)
    {
        HandleArgs(__args, out bool runOriginal);
        return runOriginal;
    }

    /// <summary>
    /// Starts the Sledge import for any vtf, vmt, raw or pcf files and removes them from the argument list so the
    /// original importer does not also spawn them as raw files.
    /// </summary>
    private static Task HandleArgs(object[] args, out bool runOriginal)
    {
        runOriginal = true;

        int index = Array.FindIndex(args, a => a is IEnumerable<string>);
        if (index < 0)
        {
            return Task.CompletedTask;
        }

        ModLog.Info("Import hook called");
        List<string> all = ((IEnumerable<string>)args[index]).ToList();
        List<string> sledgeFiles = all.Where(IsSledgeAsset).ToList();
        if (sledgeFiles.Count == 0)
        {
            return Task.CompletedTask;
        }

        ModLog.Info($"Importing {sledgeFiles.Count} sledge asset(s)");

        // The importer awaits ToWorld, which only works inside a world coroutine, so start it on the
        // target world's coroutine manager instead of calling it from plain code.
        World world = args.OfType<World>().FirstOrDefault() ?? Engine.Current.WorldManager.FocusedWorld;
        Task task = world.Coroutines.StartTask(() => SledgeImporter.ImportAsync(sledgeFiles));

        List<string> rest = all.Except(sledgeFiles).ToList();
        if (rest.Count == 0)
        {
            runOriginal = false;
        }
        else
        {
            args[index] = rest;
        }

        return task;
    }

    private static bool IsSledgeAsset(string path) =>
        SledgeExtensions.Any(extension => path.EndsWith(extension, StringComparison.OrdinalIgnoreCase));
}
