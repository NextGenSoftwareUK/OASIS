using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;

/// <summary>Sign-in relies on this code to answer an unknown account like a wrong password.</summary>
[TestClass]
[DoNotParallelize]
public class Neo4jAvatarNotFoundTests
{
    [TestMethod]
    public async Task UnknownAvatar_IsReportedAsRecordNotFound()
    {
        var provider = Neo4jOASISTestFactory.CreateFromEnvironment();
        try
        {
            var activated = await provider.ActivateProviderAsync();
            Assert.IsFalse(activated.IsError, activated.Message);

            var unknown = "nobody-" + Guid.NewGuid().ToString("N");

            foreach (var result in new[]
            {
                await provider.LoadAvatarByUsernameAsync(unknown),
                provider.LoadAvatarByUsername(unknown),
                await provider.LoadAvatarByEmailAsync(unknown + "@example.invalid"),
                provider.LoadAvatarByEmail(unknown + "@example.invalid")
            })
            {
                Assert.IsNull(result.Result, result.Message);
                Assert.AreEqual(OASISResultErrorCodes.RecordNotFound, result.ErrorCode, result.Message);
            }
        }
        finally { await provider.DeActivateProviderAsync(); }
    }
}
