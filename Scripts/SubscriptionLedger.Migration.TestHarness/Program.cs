var outcome = await SubscriptionLedger.Migration.IntegrationTests.SignThenApprove.RunAsync();
Console.WriteLine($"approved={outcome.Approved} tamperedRejected={outcome.TamperedRejected}");
return outcome.Approved && outcome.TamperedRejected ? 0 : 1;
