using MongoReplicaSetCoordinator.TestHarness;
using Xunit;

namespace MongoReplicaSetCoordinator.IntegrationTests;

public sealed class CoordinatorTests
{
    [Fact]
    public Task InitialisesARealReplicaSetAndReportsItsPrimary() => CoordinatorRun.RunAsync();
}
