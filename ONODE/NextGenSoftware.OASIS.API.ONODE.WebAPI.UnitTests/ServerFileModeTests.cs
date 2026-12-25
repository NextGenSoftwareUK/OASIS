using System.Reflection;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class ServerFileModeTests
{
    [Fact]
    public void TheWeb4HostUsesSharedHostFileMode()
    {
        try
        {
            Program.CreateHostBuilder(Array.Empty<string>());

            Assert.True(ServerFiles.IsServer);
            Assert.False(ServerFiles.CanUse(Path.Combine(AppContext.BaseDirectory, "callers-own-path.json")));
            Assert.Throws<UnauthorizedAccessException>(() => ServerFiles.Command("any"));
        }
        finally
        {
            // The mode is process-wide; put it back for the tests that run after this one.
            typeof(ServerFiles).GetMethod("UseLocalMode", BindingFlags.NonPublic | BindingFlags.Static)!.Invoke(null, null);
        }
    }
}
