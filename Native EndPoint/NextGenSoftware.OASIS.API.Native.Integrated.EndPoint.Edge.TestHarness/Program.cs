// Save offline through the Edge native endpoint, then sync over HTTP to a loopback server.
var outcome = await NextGenSoftware.OASIS.API.Native.Integrated.EndPoint.Edge.IntegrationTests.OfflineSaveThenSync.RunAsync();
Console.WriteLine($"delivered={outcome.Delivered.Length} accepted={outcome.Accepted} path={outcome.RequestPath}");
return outcome.Accepted == 1 ? 0 : 1;
