using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Boot=NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

[Collection("COSMIC hosted global state")]
public class PrivateStorageRegistrationTests
{
    [Fact]
    public void PolkadotPublicRegistrationUsesShippingProviderWithoutWritableSettings()
    {
        const ProviderType type = ProviderType.PolkadotOASIS;
        var manager = ProviderManager.Instance;
        var prior = manager.IsProviderRegistered(type) ? manager.GetProvider(type) : null;
        var priorDna = Boot.OASISDNA;
        try
        {
            if (prior != null) manager.UnRegisterProvider(type);
            Boot.OASISDNA = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
                { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy, StorageProviders = new StorageProviderSettings() } };
            var blockHashes = new[] { "0x" + 1.ToString("x64") };
            var catalogue = System.Text.Json.JsonSerializer.Serialize(new
            {
                schema = 1, rpcUrl = "https://rpc.example.invalid/",
                genesisHash = NextGenSoftware.OASIS.API.Providers.PolkadotOASIS.PolkadotPublicHeaderMetadataSource.Genesis,
                blockHashes, sourceOwner = Guid.NewGuid()
            });
            var method = typeof(Boot).GetMethod("RegisterProviderInternal", BindingFlags.NonPublic | BindingFlags.Static)!;
            var result = (OASISResult<IOASISStorageProvider>)method.Invoke(null,
                new object?[] { type, null, false, catalogue })!;
            Assert.False(result.IsError, result.Message);
            var provider = Assert.IsType<NextGenSoftware.OASIS.API.Providers.PolkadotOASIS.PolkadotOASIS>(result.Result);
            Assert.Same(provider, manager.GetProvider(type));
            const string metadataKey = NextGenSoftware.OASIS.API.Providers.PolkadotOASIS.PolkadotPublicHeaderMetadataSource.AddressMetadata;
            var lookup = CosmicQuery<Holon>.Create()
                .Where(holon => blockHashes.Contains(CosmicQueryMetadata.Value<string>(holon, metadataKey)));
            Assert.False(lookup.IsError, lookup.Message);
            Assert.True(provider.QueryCapabilities.UsesStringMetadataLookup(lookup.Result));
            var admission = provider.QueryCapabilities.Admit(lookup.Result);
            Assert.False(admission.IsError, admission.Message);
            Assert.False(provider.IsQuerySourceActivated);
            Assert.False(provider.IsProviderActivated);
        }
        finally
        {
            if (manager.IsProviderRegistered(type))
            {
                var created = manager.GetProvider(type);
                manager.UnRegisterProvider(type);
                (created as IDisposable)?.Dispose();
            }
            if (prior != null) manager.RegisterProvider(prior);
            Boot.OASISDNA = priorDna;
        }
    }

    [Theory]
    [InlineData(ProviderType.CosmosBlockChainOASIS)] [InlineData(ProviderType.SuiOASIS)]
    public async Task CreatedProviderRetainsRegisteredKeyReferenceAfterDnaChanges(ProviderType type)
    {
        const string originalName="OASIS_TEST_MISSING_REGISTERED_PRIVATE_KEY";
        const string replacementName="OASIS_TEST_REPLACEMENT_PRIVATE_KEY";
        var originalValue=Environment.GetEnvironmentVariable(originalName);
        var replacementValue=Environment.GetEnvironmentVariable(replacementName);
        var priorDna=Boot.OASISDNA;
        var manager=ProviderManager.Instance;
        var priorProvider=manager.IsProviderRegistered(type)?manager.GetProvider(type):null;
        IOASISStorageProvider? created=null;
        try {
            Environment.SetEnvironmentVariable(originalName,null);
            Environment.SetEnvironmentVariable(replacementName,Convert.ToBase64String(new byte[32]));
            if(priorProvider!=null)manager.UnRegisterProvider(type);
            var settings=new StorageProviderSettings();
            settings.CosmosBlockChainOASIS=new CosmosBlockChainOASISProviderSettings { RpcEndpoint="http://127.0.0.1:1",StorageEncryptionKeyEnvironmentVariable=originalName };
            settings.SuiOASIS=new SuiOASISProviderSettings { RpcEndpoint="http://127.0.0.1:1",StorageEncryptionKeyEnvironmentVariable=originalName };
            Boot.OASISDNA=new OASISDNA { OASIS=new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy, StorageProviders=settings } };
            var method=typeof(Boot).GetMethod("RegisterProviderInternal",BindingFlags.NonPublic|BindingFlags.Static)!;
            var registered=(OASISResult<IOASISStorageProvider>)method.Invoke(null,new object?[]{type,null,false,null})!;
            Assert.False(registered.IsError,registered.Message);created=registered.Result;Assert.NotNull(created);
            settings.CosmosBlockChainOASIS.StorageEncryptionKeyEnvironmentVariable=replacementName;
            settings.SuiOASIS.StorageEncryptionKeyEnvironmentVariable=replacementName;
            var activation=await created.ActivateProviderAsync();
            Assert.True(activation.IsError);
            Assert.Contains("configured separately",activation.Message);
            Assert.False(created.IsProviderActivated);
        } finally {
            manager.UnRegisterProvider(type);
            (created as IDisposable)?.Dispose();
            if(priorProvider!=null)manager.RegisterProvider(priorProvider);
            Boot.OASISDNA=priorDna;
            Environment.SetEnvironmentVariable(originalName,originalValue);
            Environment.SetEnvironmentVariable(replacementName,replacementValue);
        }
    }
}
