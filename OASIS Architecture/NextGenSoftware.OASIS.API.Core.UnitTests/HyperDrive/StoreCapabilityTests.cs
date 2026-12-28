using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

public class StoreCapabilityTests
{
    private static readonly string[] Container =
    {
        "20 1 0:30 / / rw - overlay overlay rw",
        "21 20 8:1 / /data rw - ext4 /dev/sda1 rw",
        "22 20 0:31 / /dev/shm rw - tmpfs shm rw"
    };

    [Theory]
    [InlineData("/data/oasis.db", true)]
    [InlineData("/app/oasis.db", false)]
    [InlineData("/database/oasis.db", false)]
    [InlineData("/dev/shm/oasis.db", false)]
    public void AFileSurvivesARestartOnlyOnAMountThatDoes(string path, bool survives)
        => DiskDurability.SurvivesRestart(path, Container).Should().Be(survives);

    [Fact]
    public void ADataDirectoryWithNothingMountedOnItIsNotDurable()
        => DiskDurability.SurvivesRestart("/data/oasis.db", new[] { Container[0] }).Should().BeFalse();

    [Fact]
    public void AStoreThatDeclaresNothingCanDoNothing()
    {
        var none = new RecordStoreCapabilities();
        (none.CanTakeCopies || none.CanTakeSaves || none.CanVote).Should().BeFalse();
    }

    [Fact]
    public void AStoreWhoseDiskIsLostTakesCopiesButNoSaves()
    {
        var store = new RecordStoreCapabilities { HasAtomicWrites = true, HasLinearizableReads = true, IsPrivate = true, IsShared = true };
        store.CanTakeCopies.Should().BeTrue();
        store.CanTakeSaves.Should().BeFalse();
        store.SurvivesRestart = true;
        store.CanVote.Should().BeTrue();
        store.IsShared = false;
        store.CanVote.Should().BeFalse();
        store.IsShared = true;
        store.IsPrivate = false;
        store.CanVote.Should().BeFalse();
    }
}
