using Sledge2Resonite.Pcf;
using static Sledge2Resonite.Tests.TestRunner;

namespace Sledge2Resonite.Tests;

internal static class PcfDialogTests
{
    public static void Register()
    {
        TestRunner.Add("pcf dialog: only several effects are asked about, and only when switched on", () =>
        {
            Assert.Equal(false, PcfDialogRules.NeedsDialog(0, true));
            Assert.Equal(false, PcfDialogRules.NeedsDialog(1, true));
            Assert.Equal(true, PcfDialogRules.NeedsDialog(2, true));
            Assert.Equal(false, PcfDialogRules.NeedsDialog(2, false));
        });

        TestRunner.Add("pcf dialog: the limit ticks the first ones", () =>
        {
            Assert.Equal(true, PcfDialogRules.StartsTicked(29, 30));
            Assert.Equal(false, PcfDialogRules.StartsTicked(30, 30));
            Assert.Equal(true, PcfDialogRules.StartsTicked(500, 0));
        });
    }
}
