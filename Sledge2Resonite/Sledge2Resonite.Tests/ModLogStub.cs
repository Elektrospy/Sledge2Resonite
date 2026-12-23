namespace Sledge2Resonite;

/// <summary>Stands in for the real logger, which depends on the mod loader.</summary>
internal static class ModLog
{
    public static void Debug(string message)
    {
        // This test stub intentionally does nothing because debug logging is not exercised by these tests.
    }

    public static void Info(string message)
    {
        // This test stub intentionally does nothing because info logging is not exercised by these tests.
    }

    public static void Error(string message)
    {
        // This test stub intentionally does nothing because error logging is not exercised by these tests.
    }
}
