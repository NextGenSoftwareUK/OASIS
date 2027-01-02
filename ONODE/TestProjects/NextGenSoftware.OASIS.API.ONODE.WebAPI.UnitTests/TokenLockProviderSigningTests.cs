using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.Tests.ServerSigning;
using Xunit;
using Xunit.Abstractions;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    /// <summary>
    /// WalletManager signs an ordinary account's lock with that account's own wallet key. A provider whose lock never
    /// reads that key signs with something else, so it must be marked <see cref="IOASISNodeSignedTokenLockProvider"/>.
    /// </summary>
    public class TokenLockProviderSigningTests
    {
        private readonly ITestOutputHelper _output;
        public TokenLockProviderSigningTests(ITestOutputHelper output) => _output = output;

        // Unmarked providers whose lock reads no key, with why that cannot spend or freeze anything of the server's.
        private static readonly Dictionary<string, string> NoSigningKeyUsed = new(StringComparer.Ordinal)
        {
            ["AztecOASIS"] = "Refuses every lock.",
            ["PolygonIDOASIS"] = "Refuses every lock.",
            ["HoloOASIS"] = "Records the lock on the Holo service for the address the manager has proven is the caller's; no chain key.",
        };

        private static IEnumerable<Type> LoadableTypes(Assembly assembly)
        {
            try { return assembly.GetTypes(); }
            catch (ReflectionTypeLoadException ex) { return ex.Types.Where(t => t != null); }
        }

        private static bool UsesTheRequestsSigner(MethodBase called, Assembly provider) =>
            called.Name == "get_FromWalletPrivateKey"
            // A lock handed to another provider's lock method, which is checked in its own right.
            || (called.Name is "LockToken" or "LockTokenAsync" && called.DeclaringType?.Assembly != provider
                && called.GetParameters().Any(p => p.ParameterType == typeof(ILockWeb3TokenRequest)));

        [Fact]
        public void AProviderThatLocksWithoutTheRequestsKeyIsMarkedAsServerSigned()
        {
            var providers = Directory.GetFiles(AppContext.BaseDirectory, "NextGenSoftware.OASIS.API.Providers.*.dll")
                .SelectMany(path => LoadableTypes(Assembly.Load(AssemblyName.GetAssemblyName(path))))
                .Where(t => t.IsClass && !t.IsAbstract && typeof(IOASISBlockchainStorageProvider).IsAssignableFrom(t)
                    && !t.Name.EndsWith("_Legacy", StringComparison.Ordinal))
                .Distinct().ToList();

            var unmarked = new List<string>();
            var claimed = new List<string>();
            _output.WriteLine("Scanned: " + string.Join(", ", providers.Select(p => p.Name).OrderBy(x => x)));
            var map = typeof(IOASISBlockchainStorageProvider);
            foreach (var provider in providers)
            {
                var interfaces = provider.GetInterfaceMap(map);
                for (var i = 0; i < interfaces.InterfaceMethods.Length; i++)
                {
                    if (interfaces.InterfaceMethods[i].Name is not ("LockToken" or "LockTokenAsync"))
                        continue;
                    var target = interfaces.TargetMethods[i];
                    var graph = new ServerSigningCallGraph(new[] { provider.Assembly, target.DeclaringType.Assembly }.Distinct().ToArray());
                    var uses = graph.Reaches(target, called => UsesTheRequestsSigner(called, target.DeclaringType.Assembly));
                    var marked = typeof(IOASISNodeSignedTokenLockProvider).IsAssignableFrom(provider);
                    _output.WriteLine($"{provider.Name}.{target.Name}: reads the request's key={uses}, marked={marked}");
                    if (!uses && !marked && !NoSigningKeyUsed.ContainsKey(provider.Name))
                        unmarked.Add($"{provider.Name}.{target.Name}");
                    if (!uses && typeof(IOASISSuppliedKeyTokenLockProvider).IsAssignableFrom(provider))
                        claimed.Add($"{provider.Name}.{target.Name}");
                }
            }

            // A provider that is not in the test output has not been checked.
            var missing = ("AptosOASIS ArbitrumOASIS BaseOASIS BitcoinOASIS BlockStackOASIS CardanoOASIS ChainLinkOASIS ConnextOASIS "
                + "CosmosBlockChainOASIS EOSIOOASIS EthereumOASIS FlowOASIS HashgraphOASIS HoloOASIS MidenOASIS NEAROASIS PolkadotOASIS "
                + "PolygonOASIS RadixOASIS SolanaOASIS StarknetOASIS SuiOASIS TelosOASIS TRONOASIS XRPLOASIS ZcashOASIS")
                .Split(' ').Where(name => providers.All(p => p.Name != name)).ToList();
            Assert.True(missing.Count == 0, "Not in the test output, so not checked: " + string.Join(", ", missing));
            Assert.True(claimed.Count == 0, "Marked as signing with the request's key but never read it:\n" + string.Join("\n", claimed));
            Assert.True(unmarked.Count == 0, "Locks that read no key from the request and are not marked:\n" + string.Join("\n", unmarked.OrderBy(x => x)));
        }
    }
}
