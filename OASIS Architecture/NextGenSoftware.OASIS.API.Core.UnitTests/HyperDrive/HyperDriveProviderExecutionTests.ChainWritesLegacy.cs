using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    // Legacy mode calls the provider directly, so the same rule is checked where each write resolves its store.
    [Theory]
    [InlineData(AvatarType.User, false, false)]
    [InlineData(AvatarType.User, true, true)]
    [InlineData(AvatarType.Wizard, false, true)]
    public async Task LegacyModeWritesToAnUnnamedChainOnlyForAWizardOrTheNode(AvatarType type, bool nodeWork, bool written)
    {
        var store = CreateActiveProvider(ProviderType.SolanaOASIS, "store");
        store.Object.ProviderCategory = new EnumValue<ProviderCategory>(ProviderCategory.Blockchain);
        var dna = CreateDna();
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false };
        providers.RegisterProvider(store.Object);
        var holons = new HolonManager(store.Object, dna, providers);
        var avatars = new AvatarManager(store.Object, dna, providers);
        var id = Guid.NewGuid();
        try
        {
            Caller(Guid.NewGuid(), type);
            using var node = nodeWork ? OASISRequestContext.NodeWork() : null;
            holons.DeleteHolon(id, id, false, ProviderType.SolanaOASIS);
            await holons.DeleteHolonAsync(id, id, false, ProviderType.SolanaOASIS);
            holons.DeleteHolon("key", id, false, ProviderType.SolanaOASIS);
            await holons.DeleteHolonAsync("key", id, false, ProviderType.SolanaOASIS);
            holons.SaveHolon(new Holon { Id = id, Name = "record" }, providerType: ProviderType.SolanaOASIS);
            await holons.SaveHolonAsync(new Holon { Id = id, Name = "record" }, providerType: ProviderType.SolanaOASIS);
            avatars.DeleteAvatar(id, false, ProviderType.SolanaOASIS);
            await avatars.DeleteAvatarAsync(id, false, ProviderType.SolanaOASIS);

            var writes = store.Invocations.Select(call => call.Method.Name)
                .Where(name => name.StartsWith("Save") || name.StartsWith("Delete")).Distinct().ToList();
            if (written) writes.Should().Contain(new[] { "DeleteAvatar", "DeleteAvatarAsync" }).And.Contain(name => name.StartsWith("DeleteHolon"));
            else writes.Should().BeEmpty();
        }
        finally { Caller(null, null); }
    }
}
