using System.Net;
using System.Text;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.DatabricksOASIS.UnitTests;

/// <summary>
/// Values a caller supplies reach the SQL warehouse as bound statement parameters: the statement text the provider sends is
/// fixed, whatever quotes or backslashes the value holds.
/// </summary>
[TestClass]
public sealed class DatabricksStatementParameterTests
{
    private const string Tricky = "a\\' OR '1'='1";

    /// <summary>An in-process stand-in for the Statement Execution API: records each request and answers with no rows.</summary>
    private sealed class StatementApi : HttpMessageHandler
    {
        public readonly List<JsonElement> Requests = new();

        protected override async Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
        {
            Assert.AreEqual("/api/2.0/sql/statements", request.RequestUri!.AbsolutePath);
            using var body = JsonDocument.Parse(await request.Content!.ReadAsStringAsync(cancellationToken));
            Requests.Add(body.RootElement.Clone());
            return new HttpResponseMessage(HttpStatusCode.OK)
            {
                Content = new StringContent("{\"result\":{\"data_array\":[]}}", Encoding.UTF8, "application/json")
            };
        }
    }

    private static (DatabricksOASIS Provider, StatementApi Api) Create()
    {
        var api = new StatementApi();
        return (new DatabricksOASIS("https://workspace.invalid", "token", "warehouse", api), api);
    }

    private static string Parameter(JsonElement request, string name) =>
        request.GetProperty("parameters").EnumerateArray().Single(p => p.GetProperty("name").GetString() == name)
            .GetProperty("value").GetString()!;

    [TestMethod]
    public async Task AUsernameWithQuotesAndABackslashIsBoundNotSplicedAndFindsNothing()
    {
        var (provider, api) = Create();

        var result = await provider.LoadAvatarByUsernameAsync(Tricky);

        Assert.IsTrue(result.IsError, "No row matches, so the avatar is not found.");
        var request = api.Requests.Single();
        Assert.AreEqual("SELECT doc FROM oasis_avatars WHERE username = :value ORDER BY updated_at DESC LIMIT 1",
            request.GetProperty("statement").GetString());
        Assert.AreEqual(Tricky, Parameter(request, "value"));
    }

    [TestMethod]
    public async Task EmailLookupsAndChildHolonLookupsBindTheirValues()
    {
        var (provider, api) = Create();

        await provider.LoadAvatarByEmailAsync(Tricky);
        await provider.LoadHolonsForParentAsync(Guid.NewGuid());

        Assert.AreEqual(2, api.Requests.Count);
        foreach (var request in api.Requests)
        {
            var statement = request.GetProperty("statement").GetString()!;
            StringAssert.Contains(statement, "= :value");
            Assert.IsFalse(statement.Contains('\''), statement);
        }
        Assert.AreEqual(Tricky, Parameter(api.Requests[0], "value"));
    }

    [TestMethod]
    public async Task SavedFieldsTravelAsParametersOfTheMerge()
    {
        var (provider, api) = Create();
        var holon = new Holon { Id = Guid.NewGuid(), Name = Tricky, Description = "x\\'); DROP TABLE oasis_holons; --" };

        await provider.SaveHolonAsync(holon);

        var merge = api.Requests.Single(r => r.GetProperty("statement").GetString()!.StartsWith("MERGE"));
        var statement = merge.GetProperty("statement").GetString()!;
        Assert.IsFalse(statement.Contains(Tricky) || statement.Contains("DROP TABLE"), statement);
        Assert.AreEqual(holon.Id.ToString(), Parameter(merge, "id"));
        StringAssert.Contains(Parameter(merge, "doc"), "DROP TABLE oasis_holons");
    }

    /// <summary>A caller may treat an avatar as absent only when the warehouse answered. A failed call must not look the same.</summary>
    [TestMethod]
    public async Task AMissingAvatarIsReportedAsNotFoundAndAFailedCallIsNot()
    {
        var (provider, _) = Create();
        var missing = await provider.LoadAvatarAsync(Guid.NewGuid());
        Assert.IsTrue(missing.IsError);
        Assert.AreEqual(OASISResultErrorCodes.RecordNotFound, missing.ErrorCode);

        var failed = await new DatabricksOASIS("https://workspace.invalid", "token", "warehouse", new FailingApi()).LoadAvatarAsync(Guid.NewGuid());
        Assert.IsTrue(failed.IsError);
        Assert.AreNotEqual(OASISResultErrorCodes.RecordNotFound, failed.ErrorCode);
    }

    private sealed class FailingApi : HttpMessageHandler
    {
        protected override Task<HttpResponseMessage> SendAsync(HttpRequestMessage request, CancellationToken cancellationToken)
            => Task.FromResult(new HttpResponseMessage(HttpStatusCode.ServiceUnavailable) { Content = new StringContent("{}") });
    }
}
