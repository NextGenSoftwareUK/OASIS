using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.OASISBootLoader;
using Xunit;

namespace NextGenSoftware.OASIS.OASISBootLoader.UnitTests;

/// <summary>
/// OASIS_DNA_PATH is the documented way to run from a read-only install with a writable DNA copy, so both boot paths
/// must load it. The async boot used to ignore it. Same collection as the boot tests because the variable is process-wide.
/// </summary>
[Collection("BootLoader registration state")]
public class BootDnaPathTests
{
    [Fact]
    public void OASIS_DNA_PATH_names_the_file_to_boot_from()
    {
        string previous = Environment.GetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable);
        string configured = Path.Combine(Path.GetTempPath(), $"oasis-user-dna-{Guid.NewGuid():N}", "OASIS_DNA.json");
        try
        {
            Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable, configured);
            Assert.Equal(configured, OASISBootLoader.ResolveBootDNAPath("DNA/OASIS_DNA.json"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable, previous);
        }
    }

    [Fact]
    public void Without_OASIS_DNA_PATH_the_app_folder_DNA_is_used()
    {
        string previous = Environment.GetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable);
        try
        {
            Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable, null);
            Assert.Equal(Path.Combine(AppContext.BaseDirectory, "DNA/OASIS_DNA.json"), OASISBootLoader.ResolveBootDNAPath("DNA/OASIS_DNA.json"));
        }
        finally
        {
            Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable, previous);
        }
    }

    [Fact]
    public async Task The_async_boot_loads_the_file_named_by_OASIS_DNA_PATH()
    {
        Assert.False(OASISBootLoader.IsOASISBooted);
        string previous = Environment.GetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable);
        string configured = Path.Combine(Path.GetTempPath(), $"oasis-missing-user-dna-{Guid.NewGuid():N}.json");
        try
        {
            Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable, configured);

            // The app's own DNA path is ignored: the error names the configured file, which does not exist.
            var result = await OASISBootLoader.BootOASISAsync("DNA/OASIS_DNA.json", activateDefaultStorageProvider: false);

            Assert.True(result.IsError);
            Assert.Contains(configured, result.Message);
            Assert.False(OASISBootLoader.IsOASISBooted);
        }
        finally
        {
            Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAPathEnvironmentVariable, previous);
        }
    }
}
