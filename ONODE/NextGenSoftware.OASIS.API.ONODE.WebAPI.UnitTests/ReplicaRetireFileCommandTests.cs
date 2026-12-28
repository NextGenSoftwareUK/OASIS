using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.HyperDrive;

/// <summary>What the retire command refuses before it opens any store. The retirement itself is proven against real
/// stores in the integration tests and the harness.</summary>
public sealed class ReplicaRetireFileCommandTests
{
    [Theory]
    [InlineData("--cosmic-retire-replica-file", "id", "--apply")]
    [InlineData("--cosmic-retire-replica-file", "id", "--force", "8f0f7c1e-6a0e-4c55-9a53-3a4a3a2f7b10")]
    [InlineData("--cosmic-retire-replica-file", "id", "--apply", "not-an-id")]
    [InlineData("--cosmic-retire-replica-file", "id", "--apply", "00000000-0000-0000-0000-000000000000")]
    public async Task RefusesAnythingButTheExactArguments(params string[] args)
        => Assert.Equal(1, await ReplicaRetireFileCommand.RunAsync(args));
}
