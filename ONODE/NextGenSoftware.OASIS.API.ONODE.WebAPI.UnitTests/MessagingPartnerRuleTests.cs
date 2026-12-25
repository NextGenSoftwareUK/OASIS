using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// Who counts as a conversation partner (whose presence and typing an avatar may see), against a real SQLite store: two avatars
/// are partners only once both have sent a message in their direct conversation. One unanswered message does not make a partner.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class MessagingPartnerRuleTests : IAsyncLifetime
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("oasis-partner-rules-");
    private SQLLiteDBOASIS _provider = null!;
    private MessagingManager _messaging = null!;
    private readonly OASISDNA _dna = new()
    {
        OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings() }
    };

    public async Task InitializeAsync()
    {
        // Another test may have left its own SQLite provider in the shared registry; this collection runs alone, so clear the slot.
        NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.UnRegisterProvider(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.SQLLiteDBOASIS);
        _provider = new SQLLiteDBOASIS($"Data Source={Path.Combine(_folder.FullName, "messages.db")};Pooling=False");
        var activation = await _provider.ActivateProviderAsync();
        Assert.False(activation.IsError, activation.Message);
        var providers = new ProviderManager(null, _dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(_provider);
        _messaging = new MessagingManager(_provider, _dna, providers);
    }

    public Task DisposeAsync()
    {
        var shared = ProviderManager.Instance;
        if (ReferenceEquals(shared.GetStorageProvider(ProviderType.SQLLiteDBOASIS), _provider))
            shared.UnRegisterProvider(_provider);
        _provider.Dispose();
        _folder.Delete(recursive: true);
        return Task.CompletedTask;
    }

    private async Task SendAsync(Guid from, Guid to)
    {
        var sent = await _messaging.SendMessageAsync(from, new MessageSendRequest { Id = Guid.NewGuid(), ToAvatarId = to, Content = "hello" });
        Assert.False(sent.IsError, sent.Message);
    }

    private async Task<bool> ArePartnersAsync(Guid asker, Guid other)
    {
        var partners = await _messaging.GetConversationPartnersAmongAsync(asker, new[] { other });
        Assert.False(partners.IsError, partners.Message);
        return partners.Result.Contains(other);
    }

    [Fact]
    public async Task A_message_nobody_answered_does_not_make_the_sender_a_partner()
    {
        var sender = Guid.NewGuid();
        var recipient = Guid.NewGuid();
        await SendAsync(sender, recipient);

        Assert.False(await ArePartnersAsync(recipient, sender));
        Assert.False(await ArePartnersAsync(sender, recipient));
    }

    [Fact]
    public async Task Both_sides_having_sent_a_message_makes_them_partners()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await SendAsync(first, second);
        await SendAsync(second, first);

        Assert.True(await ArePartnersAsync(first, second));
        Assert.True(await ArePartnersAsync(second, first));
    }
}
