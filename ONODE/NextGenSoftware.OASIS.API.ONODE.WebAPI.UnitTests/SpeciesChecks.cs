using Xunit;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Places;
using System.Text.Json;

public class SpeciesChecks
{
    [Fact]
    public void OnlyNamesFromDistinctPresentOpenRecords()
    {
        using var doc=JsonDocument.Parse("""
        {"results":[
        {"speciesKey":60,"species":"Bellis perennis","kingdom":"Plantae","occurrenceStatus":"DETECTED","license":"http://creativecommons.org/publicdomain/zero/1.0/legalcode","recordedBy":"private"},
        {"speciesKey":60,"species":"Duplicate","kingdom":"Plantae","occurrenceStatus":"PRESENT","license":"http://creativecommons.org/publicdomain/zero/1.0/legalcode"},
        {"speciesKey":61,"species":"Test","kingdom":"Plantae","occurrenceStatus":"ABSENT","license":"http://creativecommons.org/publicdomain/zero/1.0/legalcode"},
        {"speciesKey":62,"species":"Test","kingdom":"Plantae","occurrenceStatus":"PRESENT"}]}
        """);
        var rows=LocalSpecies.Parse(doc.RootElement);
        Assert.Equal(new LocalSpecies(60,"Bellis perennis","Plant"),Assert.Single(rows));
        Assert.DoesNotContain("private",JsonSerializer.Serialize(rows));
    }
}
