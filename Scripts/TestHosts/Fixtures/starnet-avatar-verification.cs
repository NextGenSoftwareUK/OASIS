using System;
using System.Collections.Generic;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using MongoDB.Driver;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Rijndael256;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using WebApi = NextGenSoftware.OASIS.API.ONODE.WebAPI.Program;

var stage = "VALIDATE_OWNED_SCOPE";
try
{
    if ((args.Length != 3 && (args.Length != 4 || (args[3] != "competition" && args[3] != "mint"))) ||
        !Regex.IsMatch(args[0], @"^startup_[a-f0-9]{20}$") ||
        !Guid.TryParseExact(args[1], "D", out var avatarId) || avatarId == Guid.Empty ||
        !IPAddress.TryParse(args[2], out var expectedAddress) ||
        !Regex.IsMatch(args[2], @"^(?:10\.|172\.(?:1[6-9]|2[0-9]|3[01])\.|192\.168\.)") ||
        Environment.GetEnvironmentVariable("OASIS_ENVIRONMENT") != "development" ||
        Environment.GetEnvironmentVariable("OASIS_ALLOW_PROGRAMMATIC_VERIFICATION") != "true")
        throw new InvalidOperationException();

    var dna = JsonConvert.DeserializeObject<OASISDNA>(Environment.GetEnvironmentVariable("OASIS_DNA_JSON") ?? "");
    var storage = dna?.OASIS?.StorageProviders?.MongoDBOASIS;
    if (!Uri.TryCreate(storage?.ConnectionString, UriKind.Absolute, out var mongo) ||
        mongo.Scheme != "mongodb" || !IPAddress.TryParse(mongo.Host, out var actualAddress) ||
        !actualAddress.Equals(expectedAddress) || mongo.UserInfo.Length != 0)
        throw new InvalidOperationException();

    stage = "LOAD_REGISTERED_AVATAR";
    var manager = WebApi.AvatarManager;
    var activeStorage = OASISDNAManager.OASISDNA?.OASIS?.StorageProviders?.MongoDBOASIS;
    if (activeStorage?.DBName != storage.DBName || activeStorage.ConnectionString != storage.ConnectionString)
        throw new InvalidOperationException();
    var loaded = await manager.LoadAvatarAsync(avatarId, false, false, ProviderType.MongoDBOASIS);
    var avatar = loaded.Result;
    if (loaded.IsError || avatar == null || avatar.Id != avatarId ||
        avatar.Username != args[0] || avatar.Email != args[0] + "@startup.invalid" ||
        avatar.AvatarType?.Value != AvatarType.User || string.IsNullOrWhiteSpace(avatar.VerificationToken))
        throw new InvalidOperationException();

    stage = "VERIFY_REGISTERED_AVATAR";
    using var client = new HttpClient(new HttpClientHandler { AllowAutoRedirect = false })
        { Timeout = TimeSpan.FromSeconds(10) };
    using var response = await client.PostAsJsonAsync(
        "http://127.0.0.1:8080/api/avatar/verify-email", new { token = avatar.VerificationToken });
    using var reply = JsonDocument.Parse(await response.Content.ReadAsStringAsync());
    var result = reply.RootElement.GetProperty("result");
    if (response.StatusCode != HttpStatusCode.OK || result.GetProperty("isError").GetBoolean() ||
        !result.GetProperty("result").GetBoolean())
        throw new InvalidOperationException();

    if (args.Length == 4 && args[3] == "competition")
    {
        stage = "SEED_COMPETITION";
        const CompetitionType board = CompetitionType.PublishedSTARNETHolons;
        const SeasonType season = SeasonType.Monthly;
        const long score = 37;
        var competition = CompetitionManager.Instance;
        var saved = await competition.UpdateAvatarScoreAsync(avatarId, board, season, score);
        if (saved.IsError || !saved.Result)
            throw new InvalidOperationException();
        var rank = await competition.GetAvatarRankAsync(avatarId, board, season);
        if (rank.IsError || rank.Result?.AvatarId != avatarId || rank.Result.Score != score ||
            rank.Result.Rank != 1 || rank.Result.CurrentLeague != LeagueType.Bronze)
            throw new InvalidOperationException();
    }

    if (args.Length == 4 && args[3] == "mint")
    {
        stage = "GRANT_OWNED_MINT_PLAN";
        // This native fixture is confined to the disposable Mongo replica and its existing dev DNA.
        // Use the existing audited plan grant, with no Stripe or payment identifiers.
        var subscriptions = new MongoSubscriptionUsageRepository(new MongoClient(storage.ConnectionString),
            storage.DBName, TimeProvider.System, initializeEmptyLedger: true);
        var grant = await subscriptions.GrantPlanAsync(avatarId.ToString("D"), "bronze",
            "owned-starnet-ci-fixture", "Isolated provider test mint entitlement", DateTime.UtcNow.AddHours(4));
        if (grant.UserId != avatarId.ToString("D") || grant.PlanId != "bronze" ||
            !grant.IsActiveAt(DateTime.UtcNow) || grant.AdminGrantedBy != "owned-starnet-ci-fixture" ||
            !string.IsNullOrEmpty(grant.StripeSubscriptionId) || !string.IsNullOrEmpty(grant.StripeCustomerId))
            throw new InvalidOperationException();
    }

    if (args.Length == 4 && args[3] == "mint" && Environment.GetEnvironmentVariable("OASIS_STARNET_TRON_MINT_KEY") is string tronKey)
    {
        // The fixture owns the private TRON signer and its funded, disposable collection.
        // Persist only via the existing canonical wallet manager for this exact verified avatar.
        try
        {
            if (!Regex.IsMatch(tronKey, @"^[a-fA-F0-9]{64}$")) throw new InvalidOperationException();
            var owner = Environment.GetEnvironmentVariable("OASIS_STARNET_TRON_MINT_OWNER");
            var publicKey = Environment.GetEnvironmentVariable("OASIS_STARNET_TRON_MINT_PUBLIC_KEY");
            if (!Regex.IsMatch(owner ?? "", @"^T[1-9A-HJ-NP-Za-km-z]{33}$") ||
                !Regex.IsMatch(publicKey ?? "", @"^(?:04)?[a-fA-F0-9]{128}$")) throw new InvalidOperationException();
            await SeedOwnedNativeWalletAsync(avatarId, ProviderType.TRONOASIS, tronKey, publicKey, owner, "Owned TRON mint signer");
        }
        catch
        {
            // The independent TRON browser cases require the exact wallet and fail if this preparation did not succeed.
            Console.Error.WriteLine("STARNET_TRON_WALLET_FIXTURE_FAILURE");
        }
    }

    if (args.Length == 4 && args[3] == "mint" && Environment.GetEnvironmentVariable("OASIS_STARNET_HEDERA_MINT_KEY") is string hederaKey)
    {
        stage = "VERIFY_HEDERA_SIGNER";
        var owner = Environment.GetEnvironmentVariable("OASIS_STARNET_HEDERA_MINT_OWNER");
        var publicKey = Environment.GetEnvironmentVariable("OASIS_STARNET_HEDERA_MINT_PUBLIC_KEY");
        if (!Regex.IsMatch(owner ?? "", @"^0\.0\.[1-9][0-9]*$") ||
            !Regex.IsMatch(hederaKey, @"^[a-fA-F0-9]{64,200}$") || !Regex.IsMatch(publicKey ?? "", @"^[a-fA-F0-9]{64,200}$"))
            throw new InvalidOperationException();
        await SeedOwnedNativeWalletAsync(avatarId, ProviderType.HashgraphOASIS, hederaKey, publicKey, owner, "Owned Hedera mint signer");
    }

    Console.WriteLine("STARNET_OWNED_AVATAR_VERIFIED");
    return 0;
}
catch
{
    Console.Error.WriteLine("STARNET_AVATAR_VERIFICATION_FAILURE:" + stage);
    return 1;
}

