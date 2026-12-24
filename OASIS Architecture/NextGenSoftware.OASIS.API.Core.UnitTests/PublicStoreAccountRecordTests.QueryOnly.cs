using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public sealed partial class PublicStoreAccountRecordTests
{
    [Theory]
    [MemberData(nameof(Paths))]
    public async Task AQueryOnlyStoreNeverGetsAccountSecrets(string mode, bool sync)
    {
        ProviderType enrolled = ProviderType.PostgreSQLOASIS;
        ProviderManager.DeclareQueryOnlyProviders(new[] { enrolled });
        try
        {
            using var rig = new Rig(mode, replicas: new[] { enrolled }, replicate: true,
                configure: (store, type) => store.As<IPrivateAccountStore>());

            var saved = await rig.SaveAsync(Create(), sync);
            _ = await rig.SaveAsync(Create(), sync, enrolled);

            Assert.False(saved.IsError, saved.Message);
            Assert.NotEmpty(rig.Received[enrolled]);
            Assert.All(rig.Received[enrolled], AssertNoSecrets);
            Assert.Contains(rig.Received[Main], received => received.Password == "hash");
        }
        finally
        {
            ProviderManager.DeclareQueryOnlyProviders(Array.Empty<ProviderType>());
        }
    }
}
