using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;
using HoloProvider = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;

// --seed|--verify <dna> <folder> <mainProvider>: proves an upgrade keeps data. --seed saves an account and a record with
// the old settings; --verify, a new process in the same folder, must sign that account in and find the record.
if (args.Length is 4 or 5 && args[0] is "--seed" or "--verify")
{
    // "sessions-unreadable": the file names a store this install does not have, so listing sessions must say it cannot.
    var sessionsUnreadable = args.Length == 5 && args[4] == "sessions-unreadable";
    if (args.Length == 5 && !sessionsUnreadable) { Console.Error.WriteLine($"Unknown option {args[4]}"); return 2; }
    var seeding = args[0] == "--seed";
    var folder = Directory.CreateDirectory(Path.GetFullPath(args[2])).FullName;
    var copy = Path.Combine(folder, "OASIS_DNA.json");
    var dna = JObject.Parse(File.ReadAllText(Path.GetFullPath(args[1])));
    dna["OASIS"]!["Email"]!["DisableAllEmails"] = true;
    File.WriteAllText(copy, dna.ToString());
    Directory.SetCurrentDirectory(folder);

    var started = await Boot.BootOASISAsync(copy);
    if (started.IsError || !started.Result)
        return Fail($"boot: {started.Message}");
    var main = ProviderManager.Instance.CurrentStorageProvider?.ProviderType?.Value;
    if (main != Enum.Parse<ProviderType>(args[3]))
        return Fail($"main store is {main}, expected {args[3]}");

    const string email = "upgrade@example.test";
    const string password = "Upgrade-Test-1!";
    var record = Path.Combine(folder, "seeded.txt");
    var avatars = AvatarManager.Instance;
    var holons = HolonManager.Instance;

    if (seeding)
    {
        var registered = await avatars.RegisterAsync("Mr", "Up", "Grade", email, password, "upgrade",
            AvatarType.User, OASISType.OASISAPIREST);
        if (registered.IsError) return Fail($"register: {registered.Message}");
        var stored = await avatars.LoadAvatarAsync(registered.Result.Id, hideAuthDetails: false);
        if (stored.IsError) return Fail($"load new account: {stored.Message}");
        var verified = avatars.VerifyEmail(stored.Result.VerificationToken);
        if (verified.IsError) return Fail($"verify email: {verified.Message}");
        var saved = await holons.SaveHolonAsync(new Holon { Name = "kept" }, registered.Result.Id);
        if (saved.IsError) return Fail($"save record: {saved.Message}");
        File.WriteAllText(record, $"{registered.Result.Id} {saved.Result.Id}");
    }

    var ids = File.ReadAllText(record).Split(' ').Select(Guid.Parse).ToArray();
    var signedIn = await avatars.AuthenticateAsync(email, password, "127.0.0.1");
    if (signedIn.IsError || signedIn.Result?.Id != ids[0]) return Fail($"sign in: {signedIn.Message}");
    var loaded = await holons.LoadHolonAsync(ids[1], loadChildren: false);
    if (loaded.IsError || loaded.Result?.Name != "kept") return Fail($"load record: {loaded.Message}");
    var listed = await holons.LoadAllHolonsAsync(avatarId: ids[0]);
    if (listed.IsError || !listed.Result.Any(h => h.Id == ids[1])) return Fail($"list records: {listed.Message}");

    // The upgraded install must still write new records and change old ones, and V2 must list and end its sessions.
    var added = await holons.SaveHolonAsync(new Holon { Name = "added" }, ids[0]);
    if (added.IsError) return Fail($"save new record: {added.Message}");
    loaded.Result.Description = args[0];
    var changed = await holons.SaveHolonAsync(loaded.Result, ids[0]);
    if (changed.IsError) return Fail($"change record: {changed.Message}");
    var reread = await holons.LoadHolonAsync(ids[1], loadChildren: false);
    if (reread.IsError || reread.Result?.Description != args[0]) return Fail($"reload changed record: {reread.Message}");

    if (NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA.OASIS.HyperDriveMode == NextGenSoftware.OASIS.API.DNA.HyperDriveModes.V2)
    {
        var sessions = await avatars.GetAvatarSessionsAsync(ids[0]);
        if (sessionsUnreadable)
        {
            if (!sessions.IsError || sessions.ErrorCode != "SESSION_READ_FAILED")
                return Fail($"list sessions should report SESSION_READ_FAILED, got {sessions.ErrorCode}: {sessions.Message}");
        }
        else
        {
            if (sessions.IsError) return Fail($"list sessions: {sessions.Message}");
            var signedOut = await avatars.LogoutAllAvatarSessionsAsync(ids[0]);
            if (signedOut.IsError || !signedOut.Result) return Fail($"sign out everywhere: {signedOut.Message}");
        }
    }

    Console.WriteLine($"{args[0]} ok on {main}");
    await Boot.ShutdownOASISAsync();
    return 0;

    static int Fail(string why)
    {
        Console.Error.WriteLine("Upgrade check failed, " + why);
        return 1;
    }
}