static async System.Threading.Tasks.Task SeedOwnedNativeWalletAsync(Guid avatarId, ProviderType provider, string privateKey,
    string publicKey, string owner, string label)
{
    var walletManager = WalletManager.Instance;
    var created = walletManager.CreateWalletWithoutSaving(avatarId, label, "Isolated native test wallet", provider,
        generateKeyPair: false, isDefaultWallet: true);
    if (created.IsError || created.Result == null) throw new InvalidOperationException();
    var wallet = created.Result;
    var security = OASISDNAManager.OASISDNA.OASIS.Security.OASISProviderPrivateKeys;
    wallet.PrivateKey = PasswordEncryptionHelper.WrapQuantumLayer(Rijndael.Encrypt(privateKey, security.Rijndael256Key, KeySize.Aes256), security);
    wallet.PublicKey = publicKey;
    wallet.WalletAddress = owner;
    // Registration may already have provisioned a default wallet. Preserve its
    // encrypted fields, which are stripped from the public wallet-list view.
    var snapshot = await WebApi.AvatarManager.LoadAvatarAsync(avatarId, false, false, ProviderType.MongoDBOASIS);
    if (snapshot.IsError || snapshot.Result == null || snapshot.Result.Id != avatarId)
        throw new InvalidOperationException();
    var wallets = snapshot.Result.ProviderWallets ?? new Dictionary<ProviderType, List<IProviderWallet>>();
    if (!wallets.TryGetValue(provider, out var existing) || existing == null)
        wallets[provider] = existing = new List<IProviderWallet>();
    if (wallet.WalletId == Guid.Empty || wallet.AvatarId != avatarId ||
        existing.Exists(entry => entry == null || entry.AvatarId != avatarId ||
            entry.WalletAddress == owner || entry.WalletId == wallet.WalletId))
        throw new InvalidOperationException();
    foreach (var entry in existing) entry.IsDefaultWallet = false;
    existing.Add(wallet);
    var saved = await walletManager.SaveProviderWalletsForAvatarByIdAsync(avatarId, wallets, ProviderType.MongoDBOASIS);
    if (saved.IsError || !saved.Result) throw new InvalidOperationException();
    // Only the dedicated Hedera job has this disposable signer. Verify the same
    // detached wallet read the mint will use, without printing any key material.
    var verifySigner = provider == ProviderType.HashgraphOASIS;
    var selected = await walletManager.GetAvatarDefaultWalletByIdAsync(avatarId, provider, showPrivateKeys: verifySigner);
    if (selected.IsError || selected.Result == null || selected.Result.WalletId != wallet.WalletId ||
        !selected.Result.IsDefaultWallet || selected.Result.WalletAddress != owner ||
        (verifySigner && (selected.Result.AvatarId != avatarId || selected.Result.PublicKey != publicKey ||
            selected.Result.PrivateKey != privateKey)))
        throw new InvalidOperationException();
}
