using Sledge2Resonite.Materials;

namespace Sledge2Resonite.Tests;

internal static class AnimationModeTests
{
    public static void Register()
    {
        TestRunner.Add("Animation mode: the setting is read ignoring case and spaces, anything else is auto", () =>
        {
            Assert.Equal(AnimationMode.Atlas, AnimationModes.Parse("atlas"));
            Assert.Equal(AnimationMode.Frames, AnimationModes.Parse(" Frames "));
            Assert.Equal(AnimationMode.Auto, AnimationModes.Parse("auto"));
            Assert.Equal(AnimationMode.Auto, AnimationModes.Parse("nonsense"));
            Assert.Equal(AnimationMode.Auto, AnimationModes.Parse(null));
            Assert.Equal(AnimationMode.Auto, AnimationModes.Parse("7"), "a number is not a mode");
        });

        TestRunner.Add("Animation mode: auto plays surfaces as frames and sprites as a sprite sheet", () =>
        {
            Assert.True(AnimationModes.UseFrames(AnimationMode.Auto, isSurface: true));
            Assert.False(AnimationModes.UseFrames(AnimationMode.Auto, isSurface: false));
        });

        TestRunner.Add("Animation mode: atlas and frames override the kind of material", () =>
        {
            Assert.False(AnimationModes.UseFrames(AnimationMode.Atlas, isSurface: true));
            Assert.True(AnimationModes.UseFrames(AnimationMode.Frames, isSurface: false));
        });
    }
}
