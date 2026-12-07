// One HyperDrive sync exchange between two real ONET nodes on loopback TCP.
var (_, received) = await NextGenSoftware.OASIS.ONET.IntegrationTests.SyncOverTcp.ExchangeAsync();
Console.WriteLine(received.IsError ? received.Message : "checkpoint=" + received.Result.NextPullCheckpoint);
return received.IsError ? 1 : 0;
