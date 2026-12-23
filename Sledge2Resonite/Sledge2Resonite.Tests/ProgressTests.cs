using Sledge2Resonite.Importing;

namespace Sledge2Resonite.Tests;

internal static class ProgressTests
{
    private const string Saving = "Saving";

    public static void Register()
    {
        TestRunner.Add("Progress: a phase maps its own range onto the whole file and clamps", () =>
        {
            var phase = new ProgressPhase(0.1f, 0.8f);
            Assert.Equal(0.1f, phase.Map(0f), "start");
            Assert.Equal(0.8f, phase.Map(1f), "end");
            Assert.Equal(0.8f, phase.Map(5f), "above");
            Assert.Equal(0.1f, phase.Map(-1f), "below");
            Assert.Floats([0.45f], [phase.Map(0.5f)], "middle");
        });

        TestRunner.Add("Progress: steps of a phase", () =>
        {
            var phase = new ProgressPhase(0f, 1f);
            Assert.Equal(0f, phase.Step(0, 4), "none");
            Assert.Equal(0.5f, phase.Step(2, 4), "half");
            Assert.Equal(1f, phase.Step(4, 4), "all");
            Assert.Equal(1f, phase.Step(0, 0), "an empty phase is complete");
        });

        TestRunner.Add("Progress: the phases follow each other without gaps and fill the bar", () =>
        {
            Assert.Equal(0f, ImportPhases.Load.Start, "starts at 0");
            Assert.Equal(ImportPhases.Load.End, ImportPhases.Textures.Start, "load to textures");
            Assert.Equal(ImportPhases.Textures.End, ImportPhases.Maps.Start, "textures to maps");
            Assert.Equal(ImportPhases.Maps.End, ImportPhases.Finish.Start, "maps to finish");
            Assert.Equal(1f, ImportPhases.Finish.End, "ends at 1");
        });

        TestRunner.Add("Progress: the detail names the file of a batch only when there are several", () =>
        {
            Assert.Equal(Saving, ImportProgressText.Describe(Saving, 0, 1), "single");
            Assert.Equal("Saving (2/3)", ImportProgressText.Describe(Saving, 1, 3), "batch");
            Assert.Equal(string.Empty, ImportProgressText.Describe(null, 0, 1), "no detail");
        });
    }
}
