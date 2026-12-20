using Sledge2Resonite.Particles.Plan;
using Sledge2Resonite.Pcf;
using System;
using System.Linq;

// Prints the function counts of particle files and how much of them the importer maps.
// --list also prints every system of every file, and what the planner could not convert.
bool list = args.Contains("--list");
string[] paths = args.Where(a => a != "--list").ToArray();
if (paths.Length == 0)
{
    Console.Error.WriteLine("Usage: pcf-dump [--list] <file.pcf or folder>...");
    return 2;
}

var statistics = new PcfStatistics(ParticlePlanner.IsSupported);
PcfScan.Run(paths, statistics, (path, file) =>
{
    if (!list)
    {
        return;
    }

    Console.WriteLine($"== {path}");
    Console.Write(PcfDump.Describe(file));
    foreach (PcfSystem root in file.RootSystems())
    {
        foreach (string line in ParticleReport.DescribeAll(ParticlePlanner.PlanEffect(file, root)))
        {
            Console.WriteLine($"  {line}");
        }
    }
});

Console.Write(statistics.Describe());
return statistics.Files == 0 ? 1 : 0;
