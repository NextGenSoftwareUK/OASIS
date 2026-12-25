using System.Net;
using System.Reflection;
using System.Security.Cryptography;
using System.Text;
using Ipfs.Http;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.IPFSOASIS.CatalogueTests;

/// <summary>Paging, upgrade, size refusal and writer ownership over an in-memory content-addressed transport.</summary>
[Collection("IPFS transport")]
public sealed class IPFSCataloguePagingTests : IDisposable
{
    private const BindingFlags Hidden = BindingFlags.Instance | BindingFlags.NonPublic;
    private readonly Transport _transport = new();
    private readonly HttpClient _http;
    private readonly FieldInfo _api = typeof(IpfsClient).GetField("api", BindingFlags.Static | BindingFlags.NonPublic)!;
    private readonly object? _priorApi;
    private readonly OASISDNA _priorDna = OASISDNAManager.OASISDNA;
    private readonly string _priorPath = OASISDNAManager.OASISDNAPath;
    private readonly byte[] _key = RandomNumberGenerator.GetBytes(32);
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "ipfs-paging-" + Guid.NewGuid().ToString("N"));

    public IPFSCataloguePagingTests()
    {
        Directory.CreateDirectory(_folder);
        _http = new HttpClient(_transport);
        _priorApi = _api.GetValue(null);
        _api.SetValue(null, _http);
    }

    public void Dispose()
    {
        _api.SetValue(null, _priorApi);
        _http.Dispose();
        OASISDNAManager.OASISDNA = _priorDna;
        OASISDNAManager.OASISDNAPath = _priorPath;
        Directory.Delete(_folder, recursive: true);
    }

    private static string Root(OASISDNA dna) => dna.OASIS.StorageProviders.IPFSOASIS.LookUpIPFSAddress;

    private async Task<(IPFSOASIS Provider, OASISDNA Dna, string Path)> Open(string name, string? root = null,
        int pageCharacters = 2000)
    {
        var dna = new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                StorageProviders = new StorageProviderSettings
                {
                    IPFSOASIS = new IPFSOASISSettings { ConnectionString = "http://127.0.0.1:1", LookUpIPFSAddress = root }
                }
            }
        };
        var path = System.IO.Path.Combine(_folder, name + ".json");
        var provider = new IPFSOASIS(dna, path) { CataloguePageCharacters = pageCharacters };
        typeof(IPFSOASIS).GetField("_storageKeyResolver", Hidden)!.SetValue(provider, (Func<byte[]>)(() => (byte[])_key.Clone()));
        var active = await provider.ActivateProviderAsync();
        Assert.False(active.IsError, active.Message);
        return (provider, dna, path);
    }

    private static async Task<Holon> Save(IPFSOASIS provider, string name = "record")
    {
        var holon = new Holon { Id = Guid.NewGuid(), Name = name, HolonType = HolonType.Holon };
        var saved = await provider.SaveHolonAsync(holon, saveChildren: false);
        Assert.False(saved.IsError, saved.Message + saved.Exception);
        return holon;
    }

    private JObject DecryptRoot(IPFSOASIS provider, string cid)
        => JObject.Parse((string)typeof(IPFSOASIS).GetMethod("UnprotectIndex", Hidden)!
            .Invoke(provider, new object[] { _transport.Blocks[cid], CancellationToken.None })!);

    [Fact]
    public async Task ASaveWritesOnlyThePagesItTouchesAndEveryRecordStaysReadable()
    {
        var (provider, dna, path) = await Open("paged");
        var saved = new List<Holon>();
        for (var index = 0; index < 150; index++) saved.Add(await Save(provider));
        var before = _transport.Adds;
        saved.Add(await Save(provider));

        // Record blob, the pages on one path, and the root.
        Assert.InRange(_transport.Adds - before, 3, 8);
        Assert.Equal("oasis-ipfs-catalogue-v3", (string?)DecryptRoot(provider, Root(dna))["schema"]);
        Assert.All(_transport.Blocks.Values, block => Assert.True(block.Length < 64 * 1024));

        var reader = await Open("paged-reader", Root(dna));
        var index2 = await reader.Provider.LoadLookupToJson();
        Assert.Equal(saved.Select(row => row.Id).Order(), index2.Values.Select(row => row.Id).Order());

        // A point query reads one path, not the whole index.
        var cid = saved[77].ProviderUniqueStorageKey[ProviderType.IPFSOASIS];
        var query = CosmicQuery<Holon>.Create(CosmicQueryScope.Named(ProviderType.IPFSOASIS).Result)
            .Where(h => CosmicQueryMetadata.Value<string>(h, IPFSOASIS.CqlRecordCidKey) == cid).Result;
        var plan = CosmicQueryPlanner.Plan(query, ProviderType.IPFSOASIS,
            new[] { new CosmicQueryTarget(ProviderType.IPFSOASIS, reader.Provider.QueryCapabilities) });
        Assert.False(plan.IsError, plan.Message);
        var cats = _transport.Cats;
        var found = await reader.Provider.ExecuteCosmicQueryAsync(plan.Result);
        Assert.False(found.IsError, found.Message + found.Exception);
        Assert.Equal(saved[77].Id, Assert.Single(found.Result).Id);
        Assert.InRange(_transport.Cats - cats, 2, 7);
    }

    [Fact]
    public async Task ASingleBlockCatalogueIsReadAsItIsAndPagedOnItsNextSave()
    {
        var (provider, dna, _) = await Open("source");
        var saved = new[] { await Save(provider), await Save(provider), await Save(provider) };
        var single = new JObject
        {
            ["schema"] = "oasis-ipfs-catalogue-v2",
            ["storeId"] = Guid.NewGuid().ToString("D"),
            ["records"] = JObject.FromObject(await provider.LoadLookupToJson())
        };
        var envelope = (string)typeof(IPFSOASIS).GetMethod("ProtectIndex", Hidden)!
            .Invoke(provider, new object[] { single.ToString(Newtonsoft.Json.Formatting.None) })!;
        var legacy = _transport.Put(envelope);

        var upgraded = await Open("upgraded", legacy);
        Assert.Equal(3, (await upgraded.Provider.LoadLookupToJson()).Count);
        Assert.Equal(legacy, Root(upgraded.Dna));

        await Save(upgraded.Provider);
        var root = DecryptRoot(upgraded.Provider, Root(upgraded.Dna));
        Assert.Equal("oasis-ipfs-catalogue-v3", (string?)root["schema"]);
        Assert.Equal((string?)single["storeId"], (string?)root["storeId"]);
        var reader = await Open("upgraded-reader", Root(upgraded.Dna));
        var index = await reader.Provider.LoadLookupToJson();
        Assert.Equal(4, index.Count);
        Assert.All(saved, row => Assert.Contains(index.Values, entry => entry.Id == row.Id));
    }

    [Fact]
    public async Task ReplicaHeadsAndReceiptsLargerThanAPageAreReadBack()
    {
        var (provider, dna, _) = await Open("replica");
        await Save(provider);
        var identity = await provider.CaptureStorageIdentityAsync();
        Assert.False(identity.IsError, identity.Message);
        var holon = new Holon { Id = Guid.NewGuid(), Version = 1, VersionId = Guid.NewGuid(), HolonType = HolonType.Holon,
            Description = new string('d', 9000) };
        CosmicConcurrency.SetProviderRevisionId(holon, ProviderType.SQLLiteDBOASIS, Guid.NewGuid());
        var delivery = new CommittedHolonReplicaRequest(Guid.NewGuid(), "source", ProviderType.SQLLiteDBOASIS, Guid.NewGuid(),
            ConditionalHolonOperation.Save, new[] { holon }, saveChildren: false);
        var applied = await provider.ApplyBoundCommittedHolonReplicaAsync(delivery, identity.Result);
        Assert.False(applied.IsError, applied.Message + applied.Exception);

        var reader = await Open("replica-reader", Root(dna));
        var heads = await reader.Provider.ReadHolonReplicaHeadsAsync(
            new HolonReplicaHeadReadRequest(identity.Result, new[] { holon.Id }));
        Assert.False(heads.IsError, heads.Message + heads.Exception);
        var adds = _transport.Adds;
        var replayed = await provider.ApplyBoundCommittedHolonReplicaAsync(delivery, identity.Result);
        Assert.False(replayed.IsError, replayed.Message);
        Assert.Equal(adds, _transport.Adds);
    }

    [Fact]
    public async Task ARecordTooLargeToReadBackIsRefusedAndNothingChanges()
    {
        var (provider, dna, _) = await Open("large");
        await Save(provider);
        var root = Root(dna);
        var adds = _transport.Adds;
        var oversized = new Holon { Id = Guid.NewGuid(), HolonType = HolonType.Holon,
            Name = Convert.ToBase64String(RandomNumberGenerator.GetBytes(5 * 1024 * 1024)) };

        var refused = await provider.SaveHolonAsync(oversized, saveChildren: false);

        Assert.True(refused.IsError);
        Assert.Equal(root, Root(dna));
        Assert.Equal(adds, _transport.Adds);
        Assert.Single(await provider.LoadLookupToJson());
    }

    [Fact]
    public async Task ASecondWriterIsRefusedUntilItTakesOverExplicitly()
    {
        var first = await Open("first");
        await Save(first.Provider);
        var owner = File.ReadAllText(first.Path + ".ipfs.writer");

        var second = await Open("second", Root(first.Dna));
        var root = Root(second.Dna);
        var adds = _transport.Adds;
        var refused = await second.Provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid() }, saveChildren: false);
        Assert.True(refused.IsError);
        Assert.Equal(adds, _transport.Adds);
        Assert.Equal(root, Root(second.Dna));
        await Assert.ThrowsAsync<IPFSCatalogueWriterRefusedException>(
            async () => await second.Provider.SaveLookupToFile(await second.Provider.LoadLookupToJson()));
        Assert.Single(await second.Provider.LoadLookupToJson()); // reading is allowed

        second.Dna.OASIS.StorageProviders.IPFSOASIS.CatalogueWriterTakeoverFrom = owner;
        await Save(second.Provider);

        // The former owner, continuing from the root the new owner published, is now the second writer.
        File.Delete(first.Path);
        first.Dna.OASIS.StorageProviders.IPFSOASIS.LookUpIPFSAddress = Root(second.Dna);
        var former = await first.Provider.SaveHolonAsync(new Holon { Id = Guid.NewGuid() }, saveChildren: false);
        Assert.True(former.IsError);
    }

    private sealed class Transport : HttpMessageHandler
    {
        public readonly Dictionary<string, string> Blocks = new(StringComparer.Ordinal);
        public int Adds;
        public int Cats;

        public string Put(string content)
        {
            var cid = Ipfs.MultiHash.ComputeHash(Encoding.UTF8.GetBytes(content)).ToBase58();
            Blocks[cid] = content;
            return cid;
        }

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken token)
        {
            var path = request.RequestUri!.AbsolutePath;
            if (path.EndsWith("/version")) return Ok("{\"Version\":\"0.33.2\"}");
            if (path.EndsWith("/cat"))
            {
                Cats++;
                var argument = request.RequestUri.Query.TrimStart('?').Split('&').Single(item => item.StartsWith("arg="));
                return Ok(Blocks[Uri.UnescapeDataString(argument[4..])]);
            }
            Assert.EndsWith("/add", path);
            Adds++;
            var part = Assert.Single(Assert.IsType<MultipartFormDataContent>(request.Content));
            var cid = Put(await part.ReadAsStringAsync(token));
            return Ok("{\"Name\":\"\",\"Hash\":\"" + cid + "\",\"Size\":\"32\"}\n");
        }

        private static HttpResponseMessage Ok(string body) => new(HttpStatusCode.OK) { Content = new StringContent(body) };
    }
}
