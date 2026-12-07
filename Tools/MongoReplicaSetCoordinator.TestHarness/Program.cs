var outcome = await MongoReplicaSetCoordinator.IntegrationTests.InitThenPrimary.RunAsync();
Console.WriteLine($"init={outcome.InitExit} repeat={outcome.SecondInitExit} primaryPort={outcome.PrimaryPort}");
return outcome.InitExit == 0 && outcome.SecondInitExit == 0 && outcome.PrimaryPort == outcome.ExpectedPort ? 0 : 1;
