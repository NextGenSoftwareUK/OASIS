using EdgeReleaseInspector.UnitTests;

// Builds a complete release evidence set for each profile and runs the real EdgeReleaseInspector on it.
// Exit: 0 when both profiles are accepted, 1 otherwise. Signed: Tess (Claude).
var failed = false;
foreach (var profile in new[] { "SqliteMvp", "HoloEnabled" })
{
    using var fixture = new ReleaseFixture(AppContext.BaseDirectory).WriteEverything(profile);
    var (exit, _, err) = fixture.Run(profile);
    Console.WriteLine($"{profile}: exit {exit}, {Directory.GetFiles(fixture.Output).Length} files in the evidence directory");
    if (exit != 0) { Console.Error.WriteLine(err); failed = true; }
}
return failed ? 1 : 0;
