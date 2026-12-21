using System.Text.Json;
using NextGenSoftware.Holochain.HoloNET.Client;
using NextGenSoftware.Holochain.HoloNET.Client.Data.Admin.Requests.Objects;
using NextGenSoftware.OASIS.API.Core.Holons;
using CanonicalHoloOasis = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;

if (args.Length != 2 || !Uri.TryCreate(args[0], UriKind.Absolute, out var endpoint) || !endpoint.IsLoopback)
    throw new InvalidOperationException("The owned conductor seeder requires a loopback admin endpoint.");

var admin = new FixtureAdmin(endpoint.AbsoluteUri);
var writer = new CanonicalHoloOasis(admin, null, useHoloNetwork: false);
try
{
    var activated = await writer.ActivateProviderAsync();
    if (activated.IsError || !activated.Result)
        throw new InvalidOperationException("Canonical HoloOASIS activation failed.");

    var ids = new List<Guid>();
    var avatar = Guid.NewGuid();
    for (var index = 1; index <= 3; index++)
    {
        var fixture = new Holon
        {
            Id = Guid.NewGuid(),
            CreatedByAvatarId = avatar,
            Name = $"Owned Holochain record {index}",
            IsPublic = true,
        };
        var saved = await writer.SaveHolonAsync(fixture, saveChildren: false);
        if (saved.IsError || saved.Result is null)
            throw new InvalidOperationException("Canonical HoloOASIS failed to save the fixture.");
        ids.Add(fixture.Id);
    }

    var app = writer.HoloNETClientAppAgent;
    var dna = app.ConvertHoloHashToBytes(app.HoloNETDNA.DnaHash);
    var agent = app.ConvertHoloHashToBytes(app.HoloNETDNA.AgentPubKey);
    var credentials = await admin.CreateReadGrantAsync(dna, agent);
    var appId = CanonicalHoloOasis.OASIS_HAPP_ID;
    var token = await admin.IssueAppAuthenticationTokenAsync(appId, expirySeconds: 600);
    if (token.IsError || token.TokenIssued.token is not { Length: > 0 })
        throw new InvalidOperationException("The owned conductor failed to issue a reader app token.");

    var receipt = new
    {
        ids,
        appPort = app.EndPoint.Port,
        configuration = new Dictionary<string, string>
        {
            ["InstalledAppId"] = appId,
            ["Zome"] = "oasis",
            ["ProbeId"] = ids[0].ToString("D"),
            ["DnaHash"] = Convert.ToBase64String(dna),
            ["AgentKey"] = Convert.ToBase64String(agent),
            ["AppToken"] = Convert.ToBase64String(token.TokenIssued.token),
            ["CapabilitySecret"] = Convert.ToBase64String(credentials.CapSecret),
            ["SigningKey"] = Convert.ToBase64String(credentials.SigningKey),
            ["SigningPrivateKey"] = Convert.ToBase64String(credentials.KeyPair.PrivateKey)
        }
    };
    await File.WriteAllTextAsync(args[1], JsonSerializer.Serialize(receipt));
}
finally
{
    await writer.DeActivateProviderAsync();
}

internal sealed class FixtureAdmin(string endpoint) : HoloNETClientAdmin(new HoloNETDNA
{
    HolochainConductorAdminURI = endpoint,
    AutoStartHolochainConductor = false,
    AutoShutdownHolochainConductor = false
})
{
    public async Task<SigningCredentials> CreateReadGrantAsync(byte[] dna, byte[] agent)
    {
        var cell = new[] { dna, agent };
        var key = $"{ConvertHoloHashToString(agent)}:{ConvertHoloHashToString(dna)}";
        var writerCredentials = _signingCredentialsForCell[key];
        try
        {
            var grant = await AuthorizeSigningCredentialsAndGrantZomeCallCapabilityAsync(cell,
                CapGrantAccessType.Assigned, GrantedFunctionsType.Listed, [("oasis", "get_holon_by_id")]);
            if (grant.IsError)
                throw new InvalidOperationException("The conductor rejected the function-scoped read grant.");
            return _signingCredentialsForCell[key];
        }
        finally
        {
            _signingCredentialsForCell[key] = writerCredentials;
        }
    }
}
