using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    public enum Lookup { Missing, MissingCode, Error, Timeout }

    private static OASISResult<IAvatar> LookupAnswer(Lookup lookup) => lookup switch
    {
        Lookup.Missing => new OASISResult<IAvatar>(),
        Lookup.MissingCode => new OASISResult<IAvatar> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "no such avatar" },
        Lookup.Error => new OASISResult<IAvatar> { IsError = true, Message = "provider unavailable" },
        _ => throw new TimeoutException("lookup timed out")
    };

    private static void ListForTheseChecks(ProviderManager providers, ProviderType type)
    {
        var list = new[] { new NextGenSoftware.Utilities.EnumValue<ProviderType>(type) };
        providers.SetAndReplaceAutoFailOverListForProvidersForCheckIfEmailAlreadyInUse(list);
        providers.SetAndReplaceAutoFailOverListForProvidersForCheckIfUsernameAlreadyInUse(list);
    }

    private static OASISDNA StrictDna(string mode)
    {
        var dna = CreateDna(mode);
        dna.OASIS.Security ??= new SecuritySettings();
        dna.OASIS.Security.StrictAvatarAvailabilityCheck = true;
        return dna;
    }

    [Theory]
    [InlineData(HyperDriveModes.Legacy)]
    [InlineData(HyperDriveModes.V2)]
    public void ANameHeldByTwoAccountsIsTaken(string mode)
    {
        var first = CreateActiveProvider(ProviderType.LocalFileOASIS, "first");
        first.Setup(p => p.LoadAvatarByUsername("someone", 0)).Returns(() => new OASISResult<IAvatar>
            { IsError = true, ErrorCode = OASISResultErrorCodes.AmbiguousIdentity, Message = "two matches" });
        var dna = StrictDna(mode);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(first.Object);
        providers.SetAndActivateCurrentStorageProvider(first.Object);

        var check = new AvatarManager(first.Object, dna, providers).CheckIfUsernameIsAlreadyInUse("someone");

        Assert.True(check.Result);
        Assert.Contains("already in use", check.Message);
    }

    [Fact]
    public void TheStrictCheckIsOffByDefault() => Assert.False(new SecuritySettings().StrictAvatarAvailabilityCheck);

    // Off: only the current provider is asked and a failed lookup counts as free.
    [Theory]
    [InlineData(false, Lookup.Error)]
    [InlineData(false, Lookup.Timeout)]
    [InlineData(true, Lookup.Error)]
    [InlineData(true, Lookup.Timeout)]
    [InlineData(false, Lookup.Missing)]
    public void WithTheStrictCheckOffAFailedLookupCountsAsFree(bool username, Lookup lookup)
    {
        var first = CreateActiveProvider(ProviderType.LocalFileOASIS, "first");
        var second = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "second");
        first.Setup(p => p.LoadAvatarByEmail("someone@example.invalid", 0)).Returns(() => LookupAnswer(lookup));
        first.Setup(p => p.LoadAvatarByUsername("someone", 0)).Returns(() => LookupAnswer(lookup));
        var dna = CreateDna(HyperDriveModes.Legacy);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(first.Object);
        providers.RegisterProvider(second.Object);
        ListForTheseChecks(providers, ProviderType.SQLLiteDBOASIS);
        providers.SetAndActivateCurrentStorageProvider(first.Object);
        var manager = new AvatarManager(first.Object, dna, providers);

        var check = username ? manager.CheckIfUsernameIsAlreadyInUse("someone")
            : manager.CheckIfEmailIsAlreadyInUse("someone@example.invalid", sendMail: false);

        Assert.False(check.IsError, check.Message);
        Assert.False(check.Result);
        Assert.DoesNotContain(second.Invocations, call => call.Method.Name.StartsWith("LoadAvatar", StringComparison.Ordinal));
        Assert.True(providers.IsAutoFailOverEnabled);
    }

    [Fact]
    public void AProviderThatIsOnlyOnTheGeneralFailoverListDoesNotBlockSignUp()
    {
        var first = CreateActiveProvider(ProviderType.LocalFileOASIS, "first");
        first.Setup(p => p.LoadAvatarByEmail("someone@example.invalid", 0)).Returns(() => LookupAnswer(Lookup.Missing));
        var dna = StrictDna(HyperDriveModes.Legacy);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(first.Object);
        providers.SetAndReplaceAutoFailOverListForProviders(new[] { new NextGenSoftware.Utilities.EnumValue<ProviderType>(ProviderType.ArbitrumOASIS) });
        providers.SetAndActivateCurrentStorageProvider(first.Object);

        var check = new AvatarManager(first.Object, dna, providers).CheckIfEmailIsAlreadyInUse("someone@example.invalid", sendMail: false);

        Assert.False(check.IsError, check.Message);
        Assert.False(check.Result);
    }

    // Whole sign-up: when either lookup cannot answer, nothing is saved and no half-built avatar is handed back.
    [Theory]
    [InlineData(Lookup.Error, Lookup.Missing)]
    [InlineData(Lookup.Timeout, Lookup.Missing)]
    [InlineData(Lookup.Missing, Lookup.Error)]
    [InlineData(Lookup.Missing, Lookup.Timeout)]
    public async Task SignUpCreatesNothingWhenALookupCannotAnswer(Lookup byEmail, Lookup byUsername)
    {
        var first = CreateActiveProvider(ProviderType.LocalFileOASIS, "first");
        first.Setup(p => p.LoadAvatarByEmail("someone@example.com", 0)).Returns(() => LookupAnswer(byEmail));
        first.Setup(p => p.LoadAvatarByUsername("someone", 0)).Returns(() => LookupAnswer(byUsername));
        var dna = StrictDna(HyperDriveModes.Legacy);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(first.Object);
        providers.SetAndActivateCurrentStorageProvider(first.Object);
        var manager = new AvatarManager(first.Object, dna, providers);

        var registered = await manager.RegisterAsync("Mx", "Some", "One", "someone@example.com", "correct horse battery",
            "someone", AvatarType.User, OASISType.OASISAPIREST);

        Assert.True(registered.IsError);
        Assert.Contains("try again", registered.Message);
        Assert.Null(registered.Result);
        Assert.DoesNotContain(first.Invocations, call => call.Method.Name.StartsWith("Save", StringComparison.Ordinal));
    }

    [Theory]
    [InlineData(false, Lookup.Missing, null, true)]
    [InlineData(false, Lookup.MissingCode, null, true)]
    [InlineData(false, Lookup.Error, null, false)]
    [InlineData(false, Lookup.Timeout, null, false)]
    [InlineData(true, Lookup.Missing, null, true)]
    [InlineData(true, Lookup.Error, null, false)]
    [InlineData(true, Lookup.Timeout, null, false)]
    // A provider listed for the check that cannot answer might hold the account.
    [InlineData(false, Lookup.Missing, Lookup.Error, false)]
    [InlineData(true, Lookup.Missing, Lookup.Error, false)]
    [InlineData(false, Lookup.Missing, Lookup.Missing, true)]
    public void ANameIsAvailableOnlyWhenEveryLookupSucceedsAndFindsNothing(bool username, Lookup primary, Lookup? secondary, bool available)
    {
        var first = CreateActiveProvider(ProviderType.LocalFileOASIS, "first");
        var second = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "second");
        var dna = StrictDna(HyperDriveModes.Legacy);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(first.Object);
        void Answer(Mock<IOASISStorageProvider> provider, Lookup lookup)
        {
            provider.Setup(p => p.LoadAvatarByEmail("someone@example.invalid", 0)).Returns(() => LookupAnswer(lookup));
            provider.Setup(p => p.LoadAvatarByUsername("someone", 0)).Returns(() => LookupAnswer(lookup));
        }
        Answer(first, primary);
        if (secondary is { } answer)
        {
            providers.RegisterProvider(second.Object);
            Answer(second, answer);
            ListForTheseChecks(providers, ProviderType.SQLLiteDBOASIS);
        }
        providers.SetAndActivateCurrentStorageProvider(first.Object);
        var manager = new AvatarManager(first.Object, dna, providers);

        var check = username ? manager.CheckIfUsernameIsAlreadyInUse("someone")
            : manager.CheckIfEmailIsAlreadyInUse("someone@example.invalid", sendMail: false);

        Assert.False(check.Result);
        Assert.Equal(!available, check.IsError);
        if (!available) Assert.Contains("try again", check.Message);
        Assert.Equal(ProviderType.LocalFileOASIS, providers.CurrentStorageProviderType.Value);
    }

    [Theory]
    [InlineData(false, Lookup.Missing, null, true)]
    [InlineData(false, Lookup.MissingCode, null, true)]
    [InlineData(false, Lookup.Error, null, false)]
    [InlineData(false, Lookup.Timeout, null, false)]
    [InlineData(true, Lookup.Missing, null, true)]
    [InlineData(true, Lookup.Error, null, false)]
    [InlineData(true, Lookup.Timeout, null, false)]
    // A failover provider that cannot answer might hold the account.
    [InlineData(false, Lookup.Missing, Lookup.Error, false)]
    [InlineData(true, Lookup.Missing, Lookup.Error, false)]
    [InlineData(false, Lookup.Missing, Lookup.Missing, true)]
    public void TheSameRuleHoldsThroughHyperDriveV2(bool username, Lookup primary, Lookup? secondary, bool available)
    {
        var first = CreateActiveProvider(ProviderType.LocalFileOASIS, "first");
        var second = CreateActiveProvider(ProviderType.SQLLiteDBOASIS, "second");
        var dna = StrictDna(HyperDriveModes.V2);
        var providers = new ProviderManager(null, dna) { IsAutoFailOverEnabled = true, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(first.Object);
        void Answer(Mock<IOASISStorageProvider> provider, Lookup lookup)
        {
            provider.Setup(p => p.LoadAvatarByEmail("someone@example.invalid", 0)).Returns(() => LookupAnswer(lookup));
            provider.Setup(p => p.LoadAvatarByUsername("someone", 0)).Returns(() => LookupAnswer(lookup));
        }
        Answer(first, primary);
        if (secondary is { } answer)
        {
            providers.RegisterProvider(second.Object);
            Answer(second, answer);
            ListForTheseChecks(providers, ProviderType.SQLLiteDBOASIS);
        }
        providers.SetAndActivateCurrentStorageProvider(first.Object);
        var manager = new AvatarManager(first.Object, dna, providers);

        var check = username ? manager.CheckIfUsernameIsAlreadyInUse("someone")
            : manager.CheckIfEmailIsAlreadyInUse("someone@example.invalid", sendMail: false);

        Assert.False(check.Result);
        Assert.Equal(!available, check.IsError);
        if (!available) Assert.Contains("try again", check.Message);
        Assert.Equal(ProviderType.LocalFileOASIS, providers.CurrentStorageProviderType.Value);
    }
}
