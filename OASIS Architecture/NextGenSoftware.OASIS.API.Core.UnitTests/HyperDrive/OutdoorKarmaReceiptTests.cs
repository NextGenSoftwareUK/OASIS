using System.Security.Cryptography;
using System.Text;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Serialization;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public sealed partial class HyperDriveProviderExecutionTests
{
    [Theory]
    [InlineData(false,0)]
    [InlineData(false,3)]
    [InlineData(true,0)]
    public async Task OutdoorReceiptSurvivesRestartAndRepairsMissingAudit(bool failFirstProjection,int rejectWrite)
    {
        var actor = Guid.NewGuid();
        var ledgerId = new Guid(MD5.HashData(Encoding.UTF8.GetBytes($"settings:{actor}:karma")));
        var detail = new AvatarDetail { Id = actor, Karma = 1000, XP = 222 };
        var stored = new Dictionary<Guid,string> { [ledgerId] = StoredRecordJson.Serialize(new Holon {
            Id = ledgerId, Name = $"settings_avatar_{actor}_karma", CreatedByAvatarId = actor,
            MetaData = new() { ["totalKarma"] = 1000L, ["history"] = new List<Dictionary<string,object>>() }
        }) };
        var ledgerWrites = 0; var detailWrites = 0;
        var provider = CreateQueryableProvider(ProviderType.OracleDBOASIS,"acknowledged-total-control");
        DeclareLeafChildReadContract(provider);
        var boards = new Dictionary<Guid,IHolon>();
        int attempts=0;
        MessagingQueryProviderDouble.AttachConditionalStore(provider,boards,
            _=>++attempts==rejectWrite ? "Temporary board outage" : null);
        OASISResult<IHolon> Read(Guid id)
        {
            if (boards.TryGetValue(id,out var board)) return new(board);
            if (!stored.TryGetValue(id,out var json))
                return new() { IsError=true, ErrorCode=OASISResultErrorCodes.RecordNotFound };
            return new(LeafSettingsObservation(id,StoredRecordJson.Deserialize<Holon>(json)));
        }
        OASISResult<IHolon> Save(IHolon row)
        {
            stored[row.Id] = StoredRecordJson.Serialize(row);
            if (row.Id == ledgerId) ledgerWrites++;
            return new(StoredRecordJson.Deserialize<Holon>(stored[row.Id])) { IsSaved = true, SavedCount = 1 };
        }
        provider.Setup(p=>p.LoadHolon(It.IsAny<Guid>(),false,true,0,true,false,0))
            .Returns((Guid id,bool a,bool b,int c,bool d,bool e,int f)=>Read(id));
        provider.Setup(p=>p.LoadHolonAsync(It.IsAny<Guid>(),false,true,0,true,false,0))
            .ReturnsAsync((Guid id,bool a,bool b,int c,bool d,bool e,int f)=>Read(id));
        foreach (var children in new[] { false,true })
        {
            provider.Setup(p=>p.SaveHolon(It.IsAny<IHolon>(),children,true,0,true,false))
                .Returns((IHolon row,bool a,bool b,int c,bool d,bool e)=>Save(row));
            provider.Setup(p=>p.SaveHolonAsync(It.IsAny<IHolon>(),children,true,0,true,false))
                .ReturnsAsync((IHolon row,bool a,bool b,int c,bool d,bool e)=>Save(row));
        }

        bool offline = failFirstProjection;
        provider.Setup(p=>p.LoadAvatarDetailAsync(actor,0)).ReturnsAsync(() => offline
            ? new OASISResult<IAvatarDetail> { IsError=true, Message="Unavailable" }
            : new OASISResult<IAvatarDetail>(detail));
        provider.Setup(p=>p.SaveAvatarDetailAsync(It.IsAny<IAvatarDetail>())).ReturnsAsync((IAvatarDetail row)=> {
            detailWrites++;
            detail=(AvatarDetail)row;
            return new OASISResult<IAvatarDetail>(row) { IsSaved=true, SavedCount=1 };
        });
        var dna = CreateDna(HyperDriveModes.V2);
        var providers = new ProviderManager(null,dna) { IsAutoFailOverEnabled=false, IsAutoReplicationEnabled=false, IsAutoLoadBalanceEnabled=false };
        providers.RegisterProvider(provider.Object);
        providers.SetAndActivateCurrentStorageProvider(provider.Object);
        KarmaManager Restart() => new KarmaManager(provider.Object,dna,providers);
        Guid walk=Guid.NewGuid();
        var first=await Restart().CreditOutdoorActivityAsync(actor,walk,KarmaTypePositive.Walking100Steps);
        Assert.True(first.IsError==(failFirstProjection || rejectWrite>0),first.Message);
        Assert.Equal(1,ledgerWrites);
        offline=false;
        var manager=Restart();
        if (rejectWrite>0)
        {
            Assert.Equal(4,boards.Count);
            var recovered=await manager.CreditOutdoorActivityAsync(actor,walk,KarmaTypePositive.Walking100Steps);
            Assert.False(recovered.IsError,recovered.Message);
            Assert.Equal(5,boards.Count);
            Assert.Equal(6,attempts);
            Assert.Equal(1,ledgerWrites);
            Assert.Equal(1,detailWrites);
            Assert.Equal(1010,recovered.Result.TotalKarma);
        }
        var nature=await manager.CreditOutdoorActivityAsync(actor,Guid.NewGuid(),KarmaTypePositive.SpendingTimeInNature);
        Assert.False(nature.IsError,nature.Message);
        var conflict=await manager.CreditOutdoorActivityAsync(actor,walk,KarmaTypePositive.SpendingTimeInNature);
        Assert.True(conflict.IsError);
        var replay=await manager.CreditOutdoorActivityAsync(actor,walk,KarmaTypePositive.Walking100Steps);
        Assert.False(replay.IsError,replay.Message);
        Assert.Equal(1021,replay.Result.TotalKarma);
        Assert.Equal(1021,detail.Karma);
        Assert.Equal(2,detailWrites);
        Assert.Equal(2,ledgerWrites);
        Assert.Equal(5,boards.Count);
        foreach(var board in boards.Values)
        {
            var entries=Newtonsoft.Json.JsonConvert.DeserializeObject<List<LeaderboardEntry>>(board.MetaData["entries"].ToString());
            Assert.Equal(21,Assert.Single(entries).Score);
        }
        Assert.Equal(2,detail.KarmaAkashicRecords.Count);
        Assert.Equal(1010,detail.KarmaAkashicRecords.Single(r=>r.Karma==10).TotalKarma);
        Assert.True((await manager.CreditOutdoorActivityAsync(actor,Guid.Empty,KarmaTypePositive.Walking100Steps)).IsError);
        Assert.True((await manager.CreditOutdoorActivityAsync(actor,Guid.NewGuid(),KarmaTypePositive.Other)).IsError);
    }
}
