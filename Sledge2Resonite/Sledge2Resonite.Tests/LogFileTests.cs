using Sledge2Resonite.Utilities;
using System;
using System.Linq;

namespace Sledge2Resonite.Tests;

internal static class LogFileTests
{
    private const string LogName20261206 = "Sledge2Resonite-2026-12-06.log";

    private static readonly DateTime Today = new(2026, 12, 6, 15, 30, 0);

    public static void Register()
    {
        TestRunner.Add("Log files: a day gives a file name with the date, and the name parses back", () =>
        {
            Assert.Equal(LogName20261206, LogFiles.FileName(Today));
            Assert.True(LogFiles.TryParseDate(LogName20261206, out DateTime day), "parses");
            Assert.Equal(new DateTime(2026, 12, 6), day);
            Assert.True(LogFiles.TryParseDate("/some/folder/Sledge2Resonite-2026-01-31.log", out _), "with a path");
        });

        TestRunner.Add("Log files: the folder name says whose logs they are", () =>
        {
            Assert.Equal("Sledge2Resonite_logs", LogFiles.FolderName);
        });

        TestRunner.Add("Log files: other names are not daily log files", () =>
        {
            Assert.False(LogFiles.TryParseDate("Sledge2Resonite.log", out _), "the old single file");
            Assert.False(LogFiles.TryParseDate("Sledge2Resonite-2026-13-40.log", out _), "not a date");
            Assert.False(LogFiles.TryParseDate("Sledge2Resonite-2026-12-06.txt", out _), "other extension");
            Assert.False(LogFiles.TryParseDate("Other-2026-12-06.log", out _), "other prefix");
            Assert.False(LogFiles.TryParseDate(null, out _), "null");
        });

        TestRunner.Add("Log files: keeping N days keeps today and the N days before it", () =>
        {
            Assert.False(LogFiles.IsExpired(new DateTime(2026, 12, 6), Today, 7), "today");
            Assert.False(LogFiles.IsExpired(new DateTime(2026, 11, 29), Today, 7), "7 days ago is kept");
            Assert.True(LogFiles.IsExpired(new DateTime(2026, 11, 28), Today, 7), "8 days ago goes");
            Assert.False(LogFiles.IsExpired(new DateTime(2026, 12, 6), Today, 0), "0 keeps today");
            Assert.True(LogFiles.IsExpired(new DateTime(2026, 12, 5), Today, 0), "0 drops yesterday");
        });

        TestRunner.Add("Log files: a negative setting never deletes, the time of day does not matter", () =>
        {
            Assert.False(LogFiles.IsExpired(new DateTime(2001, 1, 1), Today, -1), "negative keeps everything");
            Assert.False(LogFiles.IsExpired(new DateTime(2026, 11, 29, 23, 59, 0), new DateTime(2026, 12, 6, 0, 1, 0), 7), "late the evening of the last day");
        });

        TestRunner.Add("Log files: only old daily files are listed for deletion, other files are never touched", () =>
        {
            string[] names =
            {
                LogName20261206, "Sledge2Resonite-2026-12-01.log", "Sledge2Resonite-2026-11-20.log",
                "Sledge2Resonite-2025-01-01.log", "Sledge2Resonite.log", "Sledge2Resonite.dll", "notes.log",
            };

            Assert.Equal("Sledge2Resonite-2026-11-20.log,Sledge2Resonite-2025-01-01.log", string.Join(",", LogFiles.ExpiredFiles(names, Today, 7)));
            Assert.Equal(0, LogFiles.ExpiredFiles(names, Today, -1).Count);
            Assert.Equal(3, LogFiles.ExpiredFiles(names, Today, 0).Count);
        });
    }
}
