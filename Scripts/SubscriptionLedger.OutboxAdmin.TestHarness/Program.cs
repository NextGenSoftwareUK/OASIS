var outcome = await SubscriptionLedger.OutboxAdmin.IntegrationTests.RequeueByProcess.RunAsync();
Console.WriteLine($"exit={outcome.Exit} state={outcome.State} actorRecorded={outcome.ActorRecorded}");
return outcome.Exit == 0 && outcome.State == "pending" && outcome.ActorRecorded ? 0 : 1;
