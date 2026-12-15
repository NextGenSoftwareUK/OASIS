using System.Text;
using FluentAssertions;
using Microsoft.AspNetCore.Http;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public class CqlTextCompilerTests
{
    private readonly CqlTextCompiler compiler = new();

    [Fact]
    public void NamedAskRowSearchRequiresTheSelectedSourcesAndSharedPredicate()
    {
        var providers = new[] { "MongoDBOASIS", "Neo4jOASIS" };
        var catalogue = System.Text.Json.JsonSerializer.Serialize(providers.Select(provider => new
        {
            provider, available = true, federationAvailable = true
        }));
        var singleSourceOnly = catalogue.Replace("\"federationAvailable\":true", "\"federationAvailable\":false");
        compiler.RowSearchPrompt(singleSourceOnly, providers).Should().BeNull();
        compiler.RowSearchPrompt(singleSourceOnly, ["MongoDBOASIS"]).Should().NotBeNull();
        var scope = compiler.RowSearchPrompt(catalogue, providers);
        scope.Should().NotBeNull();
        scope.Value.Fields.Should().Equal("Id", "Name");
        scope.Value.Prompt.Should().Contain("MongoDBOASIS, Neo4jOASIS");

        CqlTextCompiler.MatchesRowSearch(
            compiler.Compile("SELECT * FROM MongoDBOASIS, Neo4jOASIS WHERE Name LIKE '%orchard%' LIMIT 2"),
            providers, scope.Value.Fields).Should().BeTrue();
        CqlTextCompiler.MatchesRowSearch(
            compiler.Compile("SELECT * FROM MongoDBOASIS WHERE Name = 'Orchard' LIMIT 1"),
            providers, scope.Value.Fields).Should().BeFalse();
        CqlTextCompiler.MatchesRowSearch(
            compiler.Compile("SELECT * FROM MongoDBOASIS, Neo4jOASIS WHERE Version = 1 LIMIT 2"),
            providers, scope.Value.Fields).Should().BeFalse();
        compiler.RowSearchPrompt(catalogue, ["MongoDBOASIS", "SQLServerDBOASIS"]).Should().BeNull();
    }

    [Theory]
    [InlineData("PolygonOASIS", "PolygonAccountAddress", "218da804-89fd-863e-9df4-cb8ff525994d")]
    [InlineData("ArbitrumOASIS", "ArbitrumAccountAddress", "5b2c001e-bf19-8ef7-8988-2b12937ac5a5")]
    public void ReviewedHeaderProfilesRetainTheirGuidSqlAndTheDefaultAccountContract(string provider, string field, string id)
    {
        var catalogue = System.Text.Json.JsonSerializer.Serialize(new[] { new
        {
            provider, available = true, queryOnly = true, examples = new[] { new
            {
                id = "public-records", operation = "Rows", request = new
                {
                    provider, orderBy = "None", includeMetadata = true,
                    filters = new[] { new { field = "Id", scalar = "Guid", @operator = "Equal", value = id } }
                }
            } }
        } });
        var header = compiler.Compile($"SELECT * FROM {provider} WHERE Id = '{id}' LIMIT 1", sourcesJson: catalogue);
        header.Body.GetProperty("filters")[0].GetProperty("value").GetString().Should().Be(id);
        compiler.SystemPrompt(catalogue, provider).Should().Contain(provider + ":Id").And.NotContain(field);
        var account = compiler.Compile(
            $"SELECT * FROM {provider} WHERE metadata.{field} = '0x000000000000000000000000000000000000dEaD' LIMIT 1");
        account.Body.GetProperty("filters")[0].GetProperty("metadataPath")[0].GetString().Should().Be(field);
        var invalid = () => compiler.Compile(
            $"SELECT * FROM {provider} WHERE metadata.{field} = '0x000000000000000000000000000000000000dEaD' LIMIT 1",
            sourcesJson: catalogue);
        invalid.Should().Throw<CqlTextException>();
    }

    [Fact]
    public void FocusedAskUsesOnlyReadyGuidSourcesAndRetainsTheExactLookup()
    {
        var providers = new[] { "MongoDBOASIS", "Neo4jOASIS" };
        const string sources = """
            [{"provider":"MongoDBOASIS","available":true,"federationAvailable":true},
             {"provider":"Neo4jOASIS","available":true,"federationAvailable":true},
             {"provider":"SQLLiteDBOASIS","available":false}]
            """;
        var unavailable = sources.Replace("\"federationAvailable\":true", "\"federationAvailable\":false");
        compiler.PointLookupPrompt(unavailable, providers).Should().BeNull();
        var prompt = compiler.PointLookupPrompt(sources, providers);
        prompt.Should().Contain("MongoDBOASIS, Neo4jOASIS").And.NotContain("UNION").And.NotContain("SQLLiteDBOASIS");
        compiler.PointLookupPrompt(sources, ["MongoDBOASIS", "SQLLiteDBOASIS"]).Should().BeNull();
        compiler.PointLookupPrompt(sources, ["MongoDBOASIS", "UnknownOASIS"]).Should().BeNull();

        var expectedId = Guid.Parse("1b216cb4-9d2a-4594-b08d-a12de58db311");
        var otherId = Guid.Parse("26ec08ed-fb88-4fa5-8040-e80be5682723");
        compiler.PointLookupPrompt(sources, providers, expectedId).Should()
            .Contain($"WHERE Id = '{expectedId:D}' LIMIT 2").And.NotContain("<exact GUID>");
        var exact = compiler.Compile($"SELECT * FROM MongoDBOASIS, Neo4jOASIS WHERE Id = '{expectedId:D}' LIMIT 2");
        CqlTextCompiler.MatchesPointLookup(exact, providers, expectedId).Should().BeTrue();
        CqlTextCompiler.MatchesPointLookup(exact, providers, otherId).Should().BeFalse();
        CqlTextCompiler.MatchesPointLookup(exact, ["MongoDBOASIS", "SQLLiteDBOASIS"], expectedId).Should().BeFalse();
        var broader = compiler.Compile($"SELECT * FROM MongoDBOASIS, Neo4jOASIS WHERE Id IN ('{expectedId:D}', '{otherId:D}') LIMIT 2");
        CqlTextCompiler.MatchesPointLookup(broader, providers, expectedId).Should().BeFalse();
    }

    [Fact]
    public void NamedLikeCollationsMatchNativeWireOperations()
    {
        const string prefix = "SELECT * FROM MongoDBOASIS WHERE Name ";
        foreach (var pair in new[]
        {
            ("COLLATE Ordinal LIKE 'Ab%'", "LIKE 'Ab%'"),
            ("COLLATE OrdinalIgnoreCase LIKE 'A!_%' ESCAPE '!'", "ILIKE 'A!_%' ESCAPE '!'"),
            ("COLLATE OrdinalIgnoreCase NOT LIKE 'Ab_'", "NOT ILIKE 'Ab_'")
        })
        {
            var actual = compiler.Compile(prefix + pair.Item1 + " LIMIT 5");
            var expected = compiler.Compile(prefix + pair.Item2 + " LIMIT 5");
            actual.Path.Should().Be(expected.Path);
            actual.Body.GetRawText().Should().Be(expected.Body.GetRawText());
        }

        foreach (var predicate in new[] { "Name COLLATE unknown LIKE 'a'", "Name COLLATE Ordinal ILIKE 'a'",
            "Version COLLATE Ordinal LIKE 'a'", "Name COLLATE Ordinal = 'a'" })
        {
            Action compile = () => compiler.Compile("SELECT * FROM MongoDBOASIS WHERE " + predicate + " LIMIT 5");
            compile.Should().Throw<CqlTextException>();
        }
    }

    [Fact]
    public void RowQueryCompilesToTheLeafEndpoint()
    {
        var query = compiler.Compile("SELECT * FROM MongoDBOASIS LIMIT 5");
        query.Path.Should().Be("data/query-cql");
        query.Body.GetProperty("take").GetInt32().Should().Be(5);
        query.Body.GetProperty("provider").GetString().Should().Be("MongoDBOASIS");
    }

    [Fact]
    public void CountCompilesToTheScalarEndpoint()
        => compiler.Compile("SELECT COUNT(*) AS Total FROM MongoDBOASIS").Path.Should().Be("data/query-cql/scalar");

    [Fact]
    public void NamedParametersAreBound()
        => compiler.Compile("SELECT * FROM SQLLiteDBOASIS WHERE Version >= @minimum LIMIT 5", "{\"minimum\":2}")
            .Body.GetRawText().Should().Contain("\"value\":2");

    [Theory]
    [InlineData("SELECT * FROM StarknetOASIS WHERE metadata.StarknetContractAddress = '0x1' LIMIT 1")]
    [InlineData("SELECT * FROM MongoDBOASIS, Neo4jOASIS LIMIT 5")]
    public void BigIntProfilesAndFederationCompile(string text)
    {
        Action compile = () => compiler.Compile(text);
        if (text.Contains("Neo4j")) compiler.Compile(text).Path.Should().Be("data/query-cql/federation");
        else
        {
            // Either accepted or refused with a parser message; never an engine failure.
            try { compile(); }
            catch (CqlTextException error) { error.Message.Should().NotBeNullOrWhiteSpace(); }
        }
    }

    [Fact]
    public void InvalidSqlGivesTheParserMessage()
    {
        Action compile = () => compiler.Compile("DELETE FROM MongoDBOASIS");
        compile.Should().Throw<CqlTextException>().Which.Message.Should().NotBeNullOrWhiteSpace();
    }

    [Fact]
    public void NamedCollationAskPromptUsesTheBackendGrammar()
    {
        var prompt = compiler.AskPrompt("MongoDBOASIS");
        prompt.Should().Contain("COLLATE Ordinal LIKE")
            .And.Contain("COLLATE OrdinalIgnoreCase LIKE")
            .And.Contain("Return UNSUPPORTED for locale-specific, accent-insensitive or normalization-aware matching.");
    }

    [Fact]
    public void AskPromptRetainsTheMappedComputedReductionContract()
    {
        var prompt = compiler.AskPrompt("MongoDBOASIS");
        prompt.Should().Contain("MIN and MAX also accept text COALESCE")
            .And.Contain("SUM and AVG also accept INT32 COALESCE")
            .And.Contain("WITH VIRTUAL MAPPING '<selected-mapping-id>'")
            .And.Contain("return UNSUPPORTED for text SUM/AVG");
    }

    [Fact]
    public void AskPromptUsesQualifiedMixedComputedGroupingKeys()
    {
        var prompt = compiler.AskPrompt("Neo4jOASIS");
        prompt.Should().Contain("Mixed computed grouping keys and SELECT DISTINCT keys admit text COALESCE")
            .And.Contain("Group by the selected alias")
            .And.Contain("WITH VIRTUAL MAPPING '<selected-mapping-id>' GROUP BY Region")
            .And.Contain("grouped COUNT(value)", because: "the qualified reduction guidance is present")
            .And.NotContain("UNSUPPORTED for text SUM/AVG or computed grouping");
    }

    [Fact]
    public void AskPromptUsesQualifiedMixedComputedGroupedReductions()
    {
        var prompt = compiler.AskPrompt("Neo4jOASIS");
        prompt.Should().Contain("grouped COUNT(value) and COUNT(DISTINCT value) may also use admitted computed inputs")
            .And.Contain("SUM and AVG accept INT32 COALESCE with a literal INT32 replacement")
            .And.Contain("WITH VIRTUAL MAPPING '<selected-mapping-id>' GROUP BY Team HAVING Total >= 1")
            .And.NotContain("Computed grouped aggregate inputs, other numeric domains");
    }

    [Fact]
    public void AskPromptContainsTheDatabaseRules()
        => compiler.AskPrompt("MongoDBOASIS").Should().Contain("FROM MongoDBOASIS").And.Contain("UNSUPPORTED");

    [Fact]
    public void SystemPromptListsOnlyReadySources()
    {
        compiler.SystemPrompt("[{\"provider\":\"MongoDBOASIS\",\"available\":true},{\"provider\":\"Neo4jOASIS\",\"available\":false}]")
            .Should().Contain("Use only these currently available WEB4 providers: MongoDBOASIS.");
        compiler.SystemPrompt("[]").Should().BeNull();
    }

    [Fact]
    public void LiveBoundedIdentityCatalogueSuppliesSqlAndAskWithoutExpandingItsQueryShape()
    {
        const string sources = """
            [{ "provider":"XataOASIS", "available":true, "queryOnly":true, "examples":[
                { "id":"public-records", "operation":"Rows", "request":{ "provider":"XataOASIS",
                    "orderBy":"None", "includeMetadata":true, "take":25,
                    "filters":[{ "field":"Id", "scalar":"Guid", "operator":"In", "value":[
                        "11111111-1111-4111-8111-111111111111", "22222222-2222-4222-8222-222222222222"] }] } } ] }]
            """;
        var text = compiler.ExampleTexts(sources)["XataOASIS/public-records"];
        text.Should().StartWith("SELECT * FROM XataOASIS WHERE Id IN (");
        var compiled = compiler.Compile(text, sourcesJson: sources);
        compiled.Path.Should().Be("data/query-cql");
        compiled.Body.GetProperty("orderBy").GetString().Should().Be("None");
        var filter = compiled.Body.GetProperty("filters")[0];
        filter.GetProperty("scalar").GetString().Should().Be("Guid");
        filter.GetProperty("value").GetArrayLength().Should().Be(2);
        compiler.MatchesPublicExample(compiled, sources, "XataOASIS").Should().BeTrue();
        compiler.SystemPrompt(sources, "XataOASIS", publicExample: true).Should()
            .Contain(text).And.NotContain("metadata.Id").And.NotContain("TIMEOUT 30000");
        var deadlineSource = sources.Replace("\"orderBy\":\"None\",", "\"orderBy\":\"None\",\"maximumDurationMilliseconds\":30000,");
        var deadlineText = compiler.ExampleTexts(deadlineSource)["XataOASIS/public-records"];
        compiler.SystemPrompt(deadlineSource, "XataOASIS", publicExample: true).Should()
            .Contain(deadlineText).And.Contain("LIMIT 25 TIMEOUT 30000");

        Action unbounded = () => compiler.Compile("SELECT * FROM XataOASIS LIMIT 2", sourcesJson: sources);
        unbounded.Should().Throw<CqlTextException>().WithMessage("*bounded Id*");
        Action sorted = () => compiler.Compile(text.Replace(" LIMIT", " ORDER BY Id LIMIT"), sourcesJson: sources);
        sorted.Should().Throw<CqlTextException>().WithMessage("*bounded Id*");
        var offline = sources.Replace("\"available\":true", "\"available\":false");
        compiler.ExampleTexts(offline).Should().BeEmpty();
        compiler.SystemPrompt(offline, "XataOASIS").Should().BeNull();
    }

    [Theory]
    [InlineData("UpstashOASIS")]
    [InlineData("FirebaseOASIS")]
    [InlineData("LitestreamOASIS")]
    [InlineData("RavenDBOASIS")]
    [InlineData("AzureCosmosDBOASIS")]
    [InlineData("AWSOASIS")]
    [InlineData("SupabaseOASIS")]
    [InlineData("DynamoDBOASIS")]
    [InlineData("CouchbaseOASIS")]
    public void OrdinaryTextRequiresAReadyReviewedIdentityCatalogue(string provider)
    {
        const string id = "11111111-1111-4111-8111-111111111111";
        var query = $"SELECT * FROM {provider} WHERE Id = '{id}' LIMIT 1";
        var source = """
            [{"provider":"DEMO_PROVIDER","available":true,"queryOnly":false,"federationAvailable":true,
              "examples":[{"id":"public-records","operation":"Rows","request":{
                "provider":"DEMO_PROVIDER","orderBy":"None","take":1,"includeMetadata":true,
                "filters":[{"field":"Id","scalar":"Guid","operator":"Equal","value":"11111111-1111-4111-8111-111111111111"}]}}]}]
            """.Replace("DEMO_PROVIDER", provider);
        var compiled = compiler.Compile(query, sourcesJson: source);
        compiled.Path.Should().Be("data/query-cql");
        compiled.Body.GetProperty("filters")[0].GetProperty("value").GetString().Should().Be(id);
        compiler.MatchesPublicExample(compiled, source, provider).Should().BeTrue();
        compiler.SystemPrompt(source, provider, publicExample: true).Should()
            .Contain(query).And.NotContain("metadata.Id");

        var privateId = Guid.Parse("1b216cb4-9d2a-4594-b08d-a12de58db311");
        string[] providers = ["MongoDBOASIS", "Neo4jOASIS", "SQLLiteDBOASIS", provider];
        var sharedSources = """
            [{"provider":"MongoDBOASIS","available":true,"federationAvailable":true},
             {"provider":"Neo4jOASIS","available":true,"federationAvailable":true},
             {"provider":"SQLLiteDBOASIS","available":true,"federationAvailable":true},
            """ + source[1..];
        compiler.PointLookupPrompt(sharedSources, providers, privateId).Should()
            .Contain($"WHERE Id = '{privateId:D}' LIMIT {providers.Length}").And.NotContain(id);
        var federation = compiler.Compile(
            $"SELECT * FROM {string.Join(", ", providers)} WHERE Id = '{privateId:D}' LIMIT {providers.Length}",
            sourcesJson: sharedSources);
        CqlTextCompiler.MatchesPointLookup(federation, providers, privateId).Should().BeTrue();
        CqlTextCompiler.MatchesPointLookup(federation, providers, Guid.Parse(id)).Should().BeFalse();
        compiler.PointLookupPrompt(sharedSources.Replace("\"federationAvailable\":true", "\"federationAvailable\":false"),
            providers, privateId).Should().BeNull();

        var offline = source.Replace("\"available\":true", "\"available\":false");
        var unreviewed = source.Replace("public-records", "unreviewed");
        compiler.SystemPrompt(offline, provider, publicExample: true).Should().BeNull();
        compiler.SystemPrompt(unreviewed, provider, publicExample: true).Should().BeNull();
        Action unbounded = () => compiler.Compile($"SELECT * FROM {provider} LIMIT 1", sourcesJson: source);
        unbounded.Should().Throw<CqlTextException>().WithMessage("*bounded Id*");
    }

    [Theory]
    [InlineData("StarknetOASIS", "StarknetBlockHash", "0x2a70fb03fe363a2d6be843343a1d81ce6abeda1e9bd5cc6ad8fa9f45e30fdeb")]
    [InlineData("FilecoinOASIS", "FilecoinAccountAddress", "0x0000000000000000000000000000000000000001")]
    public void ReviewedPublicAskPromptIncludesOnlyTheSelectedNativeExample(string provider, string field, string key)
    {
        var source = """
            [{"provider":"REVIEWED_PROVIDER","available":true,"queryOnly":true,
              "textKeyProfile":{"metadataKey":"REVIEWED_FIELD","maximumKeyCharacters":128,"maximumSetKeys":8},
              "examples":[{"id":"public-records","operation":"Rows","request":{
                "provider":"REVIEWED_PROVIDER","orderBy":"None","take":1,"includeMetadata":true,
                "maximumDurationMilliseconds":30000,
                "filters":[{"metadataPath":["REVIEWED_FIELD"],"scalar":"String","operator":"Equal","value":"REVIEWED_KEY"}]}}]},
             {"provider":"MongoDBOASIS","available":true}]
            """.Replace("REVIEWED_PROVIDER", provider).Replace("REVIEWED_FIELD", field).Replace("REVIEWED_KEY", key);
        var reviewed = compiler.ExampleTexts(source)[$"{provider}/public-records"];
        var prompt = compiler.SystemPrompt(source, provider, publicExample: true);
        prompt.Should().Contain(reviewed).And.Contain($"metadata.{field} = '{key}' LIMIT 1 TIMEOUT 30000")
            .And.NotContain("MongoDBOASIS");
        compiler.MatchesPublicExample(compiler.Compile(reviewed, sourcesJson: source), source, provider).Should().BeTrue();
    }

    [Fact]
    public void SystemPromptNarrowsToAMappingProviderAndExampleTextsAreOptional()
    {
        const string sources = "[{\"provider\":\"MongoDBOASIS\",\"available\":true},{\"provider\":\"Neo4jOASIS\",\"available\":true}]";
        compiler.SystemPrompt(sources, "Neo4jOASIS", "11111111-1111-1111-1111-111111111111")
            .Should().Contain("providers: Neo4jOASIS.").And.Contain("saved virtual mapping 11111111");
        compiler.ExampleTexts("[{\"provider\":\"MongoDBOASIS\",\"available\":true,\"examples\":[{\"id\":\"public-records\",\"operation\":\"Rows\",\"request\":{\"provider\":\"MongoDBOASIS\"}}]}]")
            .Should().BeEmpty();
    }

    [Theory]
    [InlineData("dev.api.web4.oasisomniverse.one", "https://dev.api.web6.oasisomniverse.one")]
    [InlineData("api.web4.oasisomniverse.one", "https://api.web6.oasisomniverse.one")]
    public void Web6HostFollowsTheRequestHost(string host, string expected)
    {
        if (Environment.GetEnvironmentVariable("OASIS_WEB6_BASE_URL") == null)
            CqlTextMiddleware.Web6BaseUrl(host).Should().Be(expected);
    }

    // Usage admission is looked up by path, so the text routes must carry the compiled query's path before it runs.
    [Theory]
    [InlineData(true, "{\"query\":\"SELECT COUNT(*) AS Total FROM MongoDBOASIS\"}", "/api/data/query-cql/scalar")]
    [InlineData(true, "{\"query\":\"DELETE FROM MongoDBOASIS\"}", "/api/data/query-cql/sql")]
    [InlineData(false, "{\"query\":\"SELECT * FROM MongoDBOASIS\"}", "/api/data/query-cql/sql")]
    public async Task SqlRequestsTakeTheCompiledPathForAdmission(bool authenticated, string body, string expected)
    {
        var http = new DefaultHttpContext { RequestServices = new ServiceCollection().BuildServiceProvider() };
        http.Request.Method = "POST";
        http.Request.Path = CqlTextMiddleware.SqlPath;
        http.Request.Body = new MemoryStream(Encoding.UTF8.GetBytes(body));
        if (authenticated) http.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar();
        string? seen = null;
        var middleware = new CqlTextMiddleware(context => { seen = context.Request.Path.Value; return Task.CompletedTask; });

        await middleware.InvokeAsync(http, compiler, null!);

        seen.Should().Be(expected);
        http.Request.Body.Position.Should().Be(0, "the action still binds the original body");
    }
}
