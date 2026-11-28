using Sledge2Resonite.Utilities;
using System;
using System.Collections.Generic;
using System.IO;

namespace Sledge2Resonite.Importing;

/// <summary>
/// Finds the base material of a <c>patch</c> VMT next to the imported file, by locating the game folder
/// that contains "materials". Source stores include paths relative to the game folder
/// ("materials/models/foo.vmt"), but some content omits the "materials/" prefix or the extension.
/// </summary>
internal sealed class LooseVmtIncludeLoader
{
    private readonly string gameRoot;

    public LooseVmtIncludeLoader(string importedVmtPath)
    {
        TexturePathResolver.TryGetGameRoot(importedVmtPath, out gameRoot);
    }

    /// <summary>Returns the text of the included file, or null when it cannot be found or read.</summary>
    public string Load(string includePath)
    {
        if (gameRoot == null)
        {
            return null;
        }

        foreach (string candidate in GetCandidates(includePath))
        {
            if (!File.Exists(candidate))
            {
                continue;
            }

            try
            {
                return File.ReadAllText(candidate);
            }
            catch (Exception ex)
            {
                ModLog.Error($"Reading included material {candidate} failed: {ex.Message}");
            }
        }

        return null;
    }

    private IEnumerable<string> GetCandidates(string includePath)
    {
        string relative = includePath.Replace('\\', '/').TrimStart('/');
        if (!relative.EndsWith(".vmt", StringComparison.OrdinalIgnoreCase))
        {
            relative += ".vmt";
        }

        yield return $"{gameRoot}/{relative}";
        yield return $"{gameRoot}/materials/{relative}";
    }
}
