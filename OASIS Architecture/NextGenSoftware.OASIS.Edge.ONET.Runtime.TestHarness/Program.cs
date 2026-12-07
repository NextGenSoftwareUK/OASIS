// The Edge ONET runtime synchronizing with a host node over real TCP on loopback.
var (started, exchanges, bindings) = await NextGenSoftware.OASIS.Edge.ONET.Runtime.IntegrationTests.EdgeSyncOverTcp.RunAsync();
Console.WriteLine(started.IsError ? started.Message : $"synchronized: exchanges={exchanges} bindings={bindings}");
return started.IsError ? 1 : 0;
