using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.RegularExpressions;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

string stage="OWNED_CONFIGURATION";
MongoDBOASIS provider=null;
try
{
    if(args.Length<4 || args.Length>5 || !Regex.IsMatch(args[0],"^oasis_startup_[0-9]+_[0-9]+$") || !Regex.IsMatch(args[1],"^startup_[a-f0-9]{20}$") || !Guid.TryParse(args[2],out var id) || id==Guid.Empty || !new[]{"seed","verify","corrupt","quests"}.Contains(args[3])) throw new InvalidOperationException();
    var dna=JsonConvert.DeserializeObject<OASISDNA>(Environment.GetEnvironmentVariable("OASIS_DNA_JSON") ?? throw new InvalidOperationException());
    var storage=dna?.OASIS?.StorageProviders?.MongoDBOASIS;
    if(storage?.DBName!=args[0]+"_avatars" || storage.ConnectionString!="mongodb://mongo:27017/?replicaSet=rs0") throw new InvalidOperationException();
    provider=new MongoDBOASIS(storage.ConnectionString,storage.DBName,dna);
    stage="NATIVE_ACTIVATION";
    var active=await provider.ActivateProviderAsync();if(active.IsError) throw new InvalidOperationException();
    stage="OWNED_AVATAR_LOAD";
    var loaded=await provider.LoadAvatarAsync(id);
    if(loaded.IsError || loaded.Result==null || loaded.Result.Id!=id || loaded.Result.Username!=args[1] || loaded.Result.AvatarType?.Value!=AvatarType.User) throw new InvalidOperationException();
    stage="SCOPED_PROVIDER_REGISTRATION";
    var providers=new ProviderManager(provider,dna);
    if(!providers.RegisterProvider(provider)) throw new InvalidOperationException();
    stage="SCOPED_PROVIDER_SELECTION";
    var selected=await providers.SetAndActivateCurrentStorageProviderAsync(ProviderType.MongoDBOASIS);
    if(selected.IsError || selected.Result!=provider) throw new InvalidOperationException();
    var holons=new HolonManager(provider,dna,providers);
    if(args[3]=="quests")
    {
        if(args.Length!=4) throw new InvalidOperationException();
        stage="NATIVE_QUEST_WRITERS";
        var manager=new EggsManager(provider,dna,providers);
        var questId=Guid.NewGuid();
        var quests=new List<EggQuest>
        {
            new EggQuest{Id=questId,AvatarId=id,QuestName="Owned persisted egg quest",Description="Native durable progress",IsActive=true,RequiredSteps=3,CompletedSteps=1,CreatedAt=DateTime.UtcNow},
            new EggQuest{Id=Guid.NewGuid(),AvatarId=id,QuestName="Inactive owned egg quest",IsActive=false,RequiredSteps=1,CreatedAt=DateTime.UtcNow}
        };
        var savedQuests=await manager.SaveEggQuestsAsync(id,quests);
        if(savedQuests.IsError || !savedQuests.Result) throw new InvalidOperationException();
        var savedBoard=await manager.SaveEggQuestLeaderboardAsync(id,new List<EggQuestLeaderboard>
        {
            new EggQuestLeaderboard{Id=Guid.NewGuid(),AvatarId=id,AvatarName=args[1],Score=75,Rank=1,LastUpdated=DateTime.UtcNow}
        });
        if(savedBoard.IsError || !savedBoard.Result) throw new InvalidOperationException();
        stage="NATIVE_QUEST_READBACK";
        var readManager=new EggsManager(provider,dna,providers);
        var current=await readManager.GetCurrentEggQuestsAsync(id);
        var board=await readManager.GetCurrentEggQuestLeaderboardAsync(id);
        if(current.IsError || current.Result?.Count!=1 || current.Result[0].Id!=questId || board.IsError || board.Result?.Count!=1 || board.Result[0].AvatarId!=id || board.Result[0].Score!=75) throw new InvalidOperationException();
        var stopped=await provider.DeActivateProviderAsync();if(stopped.IsError) throw new InvalidOperationException();provider=null;
        Console.WriteLine("OWNED_EGGS_NATIVE_PROOF:"+JsonConvert.SerializeObject(new{mode="quests",questId,activeQuests=1,leaderboardRows=1,score=75}));return 0;
    }
    stage="NATIVE_COLLECTION_READ";
    var settings=await holons.GetAllSettingsAsync(id,"Eggs");
    if(settings.IsError || settings.Result==null || !settings.Result.TryGetValue("collection",out var value)) throw new InvalidOperationException();
    var eggs=JsonConvert.DeserializeObject<List<Egg>>(value.ToString());
    if(eggs==null || eggs.Any(e=>e.AvatarId!=id)) throw new InvalidOperationException();
    Guid eggId;
    if(args[3]=="seed")
    {
        if(args.Length!=4 || eggs.Count!=1 || eggs[0].IsHatched || eggs[0].IsHatchable) throw new InvalidOperationException();
        eggId=Guid.NewGuid();
        eggs.Add(new Egg{Id=eggId,AvatarId=id,Name="Owned hatchable egg",EggType=EggType.Dragon,Rarity=EggRarity.Common,IsHatchable=true,DiscoveredAt=DateTime.UtcNow});
        stage="NATIVE_COLLECTION_SAVE";
        var saved=await holons.SaveSettingAsync(id,"Eggs","collection",JsonConvert.SerializeObject(eggs));
        if(saved.IsError || !saved.Result) throw new InvalidOperationException();
    }
    else
    {
        if(args.Length!=5 || !Guid.TryParse(args[4],out eggId)) throw new InvalidOperationException();
        var hatched=eggs.Single(e=>e.Id==eggId);
        if(!hatched.IsHatchable || !hatched.IsHatched || !hatched.HatchedAt.HasValue || eggs.Count!=2 || eggs.Any(e=>e.Id!=eggId&&e.IsHatched)) throw new InvalidOperationException();
        if(args[3]=="corrupt")
        {
            stage="OWNED_INVALID_COLLECTION_SAVE";
            var saved=await holons.SaveSettingAsync(id,"Eggs","collection","{owned-invalid-json");
            if(saved.IsError || !saved.Result) throw new InvalidOperationException();
        }
    }
    stage="NATIVE_DEACTIVATION";
    var closed=await provider.DeActivateProviderAsync();if(closed.IsError) throw new InvalidOperationException();provider=null;
    Console.WriteLine("OWNED_EGGS_NATIVE_PROOF:"+JsonConvert.SerializeObject(new { id=eggId, mode=args[3] }));return 0;
}
catch
{
    Console.Error.WriteLine("EGGS_BOOTSTRAP_FAILURE:"+stage);return 1;
}
finally
{
    if(provider!=null)await provider.DeActivateProviderAsync();
}
