using System.Reflection;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>Signing in while already signed in never changes the node's shared failover list, and looks the account up
/// on the node's login list whatever list the caller saved.</summary>
[Collection("ProviderManager")]
public sealed class SignInRoutingTests : IDisposable
{
    private const string Password = "Made-up-test-password-1!";
    private readonly DirectoryInfo _directory = Directory.CreateTempSubdirectory("oasis-signin-");
    private IOASISStorageProvider _provider = null!;

    /// <summary>Forwards to the real store and notes which lists are in force while an account is looked up.</summary>
    public class Observed : DispatchProxy
    {
        internal IOASISStorageProvider Target = null!;
        internal readonly List<(ProviderType[] SignIn, ProviderType[] Others)> Lookups = new();
        internal TimeSpan Delay;
        internal Task? Slow;

        protected override object? Invoke(MethodInfo? method, object?[]? args)
        {
            if (method!.Name.StartsWith("LoadAvatar", StringComparison.Ordinal))
                lock (Lookups) Lookups.Add((List(), OtherRequestsList()));
            if (Delay > TimeSpan.Zero && method.Name.StartsWith("LoadAvatar", StringComparison.Ordinal) && method.ReturnType == typeof(Task<OASISResult<IAvatar>>))
            {
                var late = Late(method, args);
                Slow = late;
                return late;
            }
            return method.Invoke(Target, args);
        }

        private async Task<OASISResult<IAvatar>> Late(MethodInfo method, object?[]? args)
        {
            await Task.Delay(Delay);
            return await (Task<OASISResult<IAvatar>>)method.Invoke(Target, args)!;
        }
    }

    private static ProviderType[] List() => ProviderManager.Instance.GetProviderAutoFailOverList().Select(p => p.Value).ToArray();

    /// <summary>The list a request that carries no settings of its own is given.</summary>
    private static ProviderType[] OtherRequestsList()
    {
        Task<ProviderType[]> other;
        using (ExecutionContext.SuppressFlow()) other = Task.Run(List);
        return other.Result;
    }

