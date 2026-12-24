using Microsoft.AspNetCore.Http;
using Microsoft.Data.Sqlite;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Holons.OChain;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>What OCHAIN must find or refuse when someone edits the database directly. Real manager, real SQLite file.</summary>
public sealed class OChainRulesTests : IAsyncLifetime
{
    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("oasis-ochain-rules-");
    private readonly Guid _owner = Guid.NewGuid();
    private SQLLiteDBOASIS _store = null!;
    private HolonManager _manager = null!;
    private string ConnectionString => $"Data Source={Path.Combine(_folder.FullName, "rules.db")};Pooling=False";

    public async Task InitializeAsync()
    {
        _store = new SQLLiteDBOASIS(ConnectionString) { IsVersionControlEnabled = true };
        Assert.False((await _store.ActivateProviderAsync()).IsError);
        _manager = Manager(new OChainSettings { Enabled = true, CoverAllHolons = true });
    }

    public async Task DisposeAsync()
    {
        await _store.DeActivateProviderAsync();
        _store.Dispose();
        _folder.Delete(true);
    }

    private HolonManager Manager(OChainSettings settings)
    {
        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            { HyperDriveMode = HyperDriveModes.V2, StorageProviders = new StorageProviderSettings(), OChain = settings } };
        var providers = new ProviderManager(null, dna)
            { IsAutoFailOverEnabled = false, IsAutoLoadBalanceEnabled = false, IsAutoReplicationEnabled = false };
        providers.RegisterProvider(_store);
        return new HolonManager(_store, dna, providers);
    }

    private async Task<IHolon> SaveAsync(IHolon holon, Guid? owner = null)
    {
        var saved = await _manager.SaveHolonAsync(holon, owner ?? _owner, saveChildren: false);
        Assert.False(saved.IsError, saved.Message);
        return (await _store.LoadHolonAsync(holon.Id, loadChildren: false)).Result;
    }

    private Task<IHolon> NewAsync(string name, Guid parent = default, bool isPublic = false, Guid? owner = null)
        => SaveAsync(new Holon { Id = Guid.NewGuid(), Name = name, ParentHolonId = parent, IsPublic = isPublic, IsActive = true }, owner);

    private async Task<int> SqlAsync(string sql, params (string Name, object Value)[] values)
    {
        await using var connection = new SqliteConnection(ConnectionString);
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        foreach (var (name, value) in values) command.Parameters.AddWithValue(name, value);
        return await command.ExecuteNonQueryAsync();
    }

    private async Task<OChainVerification> VerifyAsync(Guid id)
    {
        var verified = await _manager.VerifyOChainAsync(id);
        Assert.False(verified.IsError, verified.ErrorCode + " " + verified.Message);
        return verified.Result;
    }

    [Fact]
    public async Task WhenOChainIsOffNothingIsReadForACheckOrAProof()
    {
        var off = Manager(new OChainSettings { CoverAllHolons = true });
        var missing = Guid.NewGuid(); // A read would answer "not found" instead.
        Assert.Equal("OCHAIN_OFF", (await off.VerifyOChainAsync(missing)).ErrorCode);
        Assert.Equal("OCHAIN_OFF", (await off.VerifyOChainForAvatarAsync(missing, _owner)).ErrorCode);
        Assert.Equal("OCHAIN_OFF", (await off.GetHolonProofAsync(missing)).ErrorCode);
        Assert.Equal("OCHAIN_OFF", (await off.GetHolonProofForAvatarAsync(missing, _owner)).ErrorCode);
        Assert.Equal("OCHAIN_OFF", (await off.GetHolonAnchorProofAsync(missing)).ErrorCode);
    }

    [Fact]
    public async Task AChildMarkedDeletedInTheDatabaseIsFoundFromItsParent()
    {
        var parent = await NewAsync("parent");
        var child = await NewAsync("child", parent.Id);
        Assert.Equal(1, await SqlAsync("UPDATE Holon SET DeletedDate='2026-01-01 00:00:00', Name='forged' WHERE upper(Id)=upper($id)", ("$id", child.Id.ToString())));
        var verified = await VerifyAsync(parent.Id);
        Assert.Equal(OChainStatus.Broken, verified.Status);
        Assert.Equal(new[] { parent.Id, child.Id }, verified.FirstMismatch.Path);
    }

    [Fact]
    public async Task AChildMarkedCurrentOnlyInTheDatabaseIsFoundFromItsParent()
    {
        var parent = await NewAsync("parent");
        var child = await NewAsync("child", parent.Id);
        Assert.Equal(1, await SqlAsync("UPDATE Holon SET MetaDataJson=json_set(MetaDataJson,'$.oasis_revision_history','current-only') WHERE upper(Id)=upper($id)", ("$id", child.Id.ToString())));
        var verified = await VerifyAsync(parent.Id);
        Assert.Equal(OChainStatus.Broken, verified.Status);
        Assert.Equal(child.Id, verified.FirstMismatch.HolonId);
    }

    [Fact]
    public async Task ADeletionMadeThroughOASISStaysVerified()
    {
        var parent = await NewAsync("parent");
        var child = await NewAsync("child", parent.Id);
        Assert.False((await _manager.DeleteHolonAsync(child.Id, _owner, softDelete: true)).IsError);
        var verified = await VerifyAsync(parent.Id);
        Assert.True(verified.Status == OChainStatus.Consistent, verified.Message);
        Assert.Equal(1, verified.CheckedHolons);
    }

    [Fact]
    public async Task AStrangerIsNotToldHowManyPrivateHolonsThereAre()
    {
        var parent = await NewAsync("public", isPublic: true);
        for (var index = 0; index < 3; index++) await NewAsync("private " + index, parent.Id);
        var seen = await _manager.VerifyOChainForAvatarAsync(parent.Id, Guid.NewGuid());
        Assert.False(seen.IsError, seen.Message);
        Assert.Equal(1, seen.Result.CheckedHolons);
        Assert.DoesNotContain("4", seen.Result.Message);
        Assert.Equal(4, (await _manager.VerifyOChainForAvatarAsync(parent.Id, _owner)).Result.CheckedHolons);
    }

    [Fact]
    public async Task AStrangerIsNotGivenTheIdOfAHiddenHolonInAnError()
    {
        // The hidden holon has lost its stamp and its archive is damaged, so its history cannot be read.
        var parent = await NewAsync("public", isPublic: true);
        var hidden = await NewAsync("hidden", parent.Id);
        hidden.Description = "second";
        await SaveAsync(hidden);
        Assert.Equal(1, await SqlAsync("UPDATE Holon SET MetaDataJson=json_remove(MetaDataJson,'$.oasis_ochain','$.oasis_ochain_window') WHERE upper(Id)=upper($id)", ("$id", hidden.Id.ToString())));
        Assert.Equal(1, await SqlAsync("UPDATE CosmicHolonRevision SET RecordDigest=replace(hex(zeroblob(32)),'0','f') WHERE upper(HolonId)=upper($id)", ("$id", hidden.Id.ToString())));
        var own = await _manager.VerifyOChainAsync(parent.Id);
        Assert.Contains(hidden.Id.ToString(), own.Message, StringComparison.OrdinalIgnoreCase);
        var answer = await _manager.VerifyOChainForAvatarAsync(parent.Id, Guid.NewGuid());
        Assert.True(answer.IsError);
        Assert.DoesNotContain(hidden.Id.ToString(), answer.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AGapInTheHistoryIsSuspectAndSaysWhichVersionsAreMissing()
    {
        var holon = await NewAsync("one");
        for (var version = 2; version <= 4; version++) { holon.Description = "version " + version; holon = await SaveAsync(holon); }
        Assert.Equal(1, await SqlAsync("DELETE FROM CosmicHolonRevision WHERE upper(HolonId)=upper($id) AND Version=2", ("$id", holon.Id.ToString())));
        var verified = await VerifyAsync(holon.Id);
        Assert.Equal(OChainStatus.Suspect, verified.Status);
        Assert.Contains("missing on this provider", verified.Message);
        Assert.Contains("includeReplicas", verified.Message);
    }

    private async Task<IHolon> SaveVersionsAsync(IHolon holon, int last)
    {
        for (var version = holon.Version + 1; version <= last; version++) { holon.Description = "version " + version; holon = await SaveAsync(holon); }
        return holon;
    }

    [Fact]
    public async Task AHolonThatWasPutBackToAnOlderVersionIsNeverVerified()
    {
        var holon = await NewAsync("one");
        await SqlAsync("CREATE TABLE Kept AS SELECT * FROM Holon WHERE upper(Id)=upper($id)", ("$id", holon.Id.ToString()));
        await SaveVersionsAsync(holon, 4);
        await SqlAsync("DELETE FROM Holon WHERE upper(Id)=upper($id)", ("$id", holon.Id.ToString()));
        await SqlAsync("DELETE FROM CosmicHolonRevision WHERE upper(HolonId)=upper($id)", ("$id", holon.Id.ToString()));
        Assert.Equal(1, await SqlAsync("INSERT INTO Holon SELECT * FROM Kept"));
        var answer = await _manager.VerifyOChainAsync(holon.Id);
        Assert.False(answer.IsError, answer.Message);
        Assert.Equal(1, answer.Result.Sequence);
        Assert.NotEqual("Verified", answer.Result.Status.ToString());
    }

    [Fact]
    public async Task AHistoryThatWasMadeAgainAsAWholeIsNeverVerified()
    {
        var holon = await SaveVersionsAsync(await NewAsync("true"), 3);
        await SqlAsync("DELETE FROM Holon WHERE upper(Id)=upper($id)", ("$id", holon.Id.ToString()));
        await SqlAsync("DELETE FROM CosmicHolonRevision WHERE upper(HolonId)=upper($id)", ("$id", holon.Id.ToString()));
        // A stamp has no secret key, so a forger makes the same stamps as OASIS does.
        var forged = await SaveAsync(new Holon { Id = holon.Id, Name = "forged", IsActive = true });
        await SaveVersionsAsync(forged, 3);
        var answer = await _manager.VerifyOChainAsync(holon.Id);
        Assert.False(answer.IsError, answer.Message);
        Assert.Equal(3, answer.Result.Sequence);
        Assert.NotEqual("Verified", answer.Result.Status.ToString());
    }

    [Fact]
    public async Task AVersionWithoutAnAnchorRecordIsNeverVerifiedWhenAnchorsAreAskedFor()
    {
        var holon = await NewAsync("not anchored");
        var answer = await _manager.VerifyOChainAsync(holon.Id, includeAnchors: true);
        Assert.False(answer.IsError, answer.Message);
        Assert.NotEqual("Verified", answer.Result.Status.ToString());
        Assert.Equal(1, answer.Result.NotAnchoredVersions);
    }

    [Fact]
    public async Task ARollbackAndARewriteAreBrokenForWhoeverKeptACommitment()
    {
        var holon = await NewAsync("true");
        await SqlAsync("CREATE TABLE Kept AS SELECT * FROM Holon WHERE upper(Id)=upper($id)", ("$id", holon.Id.ToString()));
        await SaveVersionsAsync(holon, 3);
        var seen = await VerifyAsync(holon.Id);
        Assert.Equal(OChainStatus.Consistent, seen.Status);
        Assert.Contains("newer versions were removed", Assert.Single(seen.NotProven));
        var same = (await _manager.VerifyOChainAsync(holon.Id, includeSubtree: false, knownCommitment: seen.Commitment)).Result;
        Assert.True(same.Status == OChainStatus.Verified && same.NotProven.Count == 0, same.Message);
        await SqlAsync("DELETE FROM Holon WHERE upper(Id)=upper($id)", ("$id", holon.Id.ToString()));
        await SqlAsync("DELETE FROM CosmicHolonRevision WHERE upper(HolonId)=upper($id)", ("$id", holon.Id.ToString()));
        Assert.Equal(1, await SqlAsync("INSERT INTO Holon SELECT * FROM Kept"));
        Assert.Equal(OChainStatus.Broken, (await _manager.VerifyOChainAsync(holon.Id, includeSubtree: false, knownCommitment: seen.Commitment)).Result.Status);
        await SqlAsync("DELETE FROM Holon WHERE upper(Id)=upper($id)", ("$id", holon.Id.ToString()));
        await SaveVersionsAsync(await SaveAsync(new Holon { Id = holon.Id, Name = "forged", IsActive = true }), 3);
        Assert.Equal(OChainStatus.Broken, (await _manager.VerifyOChainAsync(holon.Id, includeSubtree: false, knownCommitment: seen.Commitment)).Result.Status);
    }

    [Fact]
    public async Task AnUnchangedTreeIsVerifiedOnlyWithItsRoot()
    {
        var parent = await NewAsync("parent");
        var child = await NewAsync("child", parent.Id);
        var seen = await VerifyAsync(parent.Id);
        // The commitment covers the parent alone: the child could have been put back.
        var alone = (await _manager.VerifyOChainAsync(parent.Id, knownCommitment: seen.Commitment)).Result;
        Assert.Equal(OChainStatus.Consistent, alone.Status);
        Assert.Contains("knownRoot", Assert.Single(alone.NotProven));
        Assert.Equal(OChainStatus.Verified, (await _manager.VerifyOChainAsync(parent.Id, knownRoot: seen.Root)).Result.Status);
        child.Description = "saved again";
        await SaveAsync(child);
        var changed = (await _manager.VerifyOChainAsync(parent.Id, knownRoot: seen.Root)).Result;
        Assert.True(changed.Status == OChainStatus.Consistent && changed.RootChanged == true, changed.Message);
    }

    [Fact]
    public async Task AChildRemovedFromTheDatabaseIsNotHiddenByTheParentsCommitment()
    {
        var parent = await NewAsync("parent");
        var child = await NewAsync("child", parent.Id);
        var seen = await VerifyAsync(parent.Id);
        Assert.Equal(1, await SqlAsync("DELETE FROM Holon WHERE upper(Id)=upper($id)", ("$id", child.Id.ToString())));
        var alone = (await _manager.VerifyOChainAsync(parent.Id, knownCommitment: seen.Commitment)).Result;
        Assert.True(alone.Status == OChainStatus.Consistent, alone.Message);
        Assert.Contains("knownRoot", Assert.Single(alone.NotProven));
        var changed = (await _manager.VerifyOChainAsync(parent.Id, knownRoot: seen.Root)).Result;
        Assert.True(changed.Status == OChainStatus.Consistent && changed.RootChanged == true, changed.Message);
    }

    [Fact]
    public async Task AnchorsAreNotReadOrMadeWhileOChainIsOff()
    {
        var off = Manager(new OChainSettings { Anchoring = new OChainAnchoringSettings { Enabled = true, Providers = { "SolanaOASIS" } } });
        Assert.Equal("OCHAIN_OFF", (await off.GetOChainAnchorsAsync("2026122310")).ErrorCode);
        Assert.Equal("OCHAIN_OFF", (await off.GetOChainAnchorAsync(Guid.NewGuid())).ErrorCode);
        Assert.Equal("OCHAIN_OFF", (await off.AnchorHolonAsync(Guid.NewGuid(), _owner)).ErrorCode);
        Assert.Equal("OCHAIN_OFF", (await off.RetryOChainAnchorAsync(Guid.NewGuid(), _owner)).ErrorCode);
    }

    [Fact]
    public async Task ATreeWithTooManyLevelsIsRefused()
    {
        var root = await NewAsync("level 0");
        var parent = root.Id;
        for (var level = 1; level <= 257; level++) parent = (await NewAsync("level " + level, parent)).Id;
        Assert.Equal(OChainException.TooLargeCode, (await _manager.VerifyOChainAsync(root.Id)).ErrorCode);
    }

    private (PreparedStorageExecution Admission, List<UsageProviderReceipt> Receipts) Metered(params StorageAttemptTariff[] tariffs)
    {
        var receipts = new List<UsageProviderReceipt>();
        var outbox = new Mock<IUsageOutboxStore>();
        outbox.Setup(value => value.BeginProviderAttemptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<UsageProviderAttempt>(), It.IsAny<CancellationToken>()))
            .Returns(Task.CompletedTask);
        outbox.Setup(value => value.AppendReceiptAsync(It.IsAny<string>(), It.IsAny<string>(), It.IsAny<UsageProviderReceipt>(), It.IsAny<CancellationToken>()))
            .Callback<string, string, UsageProviderReceipt, CancellationToken>((_, _, row, _) => receipts.Add(row)).Returns(Task.CompletedTask);
        var handle = new UsageExecutionHandle(new UsageOutboxOperation
        {
            Id = "ochain", ExecutionOwner = "fixture", UserId = _owner.ToString("D"),
            Policy = new UsageEndpointPolicy { RequiresProviderMeasurement = true, MaximumProviderAttempts = 10, EstimatedCostUsd = 1, PricingCatalogueVersion = "storage-v1" }
        }, outbox.Object, new Web4UsageLedgerOptions(), new SubscriptionAuthorizationResult(), Mock.Of<IUsageReservationAuthority>());
        return (new PreparedStorageExecution(handle, "ochain", new Dictionary<ProviderType, string>(), new[] { ProviderType.SQLLiteDBOASIS }, null, tariffs, true), receipts);
    }

    [Fact]
    public async Task EveryReadOfACheckIsChargedLikeAnyOtherRead()
    {
        var root = await NewAsync("root");
        await NewAsync("child", root.Id);
        var (admission, receipts) = Metered(new StorageAttemptTariff(ProviderType.SQLLiteDBOASIS, "LoadHolon", 0.001m, "storage-v1"),
            new StorageAttemptTariff(ProviderType.SQLLiteDBOASIS, "LoadHolonsForParent", 0.01m, "storage-v1"));
        var verified = await admission.RunAsync(() => _manager.VerifyOChainAsync(root.Id));
        Assert.False(verified.IsError, verified.Message);
        Assert.Equal(2, verified.Result.CheckedHolons);
        // The holon itself, then one read for each level: the child, and nothing below it.
        Assert.Equal(new[] { 0.001m, 0.01m, 0.01m }, receipts.Select(row => row.ActualCostUsd));
    }

    [Fact]
    public async Task ACheckThatMayNotBeChargedReadsNothing()
    {
        var root = await NewAsync("root");
        var (admission, receipts) = Metered();
        var refused = await admission.RunAsync(() => _manager.VerifyOChainAsync(root.Id));
        Assert.True(refused.IsError);
        Assert.Null(refused.Result);
        Assert.Empty(receipts);
    }

    [Theory]
    [InlineData(CqlTextMiddleware.SqlPath, "query")]
    [InlineData(CqlTextMiddleware.AskPath, "question")]
    public async Task AQueryThatAsksForProofsIsRefusedWhileOChainIsOff(string path, string field)
    {
        var http = new DefaultHttpContext();
        http.Request.Method = "POST";
        http.Request.Path = path;
        http.Request.Body = new MemoryStream(System.Text.Encoding.UTF8.GetBytes("{\"" + field + "\":\"SELECT * FROM MongoDBOASIS\",\"includeProofs\":true}"));
        http.Items["Avatar"] = Mock.Of<IAvatar>();
        // No compiler and no AI client: the refusal comes before either is used.
        await new CqlTextMiddleware(_ => Task.CompletedTask).InvokeAsync(http, null!, null!);
        var outcome = Assert.IsType<CqlTextOutcome>(http.Items[CqlTextMiddleware.OutcomeKey]);
        Assert.Equal((409, "OCHAIN_OFF"), (outcome.Status, outcome.Code));
    }
}
