using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Serialization;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Holon types without a parameterless constructor (STAR's celestial classes) must survive every copy.</summary>
public class HolonConstructorlessCopyTests
{
    public sealed class OptionalArgumentsHolon : Holon
    {
        public OptionalArgumentsHolon(IHolonMarker? parent = null) { Name = "from constructor"; Tags.Add("default"); }
        public OptionalArgumentsHolon(Guid id, IHolonMarker? parent = null) : this(parent) { Id = id; }
        public List<string> Tags { get; set; } = new();
    }

    public sealed class RequiredArgumentsHolon : Holon
    {
        public RequiredArgumentsHolon(Guid id, int level) { Id = id; Level = level; }
        public RequiredArgumentsHolon(string key, int level) { Level = level; }
        public int Level { get; set; }
    }

    public interface IHolonMarker { }

    [Fact]
    public void OptionalArgumentConstructorsRoundTripTheStoredValues()
    {
        var id = Guid.NewGuid();
        var row = new OptionalArgumentsHolon(id) { Name = "stored", Tags = new() { "a", "b" } };

        var copy = StoredRecordJson.Deserialize<OptionalArgumentsHolon>(StoredRecordJson.Serialize(row));

        copy.Id.Should().Be(id);
        copy.Name.Should().Be("stored");
        copy.Tags.Should().Equal("a", "b");
    }

    [Fact]
    public void RequiredArgumentConstructorsRoundTripTheStoredValues()
    {
        var id = Guid.NewGuid();
        var row = new RequiredArgumentsHolon(id, 8);

        var copy = StoredRecordJson.Deserialize<RequiredArgumentsHolon>(StoredRecordJson.Serialize(row));

        copy.Id.Should().Be(id);
        copy.Level.Should().Be(8);
    }

    [Fact]
    public void ChangeTrackingRestoresSuchAHolonFromItsAcceptedSnapshot()
    {
        var row = new OptionalArgumentsHolon(Guid.NewGuid()) { Name = "accepted" };
        row.AcceptChanges();
        row.Name = "edited";

        row.RejectChanges().IsError.Should().BeFalse();
        row.Name.Should().Be("accepted");
        row.Tags.Should().Equal("default");
    }
}
