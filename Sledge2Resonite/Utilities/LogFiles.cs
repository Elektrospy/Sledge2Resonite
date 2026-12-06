using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;

namespace Sledge2Resonite.Utilities;

/// <summary>
/// The names of the daily log files (<c>Sledge2Resonite-2026-12-06.log</c>) and which of them are too old to keep. Without engine
/// types, so it is unit tested. The date is in the file name, so a file is old by its name and not by its last write time.
/// </summary>
internal static class LogFiles
{
    public const string Prefix = "Sledge2Resonite";
    public const string Extension = ".log";
    public const string DateFormat = "yyyy-MM-dd";

    /// <summary>The folder next to the mod DLL that holds the daily log files. The name says whose logs they are, since the folder of a mod DLL is shared with other mods.</summary>
    public const string FolderName = Prefix + "_logs";

    /// <summary>The log file of one day.</summary>
    public static string FileName(DateTime day) =>
        Prefix + "-" + day.ToString(DateFormat, CultureInfo.InvariantCulture) + Extension;

    /// <summary>The name that one single log file had before the files were split by day.</summary>
    public const string LegacyFileName = Prefix + Extension;

    /// <summary>The date of a daily log file name, false for any other name (other files are never touched).</summary>
    public static bool TryParseDate(string fileName, out DateTime day)
    {
        day = default;
        if (fileName == null)
        {
            return false;
        }

        string name = System.IO.Path.GetFileName(fileName);
        if (!name.StartsWith(Prefix + "-", StringComparison.Ordinal) || !name.EndsWith(Extension, StringComparison.Ordinal))
        {
            return false;
        }

        string text = name.Substring(Prefix.Length + 1, name.Length - Prefix.Length - 1 - Extension.Length);
        return DateTime.TryParseExact(text, DateFormat, CultureInfo.InvariantCulture, DateTimeStyles.None, out day);
    }

    /// <summary>
    /// True when a log of <paramref name="day"/> is older than the setting allows. <paramref name="keepDays"/> is the number of
    /// previous days kept besides today: 7 keeps today and the 7 days before it, 0 keeps only today, a negative number keeps everything.
    /// </summary>
    public static bool IsExpired(DateTime day, DateTime today, int keepDays) =>
        keepDays >= 0 && day.Date < today.Date.AddDays(-keepDays);

    /// <summary>The names (of those given) that are daily log files older than the setting allows. Other names are left out.</summary>
    public static List<string> ExpiredFiles(IEnumerable<string> fileNames, DateTime today, int keepDays) =>
        fileNames.Where(name => TryParseDate(name, out DateTime day) && IsExpired(day, today, keepDays)).ToList();
}
