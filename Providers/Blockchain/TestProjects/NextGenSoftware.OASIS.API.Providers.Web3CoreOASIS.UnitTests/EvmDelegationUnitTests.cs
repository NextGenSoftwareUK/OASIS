using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

/// <summary>
/// Every storage member of a ConfigureEvm provider must answer exactly as the shared EVM storage does. Both sides point at a
/// closed loopback port, so the calls run the real code up to the node. On-chain behaviour is proven by the conformance run.
/// </summary>
[TestClass]
public class EvmDelegationUnitTests
{
    private const string Rpc = "http://127.0.0.1:1";
    private const string Contract = "0x5FbDB2315678afecb367f032d93F642f64180aa3";
    // Foundry/anvil's published account 0, derived here from its public test mnemonic.
    private static readonly string Signer = new Nethereum.HdWallet.Wallet("test test test test test test test test test test test junk", null).GetAccount(0).PrivateKey;

    // The storage and location members; wallet, token and query-source members are each provider's own.
    private static readonly System.Text.RegularExpressions.Regex StorageMember =
        new(@"^((Load|Save|Delete)(All)?(Avatar|Holon)\w*Async|SearchAsync|ImportAsync|ExportAll\w*Async|Get(Avatars|Holons)NearMe|DeActivateProvider(Async)?)$");

    [DataTestMethod]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.AnkrOASIS.AnkrOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS.QuickNodeOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.EigenLayerOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.ConnextOASIS.ConnextOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.ZkSyncSSOOASIS.ZkSyncSSOOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.GelatoNetworkOASIS.GelatoNetworkOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.RitualOASIS.RitualOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS.ChainlinkFunctionsOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.StoryProtocolOASIS.StoryProtocolOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.LitProtocolOASIS.LitProtocolOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.EASOASIS.EASOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.BittensorOASIS.BittensorOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS.ZeroDevOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.PimlicoOASIS.PimlicoOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.BiconomyOASIS.BiconomyOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS.PolygonIDOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.XMTPOASIS.XMTPOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS.OrionProtocolOASIS))]
    [DataRow(typeof(NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS.ChainLinkOASIS))]
    public async Task EveryStorageMemberRunsTheSharedEvmStorage(Type providerType)
    {
        var constructor = providerType.GetConstructors().OrderBy(c => c.GetParameters().Length).First();
        var provider = constructor.Invoke(constructor.GetParameters().Select(p => p.DefaultValue).ToArray());
        providerType.GetMethod("ConfigureEvm", new[] { typeof(string), typeof(string), typeof(string), typeof(System.Numerics.BigInteger) })!.Invoke(provider, new object[] { Rpc, Signer, Contract, new System.Numerics.BigInteger(31337) });
        var identity = (NextGenSoftware.OASIS.API.Core.OASISStorageProviderBase)provider;
        var shared = new Web3CoreOASISBaseProvider(Rpc, Signer, Contract, 31337) { ProviderName = identity.ProviderName, ProviderType = identity.ProviderType };

        var different = new List<string>();
        var compared = 0;
        foreach (var method in providerType.GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly))
        {
            if (!StorageMember.IsMatch(method.Name)) continue;
            var parameters = method.GetParameters().Select(p => p.ParameterType).ToArray();
            var baseMethod = typeof(Web3CoreOASISBaseProvider).GetMethod(method.Name, parameters);
            if (baseMethod == null) continue;
            compared++;
            var expected = await Describe(baseMethod, shared);
            var actual = await Describe(method, provider);
            if (expected != actual) different.Add($"{method.Name}({string.Join(",", parameters.Select(p => p.Name))}): {actual} | shared: {expected}");
        }

        Assert.IsTrue(compared >= 30, $"only {compared} storage members were compared");
        Assert.AreEqual(0, different.Count, string.Join(Environment.NewLine, different));
    }

    private static async Task<string> Describe(MethodInfo method, object target)
    {
        try
        {
            var returned = method.Invoke(target, method.GetParameters().Select(p => Argument(p)).ToArray())!;
            if (returned is Task task) { await task; returned = task.GetType().GetProperty("Result")!.GetValue(task)!; }
            var type = returned.GetType();
            return $"{type.GetProperty("IsError")!.GetValue(returned)}:{type.GetProperty("Message")!.GetValue(returned)}";
        }
        catch (Exception ex) { return "threw " + (ex is TargetInvocationException t ? t.InnerException! : ex).GetType().Name; }
    }

    private static object? Argument(ParameterInfo parameter)
    {
        var type = parameter.ParameterType;
        if (parameter.HasDefaultValue) return parameter.DefaultValue is { } value && type.IsEnum ? Enum.ToObject(type, value) : parameter.DefaultValue;
        if (type == typeof(Guid)) return new Guid("11111111-1111-1111-1111-111111111111");
        if (type == typeof(string)) return "0x0000000000000000000000000000000000000001";
        if (type == typeof(IHolon)) return new Holon { Id = new Guid("22222222-2222-2222-2222-222222222222") };
        if (type == typeof(IEnumerable<IHolon>)) return new IHolon[] { new Holon { Id = new Guid("33333333-3333-3333-3333-333333333333") } };
        if (type == typeof(IAvatar)) return new Avatar { Id = new Guid("44444444-4444-4444-4444-444444444444") };
        if (type == typeof(IAvatarDetail)) return new AvatarDetail { Id = new Guid("55555555-5555-5555-5555-555555555555") };
        if (type == typeof(Dictionary<string, string>)) return new Dictionary<string, string> { ["k"] = "v" };
        if (type.IsValueType) return Activator.CreateInstance(type);
        return type.IsInterface || type.IsAbstract ? null : Activator.CreateInstance(type);
    }
}
