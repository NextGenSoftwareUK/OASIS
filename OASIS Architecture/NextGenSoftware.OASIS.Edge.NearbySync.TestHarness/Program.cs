// Sync an Edge runtime outbox through a paired nearby gateway over TCP.
var outcome = await NextGenSoftware.OASIS.Edge.NearbySync.IntegrationTests.GatewaySyncOverTcp.RunAsync();
Console.WriteLine($"gatewayReceived={outcome.GatewayReceived.Length} accepted={outcome.Accepted} resent={outcome.SentOnSecondCycle}");
return outcome.Accepted == 1 && outcome.SentOnSecondCycle == 0 ? 0 : 1;
