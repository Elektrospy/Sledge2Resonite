using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Runtime.Loader;

namespace Sledge2Resonite;

/// <summary>
/// Loads the libraries of the mod from rml_mods/Sledge2Resonite. The mod loader only reads the top folder of rml_mods, so
/// it does not take them for mods, and the runtime does not look there by itself.
/// </summary>
internal static class LibraryResolver
{
    private const string Folder = "Sledge2Resonite";

#pragma warning disable CA2255 // A mod is a library that has to set this up before any of its code needs a dependency.
    [ModuleInitializer]
#pragma warning restore CA2255
    internal static void Register() => AssemblyLoadContext.Default.Resolving += Resolve;

    private static Assembly Resolve(AssemblyLoadContext context, AssemblyName name)
    {
        string mods = Path.GetDirectoryName(typeof(LibraryResolver).Assembly.Location);
        if (string.IsNullOrEmpty(mods))
        {
            return null;
        }

        string path = Path.Combine(mods, Folder, name.Name + ".dll");
        return File.Exists(path) ? context.LoadFromAssemblyPath(path) : null;
    }
}
