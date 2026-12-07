var outcome = await NextGenSoftware.OASIS.Web7.Core.IntegrationTests.SymbiosisStorage.RunAsync();
Console.WriteLine($"consentRefused={outcome.ConsentRefused} readBack={outcome.SessionReadBack} joined={outcome.Joined}");
return outcome.ConsentRefused && outcome.SessionReadBack && outcome.Joined ? 0 : 1;
