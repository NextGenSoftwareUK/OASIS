using Microsoft.VisualStudio.TestTools.UnitTesting;
using Provider = global::NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.LocalFileOASIS;

namespace NextGenSoftware.OASIS.API.Providers.LocalFileOASIS.UnitTests;

/// <summary>"No such avatar" may only be said when every stored avatar file was read.</summary>
[TestClass]
public class AvatarLookupAbsenceTests
{
    [TestMethod]
    public async Task AnAvatarFileThatCannotBeReadMakesTheLookupFail()
    {
        var directory = Directory.CreateTempSubdirectory("oasis-localfile-absence-");
        try
        {
            var provider = new Provider(Path.Combine(directory.FullName, "wallets.json"), directory.FullName);
            Assert.IsFalse((await provider.ActivateProviderAsync()).IsError);

            var absent = await provider.LoadAvatarByEmailAsync("nobody@example.test");
            Assert.IsFalse(absent.IsError, absent.Message);
            Assert.IsNull(absent.Result);

            var avatars = Directory.EnumerateDirectories(directory.FullName, "*avatar*", SearchOption.AllDirectories)
                .Single(path => !path.Contains("detail", StringComparison.OrdinalIgnoreCase));
            using var locked = new FileStream(Path.Combine(avatars, "locked.json"), FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);

            Assert.IsTrue((await provider.LoadAvatarByEmailAsync("nobody@example.test")).IsError);
            Assert.IsTrue((await provider.LoadAvatarByUsernameAsync("nobody")).IsError);
        }
        finally { directory.Delete(true); }
    }
}
