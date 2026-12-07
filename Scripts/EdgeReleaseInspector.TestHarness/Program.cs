var outcome = await EdgeReleaseInspector.IntegrationTests.InspectRealAssemblies.RunAsync();
var ok = outcome.EdgeMembers > 0 && outcome.ExitCode != 0 && outcome.Errors.Contains("missing required NuGet packages") && !outcome.WroteAcceptance;
Console.WriteLine($"full={outcome.FullMembers} edge={outcome.EdgeMembers} refused={ok}");
return ok ? 0 : 1;
