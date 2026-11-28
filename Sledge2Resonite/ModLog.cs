using ResoniteModLoader;
using System;
using System.IO;
using System.Threading;

namespace Sledge2Resonite;

/// <summary>
/// Single place for logging, so the rest of the code does not depend on the mod loader's API.
/// Every line is also appended to Sledge2Resonite.log next to the mod DLL and written to disk
/// immediately, so the trail survives a hang or crash where Resonite's own log is lost.
/// </summary>
internal static class ModLog
{
    private static readonly object FileLock = new();
    private static readonly string FilePath = ResolveFilePath();

    public static void Debug(string message)
    {
        WriteFile("DEBUG", message);
        ResoniteMod.Debug(message);
    }

    public static void Info(string message)
    {
        WriteFile("INFO", message);
        ResoniteMod.Msg(message);
    }

    public static void Error(string message)
    {
        WriteFile("ERROR", message);
        ResoniteMod.Error(message);
    }

    private static string ResolveFilePath()
    {
        try
        {
            string directory = Path.GetDirectoryName(typeof(ModLog).Assembly.Location);
            return string.IsNullOrEmpty(directory) ? null : Path.Combine(directory, "Sledge2Resonite.log");
        }
        catch
        {
            return null;
        }
    }

    private static void WriteFile(string level, string message)
    {
        if (FilePath == null)
        {
            return;
        }

        try
        {
            lock (FileLock)
            {
                File.AppendAllText(FilePath,
                    $"{DateTime.Now:HH:mm:ss.fff} [{level}] [thread {Thread.CurrentThread.ManagedThreadId}] {message}{Environment.NewLine}");
            }
        }
        catch
        {
            // Logging must never break an import.
        }
    }
}
