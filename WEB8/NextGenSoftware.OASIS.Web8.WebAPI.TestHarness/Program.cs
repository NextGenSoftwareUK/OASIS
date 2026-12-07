var outcome = await NextGenSoftware.OASIS.Layers.HostTests.LayerHost.RunAsync("NextGenSoftware.OASIS.Web8.WebAPI", "/v1/mesh/nodes");
Console.WriteLine($"health={(int)outcome.Health} withoutKey={(int)outcome.WithoutKey} headers={outcome.SecurityHeaders}");
return outcome.Health == System.Net.HttpStatusCode.OK && outcome.WithoutKey == System.Net.HttpStatusCode.Unauthorized ? 0 : 1;
