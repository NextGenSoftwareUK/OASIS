using System.Collections.Concurrent;
using System.Net;
using System.Net.Sockets;
using System.Text;
using Aptos;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Requests;

namespace NextGenSoftware.OASIS.API.Providers.AptosOASIS.UnitTests;

/// <summary>
/// A requested send is signed only by the key in the request. The configured (hot) account must never sign one,
/// whatever sender address the caller names. A local loopback fullnode stub records what the provider asks for.
/// </summary>
[TestClass]
public class AptosSendSignerTests
{
    private sealed class FullnodeStub : IDisposable
    {
        private readonly HttpListener _listener = new();
        private readonly CancellationTokenSource _stop = new();
        public ConcurrentQueue<string> Requests { get; } = new();
        public string Url { get; }
        public volatile bool Recording;

        public FullnodeStub()
        {
            var probe = new TcpListener(IPAddress.Loopback, 0);
            probe.Start();
            var port = ((IPEndPoint)probe.LocalEndpoint).Port;
            probe.Stop();
            Url = $"http://127.0.0.1:{port}/v1";
            _listener.Prefixes.Add($"http://127.0.0.1:{port}/");
            _listener.Start();
            _ = Task.Run(ServeAsync);
        }

        private async Task ServeAsync()
        {
            while (!_stop.IsCancellationRequested)
            {
                HttpListenerContext context;
                try { context = await _listener.GetContextAsync(); }
                catch { return; }
                var path = context.Request.Url!.AbsolutePath;
                string body;
                if (path.TrimEnd('/') == "/v1" && context.Request.HttpMethod == "GET")
                {
                    context.Response.StatusCode = 200;
                    body = "{\"chain_id\":4,\"epoch\":\"1\",\"ledger_version\":\"1\",\"oldest_ledger_version\":\"0\"," +
                           "\"ledger_timestamp\":\"1\",\"node_role\":\"full_node\",\"oldest_block_height\":\"0\"," +
                           "\"block_height\":\"1\",\"git_hash\":\"0\"}";
                }
                else if (path.EndsWith("/module/aptos_account", StringComparison.OrdinalIgnoreCase))
                {
                    if (Recording) Requests.Enqueue(path.ToLowerInvariant());
                    context.Response.StatusCode = 200;
                    body = "{\"bytecode\":\"0x\",\"abi\":{\"address\":\"0x1\",\"name\":\"aptos_account\",\"friends\":[]," +
                           "\"exposed_functions\":[{\"name\":\"transfer\",\"visibility\":\"public\",\"is_entry\":true," +
                           "\"is_view\":false,\"generic_type_params\":[],\"params\":[\"&signer\",\"address\",\"u64\"]," +
                           "\"return\":[]}],\"structs\":[]}}";
                }
                else
                {
                    if (Recording) Requests.Enqueue(path.ToLowerInvariant());
                    context.Response.StatusCode = 500;
                    body = "{\"message\":\"stub\",\"error_code\":\"internal_error\",\"vm_error_code\":null}";
                }
                var bytes = Encoding.UTF8.GetBytes(body);
                context.Response.ContentType = "application/json";
                await context.Response.OutputStream.WriteAsync(bytes);
                context.Response.Close();
            }
        }

        public void Dispose()
        {
            _stop.Cancel();
            _listener.Close();
        }
    }

    private static string Hex(AccountAddress address) => address.ToString().ToLowerInvariant().Replace("0x", "").TrimStart('0');

    /// <summary>A throwaway key, never funded on any chain.</summary>
    private static Ed25519PrivateKey NewKey() =>
        new("0x" + Convert.ToHexString(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32)).ToLowerInvariant(), strict: false);

    private static async Task<(AptosOASIS Provider, Ed25519Account Hot, FullnodeStub Node)> StartAsync()
    {
        var node = new FullnodeStub();
        var hotKey = NewKey();
        var provider = new AptosOASIS(node.Url, "local", hotKey.ToString(), "0x1");
        var activated = await provider.ActivateProviderAsync();
        Assert.IsFalse(activated.IsError, activated.Message);
        node.Recording = true;
        return (provider, new Ed25519Account(hotKey), node);
    }

    [TestMethod]
    public async Task SendNamingTheConfiguredAccount_WithoutItsKey_ReachesNoNode()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var result = await provider.SendTokenAsync(new SendWeb3TokenRequest
            {
                FromWalletAddress = hot.Address.ToString(), ToWalletAddress = "0x2", Amount = 1, OwnerPrivateKey = ""
            });

            Assert.IsTrue(result.IsError);
            Assert.AreEqual(0, node.Requests.Count, "A send without the sender's key must not build a hot-account transaction.");
        }
    }

    [TestMethod]
    public async Task SendWithAnotherAccountsKey_ForTheConfiguredAddress_IsRefused()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var result = await provider.SendTokenAsync(new SendWeb3TokenRequest
            {
                FromWalletAddress = hot.Address.ToString(), ToWalletAddress = "0x2", Amount = 1,
                OwnerPrivateKey = NewKey().ToString()
            });

            Assert.IsTrue(result.IsError);
            Assert.AreEqual(0, node.Requests.Count);
        }
    }

    [TestMethod]
    public async Task SendIsBuiltForTheAccountOfTheSuppliedKey_NeverTheConfiguredOne()
    {
        var (provider, hot, node) = await StartAsync();
        using (node)
        {
            var ownerKey = NewKey();
            var owner = new Ed25519Account(ownerKey);

            var result = await provider.SendTokenAsync(new SendWeb3TokenRequest
            {
                FromWalletAddress = owner.Address.ToString(), ToWalletAddress = "0x2", Amount = 1,
                OwnerPrivateKey = ownerKey.ToString()
            });

            // The stub refuses to build, so the send fails, but only after asking about the owner's account.
            Assert.IsTrue(result.IsError);
            var requests = node.Requests.ToArray();
            Assert.IsTrue(requests.Any(path => path.Contains(Hex(owner.Address))),
                "Expected the transaction to be built for the key's own account. Requests: " + string.Join(", ", requests));
            Assert.IsFalse(requests.Any(path => path.Contains(Hex(hot.Address))));
        }
    }
}
