using System.Reflection;
using System.Text.RegularExpressions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using Xunit;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// A provider used directly by one controller or service (EOSIO account lookups) must not become the node's current
/// storage provider: that would move every other request on the node to it. Only a Wizard routing change may do that.
/// </summary>
[Collection("COSMIC hosted global state")]
public sealed class DirectProviderUseTests
{
    [Fact]
    public async Task UsingAProviderDirectlyLeavesTheNodesCurrentProviderAlone()
    {
        using var node = new Node();
        var eosio = node.AddInactive(ProviderType.EOSIOOASIS);

        var result = await DirectProviderUse.GetActivatedAsync(ProviderType.EOSIOOASIS);

        Assert.False(result.IsError, result.Message);
        Assert.Same(eosio.Object, result.Result);
        Assert.True(result.Result!.IsProviderActivated);
        eosio.Verify(p => p.ActivateProviderAsync(), Times.Once);
        Assert.Same(node.Current, node.Manager.CurrentStorageProvider);
        Assert.Equal(ProviderType.MongoDBOASIS, node.Manager.CurrentStorageProviderType.Value);
        Assert.False(node.Manager.OverrideProviderType);
        Assert.Null(node.Manager.DefaultGlobalStorageProvider);
    }

    [Fact]
    public async Task AnAlreadyActiveProviderIsReusedWithoutReactivation()
    {
        using var node = new Node();
        var eosio = node.AddInactive(ProviderType.EOSIOOASIS);
        eosio.Object.IsProviderActivated = true;

        var result = await DirectProviderUse.GetActivatedAsync(ProviderType.EOSIOOASIS);

        Assert.False(result.IsError, result.Message);
        Assert.Same(eosio.Object, result.Result);
        eosio.Verify(p => p.ActivateProviderAsync(), Times.Never);
        Assert.Same(node.Current, node.Manager.CurrentStorageProvider);
    }

    [Fact]
    public async Task AFailedActivationIsReportedAndStillDoesNotSwitch()
    {
        using var node = new Node();
        var eosio = node.AddInactive(ProviderType.EOSIOOASIS);
        eosio.Setup(p => p.ActivateProviderAsync())
            .ReturnsAsync(new OASISResult<bool> { IsError = true, Message = "node unreachable" });

        var result = await DirectProviderUse.GetActivatedAsync(ProviderType.EOSIOOASIS);

        Assert.True(result.IsError);
        Assert.Same(node.Current, node.Manager.CurrentStorageProvider);
        Assert.False(node.Manager.OverrideProviderType);
    }

    // Locks the invariant in at the source: no WebAPI controller or gRPC service may reach a fixed provider through
    // the boot loader's GetAndActivateStorageProvider(Async), which makes that provider the node's current one.
    [Fact]
    public void NoControllerOrServiceSwitchesTheNodeToAFixedProvider()
    {
        var root = WebApiSourceRoot();
        var offenders = new[] { "Controllers", "GrpcServices" }
            .SelectMany(folder => Directory.EnumerateFiles(Path.Combine(root, folder), "*.cs", SearchOption.AllDirectories))
            .SelectMany(file => System.IO.File.ReadAllLines(file).Select((line, index) => (file, line, index)))
            .Where(x => Regex.IsMatch(x.line, @"GetAndActivateStorageProvider(Async)?\(\s*ProviderType\.(?!Default)\w+"))
            .Select(x => $"{Path.GetFileName(x.file)}:{x.index + 1}")
            .ToList();
        Assert.True(offenders.Count == 0, "Use DirectProviderUse instead: " + string.Join(", ", offenders));
    }

    private static string WebApiSourceRoot()
    {
        for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
        {
            var candidate = Path.Combine(dir.FullName, "NextGenSoftware.OASIS.API.ONODE.WebAPI");
            if (Directory.Exists(Path.Combine(candidate, "Controllers")))
                return candidate;
        }
        throw new DirectoryNotFoundException("WebAPI source folder not found above the test output.");
    }

    /// <summary>A booted node whose current provider is MongoDB; restores the real singleton afterwards.</summary>
    private sealed class Node : IDisposable
    {
        private static readonly FieldInfo Instance = typeof(ProviderManager).GetField("_instance", BindingFlags.Static | BindingFlags.NonPublic)!;
        private static readonly PropertyInfo Booted = typeof(Boot).GetProperty(nameof(Boot.IsOASISBooted))!;
        private readonly object? _manager = Instance.GetValue(null);
        private readonly object? _booted = Booted.GetValue(null);
        private readonly OASISDNA _dna = OASISDNAManager.OASISDNA;
        public IOASISStorageProvider Current { get; }
        public ProviderManager Manager { get; }

        public Node()
        {
            var dna = new OASISDNA { OASIS = { HyperDriveMode = NextGenSoftware.OASIS.API.DNA.HyperDriveModes.Legacy } };
            dna.OASIS.HyperDriveMode = HyperDriveModes.Legacy;
            dna.OASIS.StorageProviders ??= new StorageProviderSettings();
            dna.OASIS.StorageProviders.ActivateProviderTimeOutSeconds = 10;
            Manager = new ProviderManager(null, dna);
            var current = Provider(ProviderType.MongoDBOASIS);
            current.Object.IsProviderActivated = true;
            Current = current.Object;
            Assert.True(Manager.RegisterProvider(Current));
            Assert.False(Manager.SetAndActivateCurrentStorageProvider(ProviderType.MongoDBOASIS, false).IsError);
            Manager.OverrideProviderType = false;
            OASISDNAManager.OASISDNA = dna;
            Instance.SetValue(null, Manager);
            Booted.SetValue(null, true);
        }

        public Mock<IOASISStorageProvider> AddInactive(ProviderType type)
        {
            var provider = Provider(type);
            provider.Setup(p => p.ActivateProviderAsync()).ReturnsAsync(() =>
            {
                provider.Object.IsProviderActivated = true;
                return new OASISResult<bool>(true);
            });
            Assert.True(Manager.RegisterProvider(provider.Object));
            return provider;
        }

        public void Dispose()
        {
            Instance.SetValue(null, _manager);
            Booted.SetValue(null, _booted);
            OASISDNAManager.OASISDNA = _dna;
        }

        private static Mock<IOASISStorageProvider> Provider(ProviderType type)
        {
            var provider = new Mock<IOASISStorageProvider>();
            provider.SetupAllProperties();
            provider.SetupGet(p => p.ProviderType).Returns(new EnumValue<ProviderType>(type));
            provider.SetupGet(p => p.ProviderCategory).Returns(new EnumValue<ProviderCategory>(ProviderCategory.Storage));
            provider.SetupGet(p => p.ProviderName).Returns(type.ToString());
            return provider;
        }
    }
}
