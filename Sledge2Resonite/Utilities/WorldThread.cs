using Elements.Core;
using FrooxEngine;
using System;
using System.Threading.Tasks;

namespace Sledge2Resonite.Utilities;

internal static class WorldThread
{
    /// <summary>
    /// Runs <paramref name="action"/> on the world thread (required for changing components)
    /// and returns to the background thread afterwards.
    /// </summary>
    public static async Task RunAsync(Action action)
    {
        await default(ToWorld);
        action();
        await default(ToBackground);
    }
}
