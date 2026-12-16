using System;
using System.Net;
using System.Net.Http;
using System.Net.Http.Json;
using System.Text.Json;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using WebApi = NextGenSoftware.OASIS.API.ONODE.WebAPI.Program;

var stage = "VALIDATE_OWNED_SCOPE";
try
{
    if ((args.Length != 3 && (args.Length != 4 || args[3] != "competition")) ||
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

    if (args.Length == 4)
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

    Console.WriteLine("STARNET_OWNED_AVATAR_VERIFIED");
    return 0;
}
catch
{
    Console.Error.WriteLine("STARNET_AVATAR_VERIFICATION_FAILURE:" + stage);
    return 1;
}
