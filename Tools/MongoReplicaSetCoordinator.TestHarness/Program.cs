using MongoReplicaSetCoordinator.TestHarness;

try
{
    await CoordinatorRun.RunAsync();
    Console.WriteLine("PASS");
    return 0;
}
catch (Exception ex)
{
    Console.Error.WriteLine("FAIL " + ex.Message);
    return 1;
}
