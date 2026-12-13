using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.IPFSOASIS;

if (Environment.GetEnvironmentVariable("OASIS_IPFS_SEED_SCOPE") != "owned-runner")
    throw new InvalidOperationException("This fixture only prepares the isolated runner source.");

var dnaPath = "/tmp/owned-ipfs-seed/provider-dna.json";
var dna = new OASISDNA
{
    OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
    {
        HyperDriveMode = HyperDriveModes.V2,
        StorageProviders = new StorageProviderSettings
        {
            IPFSOASIS = new IPFSOASISSettings
            {
                ConnectionString = "http://127.0.0.1:5001",
                EnableCqlCidKeySets = true
            }
        }
    }
};
var owner = Guid.NewGuid();
var records = Enumerable.Range(1, 3).Select(number => new Holon
{
    Id = Guid.NewGuid(),
    Name = $"Owned IPFS record {number}",
    CreatedByAvatarId = owner,
    IsActive = true,
    IsPublic = true
}).ToArray();
records[0].Children.Add(records[1]);
records[0].Children.Add(records[2]);
using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(35));
var provider = new IPFSOASIS(dna, dnaPath) { EnableCqlCidKeySets = true };
try
{
    var activated = await provider.ActivateQuerySourceAsync(timeout.Token);
    if (activated.IsError)
        throw new InvalidOperationException("The isolated Kubo source could not be activated.");
    var saved = await provider.SaveHolonAsync(records[0]);
    if (saved.IsError || !saved.IsSaved || saved.SavedCount != 3)
        throw new InvalidOperationException("The provider did not acknowledge all three native writes.");
    var catalogue = await provider.LoadLookupToJson();
    if (catalogue.Count != 3 || !records.Select(record => record.Id).ToHashSet().SetEquals(catalogue.Values.Select(row => row.Id)))
        throw new InvalidOperationException("The authenticated IPFS catalogue differs from the original fixture records.");
    var catalogueCid = dna.OASIS.StorageProviders.IPFSOASIS.LookUpIPFSAddress;
    var recordCids = records.Select(record => record.ProviderUniqueStorageKey[ProviderType.IPFSOASIS]).ToArray();
    Console.WriteLine("OASIS_IPFS_SEED=" + JsonSerializer.Serialize(new { catalogueCid, recordCids }));
}
finally
{
    await provider.DeActivateProviderAsync();
}
