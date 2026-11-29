using FrooxEngine;
using Sledge2Resonite.Valve;
using System.Threading.Tasks;

namespace Sledge2Resonite.Materials;

/// <summary>
/// The step every converter ends with: texture animation, then scrolling, then static transforms. Each one
/// skips what an earlier one already drives, so the order matters and is kept in one place.
/// </summary>
internal static class TextureProxies
{
    public static async Task ApplyAsync(Slot slot, Vmt material, Component target, AnimatedTextureProxy animated)
    {
        (bool mainAnimated, bool detailAnimated) = await animated.ApplyAsync(slot, target);
        (bool mainScrolled, bool detailScrolled) = await TextureScroll.ApplyAsync(slot, material, target, mainAnimated, detailAnimated);
        await StaticTextureTransform.ApplyAsync(
            material, target, mainAnimated, mainAnimated || mainScrolled, detailAnimated, detailAnimated || detailScrolled);
    }
}
