// Send through the Edge runtime outbox, sync over HTTP from a loopback server, reload from disk.
var outcome = await NextGenSoftware.OASIS.Edge.Messaging.IntegrationTests.MessagingEndToEnd.RunAsync();
Console.WriteLine($"sent={outcome.SentState} new={outcome.NewFromServer} reloaded={string.Join(",", outcome.ReloadedContents)}");
return outcome.ReloadedContents.Length == 2 ? 0 : 1;
