using HotChocolate.Language;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class GraphQlPlacesCatalogueOperationTests
{
    [Theory]
    [InlineData("{ placesNearby { json } }", null, true)]
    [InlineData("query Look { near: placesNearby { json } }", "Look", true)]
    [InlineData("query A { ...F } fragment F on Query { ... on Query { placesNearby { json } } }", "A", true)]
    [InlineData("query A { placesNearby { json } } query B { placesVisits { json } }", "A", true)]
    [InlineData("query A { placesNearby { json } } query B { placesVisits { json } }", "B", false)]
    [InlineData("query A { placesNearby { json } } query B { placesVisits { json } }", null, false)]
    [InlineData("{ placesNearby { json } ...F } fragment F on Query { placesVisits { json } }", null, false)]
    [InlineData("{ placesNearby: placesVisits { json } }", null, false)]
    [InlineData("mutation { observePlace { json } }", null, false)]
    [InlineData("{ placesNearby { json } ...Missing }", null, false)]
    public void Classifies_selected_root_fields(string query, string? operationName, bool expected)
    {
        Assert.Equal(expected,
            GraphQlPlacesCatalogueOperation.IsCatalogueOnly(Utf8GraphQLParser.Parse(query), operationName));
    }
}
