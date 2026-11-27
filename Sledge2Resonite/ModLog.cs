using ResoniteModLoader;

namespace Sledge2Resonite;

/// <summary>
/// Single place for logging, so the rest of the code does not depend on the mod loader's API.
/// </summary>
internal static class ModLog
{
    public static void Debug(string message) => ResoniteMod.Debug(message);

    public static void Info(string message) => ResoniteMod.Msg(message);

    public static void Error(string message) => ResoniteMod.Error(message);
}