// --shipped-dna <template>: boots a shipped OASIS_DNA.json exactly as a new local install gets it, with no outside
// database. It must start with a provider active. The boot writes the secret key back, so a throwaway copy is used.
if (args.Length is 2 or 3 && args[0] == "--shipped-dna")
{
    var folder = Directory.CreateTempSubdirectory("oasis-shipped-dna-").FullName;
    var copy = Path.Combine(folder, "OASIS_DNA.json");
    File.Copy(Path.GetFullPath(args[1]), copy);
    Directory.SetCurrentDirectory(folder);

    var started = await Boot.BootOASISAsync(copy);
    var current = NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.CurrentStorageProvider;
    Console.WriteLine($"Boot: error={started.IsError} booted={Boot.IsOASISBooted} provider={current?.ProviderType?.Value} "
        + $"activated={current?.IsProviderActivated}\n{started.Message}");

    // A V2 template must start on SQLite itself. A Legacy template walks its provider list, so it only has to start.
    var v2 = NextGenSoftware.OASIS.API.DNA.OASISDNAManager.OASISDNA.OASIS.HyperDriveMode == NextGenSoftware.OASIS.API.DNA.HyperDriveModes.V2;

    var expected = args.Length == 3 ? Enum.Parse<ProviderType>(args[2]) : ProviderType.SQLLiteDBOASIS;

    return !started.IsError && started.Result && current != null && (!v2 || current.ProviderType?.Value == expected)
        && current.IsProviderActivated ? 0 : 1;
}

if (args.Length != 2 || !File.Exists(args[0])
    || !Enum.TryParse<ProviderType>(args[1], ignoreCase: false, out var providerType)
    || args[1] != providerType.ToString()
    || providerType is not (ProviderType.NeonOASIS or ProviderType.ConvexOASIS
        or ProviderType.SupabaseOASIS or ProviderType.SQLServerDBOASIS or ProviderType.BNBChainOASIS
        or ProviderType.AzureCosmosDBOASIS or ProviderType.PolkadotOASIS or ProviderType.TRONOASIS
        or ProviderType.HoloOASIS or ProviderType.PocketBaseOASIS or ProviderType.TursoOASIS))
{
    Console.Error.WriteLine(
        "Usage: BootLoader.TestHarness <protected-fixture-dna-path> <NeonOASIS|ConvexOASIS|SupabaseOASIS|SQLServerDBOASIS|BNBChainOASIS|AzureCosmosDBOASIS|PolkadotOASIS|TRONOASIS|HoloOASIS|PocketBaseOASIS|TursoOASIS>");
    return 2;
}

var boot = await Boot.BootOASISForAdmittedStorageAsync(Path.GetFullPath(args[0]));
if (boot.IsError || !boot.Result)
{
    Console.Error.WriteLine("Passive fixture boot failed.");
    return 1;
}

var activation = await Boot.GetAndActivateStorageProviderAsync(providerType);
var provider = activation.Result;
if (activation.IsError || provider is null || provider.ProviderType?.Value != providerType
    || !provider.IsProviderActivated)
{
    Console.Error.WriteLine($"Activation failed for {providerType}.");
    if (providerType == ProviderType.HoloOASIS)
        Console.Error.WriteLine(activation.Message);
    return 1;
}

var holo = provider as HoloProvider;
var agent = holo?.HoloNETClientAppAgent?.HoloNETDNA.AgentPubKey;

var deactivation = await provider.DeActivateProviderAsync();
if (deactivation.IsError || !deactivation.Result || provider.IsProviderActivated)
{
    Console.Error.WriteLine($"Deactivation failed for {providerType}.");
    if (providerType == ProviderType.HoloOASIS)
        Console.Error.WriteLine(deactivation.Message);
    return 1;
}

Console.WriteLine($"Registered, activated and deactivated {providerType} through BootLoader.");

if (providerType == ProviderType.HoloOASIS)
{
    if (string.IsNullOrWhiteSpace(agent))
    {
        Console.Error.WriteLine("HoloOASIS did not expose the installed app identity.");
        return 1;
    }

    var reopening = await holo!.ActivateProviderAsync();
    var sameAgent = StringComparer.Ordinal.Equals(agent, holo.HoloNETClientAppAgent?.HoloNETDNA.AgentPubKey);
    var closing = await holo.DeActivateProviderAsync();
    if (reopening.IsError || !reopening.Result || !sameAgent || closing.IsError || !closing.Result || holo.IsProviderActivated)
    {
        Console.Error.WriteLine("HoloOASIS did not reopen and close the same installed app agent.");
        return 1;
    }

    Console.WriteLine("Reactivated the same HoloOASIS provider instance and original app agent.");
}

return 0;
