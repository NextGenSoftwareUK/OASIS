using System;
using System.Threading.Tasks;
using Neo4j.Driver;

namespace Neo4j.Driver.OASIS.TestSupport;

/// <summary>
/// The OASIS-pinned Neo4j driver against a real server: connect, write, read, roll back and clean up. Needs
/// OASIS_NEO4J_TEST_URI, OASIS_NEO4J_TEST_USER and OASIS_NEO4J_TEST_PASSWORD; it fails when they are missing.
/// Signed: Tess (Claude).
/// </summary>
public static class BoltRoundTrip
{
    private static string Require(string name) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } value
        ? value : throw new InvalidOperationException($"Set {name} to run against a real Neo4j server.");

    private static void Check(bool condition, string what)
    {
        if (!condition) throw new InvalidOperationException("Neo4j driver check failed: " + what);
    }

    public static async Task RunAsync(Action<string> report)
    {
        using var driver = GraphDatabase.Driver(Require("OASIS_NEO4J_TEST_URI"),
            AuthTokens.Basic(Require("OASIS_NEO4J_TEST_USER"), Require("OASIS_NEO4J_TEST_PASSWORD")));
        await driver.VerifyConnectivityAsync();
        report("connected");
        var id = Guid.NewGuid().ToString("N");
        await using var session = driver.AsyncSession();
        try
        {
            await (await session.RunAsync("CREATE (n:OasisDriverCheck {id: $id, name: 'é'})", new { id })).ConsumeAsync();
            var row = await (await session.RunAsync("MATCH (n:OasisDriverCheck {id: $id}) RETURN n.name AS name", new { id })).SingleAsync();
            Check(row["name"].As<string>() == "é", "the written value reads back");
            report("write and read");

            await using (var transaction = await session.BeginTransactionAsync())
            {
                await (await transaction.RunAsync("MATCH (n:OasisDriverCheck {id: $id}) SET n.name = 'changed'", new { id })).ConsumeAsync();
                await transaction.RollbackAsync();
            }
            row = await (await session.RunAsync("MATCH (n:OasisDriverCheck {id: $id}) RETURN n.name AS name", new { id })).SingleAsync();
            Check(row["name"].As<string>() == "é", "a rolled back transaction changes nothing");
            report("rollback");
        }
        finally
        {
            await (await session.RunAsync("MATCH (n:OasisDriverCheck {id: $id}) DELETE n", new { id })).ConsumeAsync();
        }
    }
}
