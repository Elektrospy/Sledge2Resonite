using ResoniteModLoader;
using Sledge2Resonite.Utilities;
using System;
using System.IO;
using System.Linq;
using System.Threading;

namespace Sledge2Resonite;

/// <summary>
/// Single place for logging, so the rest of the code does not depend on the mod loader's API.
/// Every line is also appended to a log file in the folder <c>Sledge2Resonite_logs</c> next to the mod DLL, one file a day
/// (<c>Sledge2Resonite-2026-12-06.log</c>), and
/// written to disk immediately, so the trail survives a hang or crash where Resonite's own log is lost. Every line starts with the
/// date and the time. Files older than the setting <c>logKeepDays</c> are deleted when the mod starts and when the day changes.
/// </summary>
internal static class ModLog
{
    // Plain object so this compiles against both the net11.0 mod target and the net8.0 engine check.
    private static readonly object FileLock = new();
    private static readonly string LogDirectory = ResolveDirectory();
    private static readonly string LogFolder = LogDirectory == null ? null : Path.Combine(LogDirectory, LogFiles.FolderName);
    private static DateTime _lastCleanup = DateTime.MinValue;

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

    /// <summary>
    /// Deletes the log files that are older than <c>logKeepDays</c> days: in the log folder, and also the daily files and the old
    /// single <c>Sledge2Resonite.log</c> (by its last write time) that earlier versions left next to the mod DLL.
    /// Call it once the configuration is available. It runs at most once a day and never throws.
    /// </summary>
    public static void CleanUpOldFiles()
    {
        if (LogDirectory == null)
        {
            return;
        }

        try
        {
            lock (FileLock)
            {
                CleanUpOldFilesLocked();
            }
        }
        catch
        {
            // Logging must never break an import.
        }
    }

    private static void CleanUpOldFilesLocked()
    {
        DateTime today = DateTime.Now.Date;
        if (_lastCleanup == today)
        {
            return;
        }

        _lastCleanup = today;
        int keepDays = ModSettings.LogKeepDays;
        if (keepDays < 0)
        {
            return;
        }

        int removed = 0;
        foreach (string folder in new[] { LogFolder, LogDirectory })
        {
            removed += DeleteExpiredLogFiles(folder, today, keepDays);
        }

        string legacy = Path.Combine(LogDirectory, LogFiles.LegacyFileName);
        if (File.Exists(legacy) && LogFiles.IsExpired(File.GetLastWriteTime(legacy), today, keepDays))
        {
            removed += TryDelete(legacy) ? 1 : 0;
        }

        if (removed > 0)
        {
            AppendLine("INFO", $"Deleted {removed} log file(s) older than {keepDays} day(s) (setting logKeepDays)");
        }
    }

    private static int DeleteExpiredLogFiles(string folder, DateTime today, int keepDays)
    {
        if (!System.IO.Directory.Exists(folder))
        {
            return 0;
        }

        int removed = 0;
        string[] names = new DirectoryInfo(folder).GetFiles(LogFiles.Prefix + "*" + LogFiles.Extension).Select(f => f.Name).ToArray();
        foreach (string name in LogFiles.ExpiredFiles(names, today, keepDays))
        {
            removed += TryDelete(Path.Combine(folder, name)) ? 1 : 0;
        }

        return removed;
    }

    private static bool TryDelete(string path)
    {
        try
        {
            File.Delete(path);
            return true;
        }
        catch
        {
            return false;
        }
    }

    private static string ResolveDirectory()
    {
        try
        {
            string directory = Path.GetDirectoryName(typeof(ModLog).Assembly.Location);
            return string.IsNullOrEmpty(directory) ? null : directory;
        }
        catch
        {
            return null;
        }
    }

    private static void WriteFile(string level, string message)
    {
        if (LogDirectory == null)
        {
            return;
        }

        try
        {
            lock (FileLock)
            {
                AppendLine(level, message);
            }
        }
        catch
        {
            // Logging must never break an import.
        }

        // The first line of a new day, in a session that runs through midnight, also removes the files that just became too old.
        if (_lastCleanup != DateTime.MinValue && _lastCleanup != DateTime.Now.Date)
        {
            CleanUpOldFiles();
        }
    }

    /// <summary>Appends one line to the file of today. The caller holds the lock.</summary>
    private static void AppendLine(string level, string message)
    {
        DateTime now = DateTime.Now;
        System.IO.Directory.CreateDirectory(LogFolder);
        File.AppendAllText(Path.Combine(LogFolder, LogFiles.FileName(now)),
            $"{now:yyyy-MM-dd HH:mm:ss.fff} [{level}] [thread {Thread.CurrentThread.ManagedThreadId}] {message}{Environment.NewLine}");
    }
}
