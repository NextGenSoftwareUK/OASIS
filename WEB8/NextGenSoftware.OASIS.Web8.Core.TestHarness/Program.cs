var outcome = await NextGenSoftware.OASIS.Web8.Core.IntegrationTests.MeshStorage.RunAsync();
Console.WriteLine($"nodes={outcome.Nodes} hops={outcome.Route.Length}");
return outcome.Nodes == 3 && outcome.Route.Length == 3 ? 0 : 1;
