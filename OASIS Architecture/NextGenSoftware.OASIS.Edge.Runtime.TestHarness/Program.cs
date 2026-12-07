var outcome = await NextGenSoftware.OASIS.Edge.Runtime.IntegrationTests.SaveRestartSync.RunAsync();
Console.WriteLine($"delivered={outcome.Delivered.Length} accepted={outcome.Accepted} pending={outcome.PendingAfterSync}");
return outcome.Accepted == 1 && outcome.PendingAfterSync == 0 ? 0 : 1;
