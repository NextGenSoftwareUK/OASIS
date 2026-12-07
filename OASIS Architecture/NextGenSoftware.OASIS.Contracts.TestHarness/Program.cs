var outcome = await NextGenSoftware.OASIS.Contracts.IntegrationTests.ResultOverHttp.RunAsync();
var ok = outcome.FromSystemText.ErrorCode == "E42" && outcome.FromNewtonsoft.ErrorCode == "E42" && !outcome.Wire.Contains("server-only detail");
Console.WriteLine($"round-trip ok={ok}");
return ok ? 0 : 1;
