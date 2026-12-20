using Sledge2Resonite.Dmx;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;

namespace Sledge2Resonite.Pcf;

/// <summary>
/// Reads particle files from disk into a <see cref="PcfStatistics"/> (stage 17b), for the dump tool. A folder is searched
/// for "*.pcf" files, subfolders included. A file that cannot be read is recorded as a failure and the scan goes on.
/// </summary>
internal static class PcfScan
{
    /// <summary>The .pcf files named by the paths: files as they are, folders expanded, sorted by path so the output is stable.</summary>
    public static IReadOnlyList<string> Expand(IEnumerable<string> paths)
    {
        var files = new List<string>();
        foreach (string path in paths)
        {
            if (Directory.Exists(path))
            {
                files.AddRange(Directory.EnumerateFiles(path, "*.pcf", SearchOption.AllDirectories));
            }
            else
            {
                files.Add(path);
            }
        }

        return files.Distinct(StringComparer.OrdinalIgnoreCase).OrderBy(f => f, StringComparer.OrdinalIgnoreCase).ToList();
    }

    /// <summary>Reads every file into <paramref name="statistics"/>; <paramref name="onFile"/> gets each file that was read, for a listing.</summary>
    public static void Run(IEnumerable<string> paths, PcfStatistics statistics, Action<string, PcfFile> onFile = null)
    {
        foreach (string path in Expand(paths))
        {
            try
            {
                PcfFile file = PcfFile.Read(File.ReadAllBytes(path));
                statistics.Add(Path.GetFileName(path), file);
                onFile?.Invoke(path, file);
            }
            catch (Exception ex) when (ex is DmxFormatException or IOException or UnauthorizedAccessException)
            {
                statistics.AddFailure(path, ex.Message);
            }
        }
    }
}
