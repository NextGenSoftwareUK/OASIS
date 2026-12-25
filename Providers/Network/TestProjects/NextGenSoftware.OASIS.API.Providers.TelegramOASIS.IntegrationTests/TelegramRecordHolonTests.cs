using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;

namespace NextGenSoftware.OASIS.API.Providers.TelegramOASIS.IntegrationTests;

/// <summary>Telegram links, groups and achievements as holons on a disposable local MongoDB (never the shared Atlas cluster).</summary>
[TestClass, DoNotParallelize]
public class TelegramRecordHolonTests
{
    [TestMethod]
    public async Task LinksGroupsAndAchievementsAreHolonsAndConcurrentChangesAreNotLost()
    {
        var mongo = Environment.GetEnvironmentVariable("OASIS_TELEGRAM_CONFORMANCE_MONGO");
        Assert.IsFalse(string.IsNullOrWhiteSpace(mongo), "Set OASIS_TELEGRAM_CONFORMANCE_MONGO to a disposable local MongoDB.");
        Assert.IsTrue(new Uri(mongo!.Replace("mongodb://", "http://")).IsLoopback, "Only a disposable loopback MongoDB may be used.");

        var dna = new OASISDNA { OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS { StorageProviders = new StorageProviderSettings() } };
        var store = new MongoDBOASIS.MongoDBOASIS(mongo, "telegram_records_" + Guid.NewGuid().ToString("N"), dna);
        Assert.IsFalse((await store.ActivateProviderAsync()).IsError);
        var provider = new TelegramOASISProvider("123456:ci-local-holon-store-only", "http://127.0.0.1/unused", mongo)
        {
            RecordStore = new HolonManager(store, dna)
        };

        var avatar = Guid.NewGuid();
        Assert.IsFalse((await provider.LinkTelegramToAvatarAsync(42, "user", "Test", "User", avatar)).IsError);
        Assert.AreEqual(avatar, (await provider.GetTelegramAvatarByTelegramIdAsync(42)).Result.OasisAvatarId);

        var group = await provider.CreateGroupAsync("goals", "d", avatar, 7);
        Assert.IsFalse(group.IsError, group.Message);
        var joins = await Task.WhenAll(Enumerable.Range(1, 5).Select(i => provider.AddMemberToGroupAsync(group.Result.Id, i)));
        Assert.IsTrue(joins.All(j => !j.IsError), string.Join(" | ", joins.Select(j => j.Message)));
        Assert.AreEqual(5, (await provider.GetGroupAsync(group.Result.Id)).Result.MemberIds.Count);
        Assert.AreEqual(1, (await provider.GetUserGroupsAsync(3)).Result.Count);

        var achievement = await provider.CreateAchievementAsync(new Models.Achievement { UserId = avatar, GroupId = group.Result.Id });
        Assert.IsFalse(achievement.IsError, achievement.Message);
        var checkedIn = await provider.AddCheckInAsync(achievement.Result.Id, "done", 5);
        Assert.IsFalse(checkedIn.IsError, checkedIn.Message);
        Assert.AreEqual(1, (await provider.GetUserAchievementsAsync(avatar)).Result.Single().Checkins.Count);
    }
}