    private async Task<(AvatarManager Avatars, Observed Observed)> NodeAsync()
    {
        var dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                StorageProviders = new StorageProviderSettings { LogSwitchingProviders = false, ActivateProviderTimeOutSeconds = 30, ProviderMethodCallTimeOutSeconds = 30, AvatarLoginTimeoutSeconds = 30 },
                Security = new SecuritySettings { SecretKey = "made-up-signing-key-for-tests-only-0000000000", AvatarPassword = new EncryptionSettings { BCryptEncryptionEnabled = true } }
            }
        };
        ProviderManager.Instance.OASISDNA = dna;
        ProviderManager.Instance.UnRegisterProvider(ProviderType.SQLLiteDBOASIS);
        ProviderManager.Instance.DefaultGlobalStorageProvider = null;
        ProviderManager.Instance.OverrideProviderType = false;

        var store = new SQLLiteDBOASIS($"Data Source={Path.Combine(_directory.FullName, "signin.db")};Pooling=False");
        var activated = await store.ActivateProviderAsync();
        activated.IsError.Should().BeFalse(activated.Message);

        var provider = DispatchProxy.Create<IOASISStorageProvider, Observed>();
        var observed = (Observed)(object)provider;
        observed.Target = store;
        _provider = provider;
        ProviderManager.Instance.RegisterProvider(provider);
        var selected = await ProviderManager.Instance.SetAndActivateCurrentStorageProviderAsync(ProviderType.SQLLiteDBOASIS);
        selected.IsError.Should().BeFalse(selected.Message);
        ProviderManager.Instance.SetAndReplaceAutoFailOverListForProviders("SQLLiteDBOASIS, LocalFileOASIS");
        ProviderManager.Instance.SetAndReplaceAutoFailOverListForProvidersForAvatarLogin("SQLLiteDBOASIS");
        return (new AvatarManager(provider, dna), observed);
    }

    private async Task<string> AccountAsync(OASISDNA dna)
    {
        var name = "signin" + Guid.NewGuid().ToString("N")[..10];
        OASISRequestContext.CurrentAvatarId = Guid.NewGuid();
        var saved = await _provider.SaveAvatarAsync(new Avatar
        {
            Id = Guid.NewGuid(), Username = name, Email = name + "@example.test", Name = name,
            Password = PasswordEncryptionHelper.HashPassword(Password, dna.OASIS.Security.AvatarPassword),
            AvatarType = new EnumValue<AvatarType>(AvatarType.User), Verified = DateTime.UtcNow, AcceptTerms = true
        });
        saved.IsError.Should().BeFalse(saved.Message);
        return name;
    }

    public static TheoryData<bool, string, bool> Cases()
    {
        var cases = new TheoryData<bool, string, bool>();
        foreach (var async in new[] { true, false })
            foreach (var saved in new[] { "none", "empty", "own" })
                foreach (var right in new[] { true, false })
                    cases.Add(async, saved, right);
        return cases;
    }

    private static ProviderRoutingOverrides? Saved(string kind) => kind switch
    {
        "empty" => new ProviderRoutingOverrides(failoverProviders: Array.Empty<ProviderType>()),
        "own" => new ProviderRoutingOverrides(failoverProviders: new[] { ProviderType.MongoDBOASIS }, loadBalancingProviders: new[] { ProviderType.MongoDBOASIS }),
        _ => null
    };

    [Theory]
    [MemberData(nameof(Cases))]
    public async Task SigningInWithASavedListLeavesTheNodesListAlone(bool useAsync, string saved, bool rightPassword)
    {
        var (avatars, observed) = await NodeAsync();
        var name = await AccountAsync(ProviderManager.Instance.OASISDNA);
        var node = OtherRequestsList();
        node.Should().Equal(ProviderType.SQLLiteDBOASIS, ProviderType.LocalFileOASIS);
        var mine = Saved(saved);
        OASISRequestContext.AvatarRoutingOverrides = mine;

        var password = rightPassword ? Password : "not-the-password";
        var result = useAsync
            ? await avatars.AuthenticateAsync(name, password, "127.0.0.1")
            : avatars.Authenticate(name, password, "127.0.0.1");

        result.IsError.Should().Be(!rightPassword, result.Message);
        observed.Lookups.Should().NotBeEmpty();
        observed.Lookups.Should().OnlyContain(l => l.SignIn.SequenceEqual(new[] { ProviderType.SQLLiteDBOASIS }), "sign-in uses the node's login list");
        observed.Lookups.Should().OnlyContain(l => l.Others.SequenceEqual(node), "other requests keep the node's list during a sign-in");
        OtherRequestsList().Should().Equal(node);
        OASISRequestContext.AvatarRoutingOverrides.Should().BeSameAs(mine, "the caller's own settings come back after");
        OASISRequestContext.RequestRoutingOverrides.Should().BeNull();
    }

    [Fact]
    public async Task TwoSignInsAtOnceLeaveTheNodesListAlone()
    {
        var (avatars, observed) = await NodeAsync();
        var first = await AccountAsync(ProviderManager.Instance.OASISDNA);
        var second = await AccountAsync(ProviderManager.Instance.OASISDNA);
        var node = OtherRequestsList();

        async Task SignIn(string name, string saved)
        {
            await Task.Yield();
            OASISRequestContext.AvatarRoutingOverrides = Saved(saved);
            var result = await avatars.AuthenticateAsync(name, Password, "127.0.0.1");
            result.IsError.Should().BeFalse(result.Message);
        }

        await Task.WhenAll(SignIn(first, "own"), SignIn(second, "empty"));

        observed.Lookups.Should().OnlyContain(l => l.Others.SequenceEqual(node));
        OtherRequestsList().Should().Equal(node);
    }

    [Fact]
    public async Task ASignInThatTimesOutLeavesTheNodesListAlone()
    {
        var (avatars, observed) = await NodeAsync();
        var name = await AccountAsync(ProviderManager.Instance.OASISDNA);
        var node = OtherRequestsList();
        var mine = Saved("own");
        OASISRequestContext.AvatarRoutingOverrides = mine;
        ProviderManager.Instance.OASISDNA.OASIS.StorageProviders.AvatarLoginTimeoutSeconds = 1;
        observed.Delay = TimeSpan.FromSeconds(4);

        var result = await avatars.AuthenticateAsync(name, Password, "127.0.0.1");

        result.IsError.Should().BeTrue();
        observed.Slow.Should().NotBeNull("the account lookup was still running when the sign-in gave up");
        OtherRequestsList().Should().Equal(node);
        OASISRequestContext.AvatarRoutingOverrides.Should().BeSameAs(mine);
        OASISRequestContext.RequestRoutingOverrides.Should().BeNull();
        await observed.Slow!;
        observed.Lookups.Should().OnlyContain(l => l.Others.SequenceEqual(node));
        OtherRequestsList().Should().Equal(node);
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ASignInThatNeedsASecondStepLeavesTheNodesListAlone(bool useAsync)
    {
        var (avatars, observed) = await NodeAsync();
        var name = await AccountAsync(ProviderManager.Instance.OASISDNA);
        var node = OtherRequestsList();
        var mine = Saved("own");
        OASISRequestContext.AvatarRoutingOverrides = mine;
        var before = AvatarManager.SecondFactorGate;
        AvatarManager.SecondFactorGate = (avatar, _) => Task.FromResult<IAvatar>(new Avatar { Id = avatar.Id });
        try
        {
            var result = useAsync
                ? await avatars.AuthenticateAsync(name, Password, "127.0.0.1")
                : avatars.Authenticate(name, Password, "127.0.0.1");

            result.Message.Should().Be("A second sign-in step is required.");
            observed.Lookups.Should().OnlyContain(l => l.Others.SequenceEqual(node));
            OtherRequestsList().Should().Equal(node);
            OASISRequestContext.AvatarRoutingOverrides.Should().BeSameAs(mine);
            OASISRequestContext.RequestRoutingOverrides.Should().BeNull();
        }
        finally { AvatarManager.SecondFactorGate = before; }
    }

    public void Dispose()
    {
        OASISRequestContext.AvatarRoutingOverrides = null;
        _provider?.DeActivateProvider();
        ProviderManager.Instance.UnRegisterProvider(ProviderType.SQLLiteDBOASIS);
        _directory.Delete(true);
    }
}
