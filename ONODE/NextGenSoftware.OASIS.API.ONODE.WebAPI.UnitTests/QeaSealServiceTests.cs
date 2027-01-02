using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

// Swaps the process-wide OASISDNAManager.OASISDNA and OASIS_HERZID_QEA_SEED; shares the serial global-state collection.
[Collection("COSMIC hosted global state")]
public sealed class QeaSealServiceTests : IDisposable
{
    private readonly OASISDNA original = OASISDNAManager.OASISDNA;
    private readonly string originalEnv = Environment.GetEnvironmentVariable("OASIS_HERZID_QEA_SEED");
    private static readonly DateTime Joined = new(2026, 12, 14, 0, 0, 0, DateTimeKind.Utc);

    public QeaSealServiceTests()
    {
        OASISDNAManager.OASISDNA = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { Security = new SecuritySettings() } };
        Environment.SetEnvironmentVariable("OASIS_HERZID_QEA_SEED", null);
    }

    public void Dispose()
    {
        OASISDNAManager.OASISDNA = original;
        Environment.SetEnvironmentVariable("OASIS_HERZID_QEA_SEED", originalEnv);
    }

    [Fact]
    public async Task AnEmptySeedIsAClearErrorNotAFallback()
    {
        // A JWT secret is present: it must not be used in place of the seed.
        OASISDNAManager.OASISDNA.OASIS.Security.SecretKey = "jwt-secret-that-must-not-be-used";
        var service = new QeaSealService();

        Assert.False(service.IsConfigured);
        var compute = await Assert.ThrowsAsync<InvalidOperationException>(() => service.ComputeSealAsync(1, "GB", "3", Joined));
        Assert.Equal(QeaSealService.SeedMissingMessage, compute.Message);
        await Assert.ThrowsAsync<InvalidOperationException>(() => service.VerifySealAsync("GB0000001X", 1, "GB", "3", Joined));
    }

    [Fact]
    public void TheMissingSeedMessageNamesTheSettingsOnly()
    {
        Assert.Contains("OASIS.Security.HerzId.QeaPrivateSeed", QeaSealService.SeedMissingMessage);
        Assert.Contains("OASIS_HERZID_QEA_SEED", QeaSealService.SeedMissingMessage);
    }

    [Fact]
    public async Task TheDnaSeedProducesAStableVerifiableSeal()
    {
        OASISDNAManager.OASISDNA.OASIS.Security.HerzId.QeaPrivateSeed = "unit-test-seed";
        var service = new QeaSealService();

        Assert.True(service.IsConfigured);
        var seal = (await service.ComputeSealAsync(42, "GB", "369", Joined)).SealChar;
        Assert.Matches("^[0-9A-Z]$", seal);
        Assert.Equal(seal, (await service.ComputeSealAsync(42, "GB", "369", Joined)).SealChar);
        Assert.True(await service.VerifySealAsync("GB0000042" + seal, 42, "GB", "369", Joined));
    }

    [Fact]
    public async Task TheEnvironmentSeedTakesPriorityOverTheDna()
    {
        OASISDNAManager.OASISDNA.OASIS.Security.HerzId.QeaPrivateSeed = "dna-seed";
        var fromDna = await SealsFor(new QeaSealService());
        Environment.SetEnvironmentVariable("OASIS_HERZID_QEA_SEED", "environment-seed");
        var fromEnv = await SealsFor(new QeaSealService());

        // Across many inputs the two seeds must give a different seal sequence.
        Assert.NotEqual(fromDna, fromEnv);
    }

    private static async Task<string> SealsFor(QeaSealService service)
    {
        var seals = "";
        for (var n = 1; n <= 40; n++) seals += (await service.ComputeSealAsync(n, "GB", "3", Joined)).SealChar;
        return seals;
    }
}
