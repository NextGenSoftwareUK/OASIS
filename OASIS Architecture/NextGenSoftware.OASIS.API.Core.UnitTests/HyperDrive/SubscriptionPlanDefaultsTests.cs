using System.Reflection;
using System.Runtime.CompilerServices;
using FluentAssertions;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

/// <summary>A node's own stores are never cut off by the plan its shipped DNA file carries.</summary>
public sealed class SubscriptionPlanDefaultsTests
{
    [Theory]
    [InlineData(ProviderType.MongoDBOASIS)] [InlineData(ProviderType.Neo4jOASIS)]
    [InlineData(ProviderType.PostgreSQLOASIS)] [InlineData(ProviderType.SQLLiteDBOASIS)]
    public void AnEmptyPlanAllowsTheStoreForReplicationAndFailover(ProviderType store)
    {
        // Replication and failover both ask this one filter; it reads nothing but the plan.
        var hyperDrive = (OASISHyperDrive)RuntimeHelpers.GetUninitializedObject(typeof(OASISHyperDrive));
        var allowed = typeof(OASISHyperDrive).GetMethod("IsProviderAllowedForSubscription",
            BindingFlags.Instance | BindingFlags.NonPublic)!;

        allowed.Invoke(hyperDrive, new object?[] { new EnumValue<ProviderType>(store), new SubscriptionConfig { PlanType = "" }, null })
            .Should().Be(true);
    }

    [Theory]
    [InlineData("OASIS Architecture/NextGenSoftware.OASIS.API.DNA/Default/OASIS_DNA.json")]
    [InlineData("STAR ODK/NextGenSoftware.OASIS.STAR.STARDNA/DNA/Default/OASIS_DNA.json")]
    [InlineData("STAR ODK/STAR OAPP DNA Templates/NextGenSoftware.OASIS.STAR.DNATemplates.OAPP.Console.NuGet/OASIS_DNA.json")]
    public void TheShippedFilesSetNoPlan(string file)
    {
        var folder = new DirectoryInfo(AppContext.BaseDirectory);
        while (folder != null && !File.Exists(Path.Combine(folder.FullName, "The OASIS.sln")))
            folder = folder.Parent;
        folder.Should().NotBeNull("the tests run from inside the repository");

        var dna = JObject.Parse(File.ReadAllText(Path.Combine(folder!.FullName, file)));

        ((string?)dna.SelectToken("OASIS.SubscriptionConfig.PlanType")).Should().BeEmpty();
    }
}
