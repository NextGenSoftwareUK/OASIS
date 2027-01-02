using NextGenSoftware.OASIS.API.Core.Managers;

public sealed class NestGoalTests
{
    private readonly Guid owner = Guid.NewGuid();

    private Egg Friend(string element) => new Egg {
        Id = Guid.NewGuid(), AvatarId = owner, Nest = new PetNest(), IsHatched = true,
        HatchedPets = new() { new Pet { Id = Guid.NewGuid(), Element = element } }
    };

    [Fact]
    public void FirstFriendUsesConfirmedActivitiesInAnyOrderWithoutAwardingAgain()
    {
        var egg = Friend("Earth");
        egg.IsHatched = false;
        var first = EggsManager.NestGoals(owner, Array.Empty<Egg>())[0];
        Assert.Equal(0, first.CompletedSteps);
        Assert.Equal(1, EggsManager.NestGoals(owner, new[]{egg})[0].CompletedSteps);
        egg.IsHatched = true;
        var progress = egg.HatchedPets[0].Progress;
        progress.PlayedUtc = DateTime.UtcNow.AddDays(-1);
        var goal = EggsManager.NestGoals(owner, new[]{egg})[0];
        Assert.Equal(3, goal.CompletedSteps);
        Assert.Contains("feed", goal.Description);
        progress.FedUtc = DateTime.UtcNow;
        progress.ExploredUtc = DateTime.UtcNow;
        foreach (var _ in Enumerable.Range(0,2))
        {
            goal = EggsManager.NestGoals(owner, new[]{egg})[0];
            Assert.Equal(first.Id, goal.Id);
            Assert.Equal(owner, goal.AvatarId);
            Assert.Equal(5, goal.CompletedSteps);
            Assert.True(goal.IsCompleted);
            Assert.Empty(goal.Rewards);
            Assert.Equal(0, egg.HatchedPets[0].Experience);
        }
    }

    [Fact]
    public void ElementsCountOnlyDistinctHatchedFriendsInOwnedNests()
    {
        var other = Friend("Water");
        other.AvatarId = Guid.NewGuid();
        var legacy = Friend("Earth");
        legacy.Nest = null;
        var fire = Friend("Fire");
        var eggs = new List<Egg>{other, legacy, fire, fire, Friend(" fire "), Friend("Air")};
        var goal = EggsManager.NestGoals(owner, eggs)[1];
        Assert.Equal(2, goal.CompletedSteps);
        Assert.False(goal.IsCompleted);
        eggs.Add(Friend("Water"));
        eggs.Add(Friend("Earth"));
        goal = EggsManager.NestGoals(owner, eggs)[1];
        Assert.Equal(3, goal.CompletedSteps);
        Assert.True(goal.IsCompleted);
    }
}
