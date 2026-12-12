using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.NileOASIS.IntegrationTests;

[TestClass, DoNotParallelize]
public sealed class NileProtocolHandshakeTests
{
    [TestMethod, Timeout(90000)]
    public async Task DistinguishCatalogueStartupFromParameterizedWireQueries()
    {
        Assert.AreEqual("true", Environment.GetEnvironmentVariable("GITHUB_ACTIONS"));
        var fixture = Path.GetFullPath(Environment.GetEnvironmentVariable("OASIS_NILE_CI_FIXTURE")!);
        Assert.AreEqual(Path.GetFullPath(Environment.GetEnvironmentVariable("RUNNER_TEMP")!), Path.GetDirectoryName(fixture));
        StringAssert.StartsWith(Path.GetFileName(fixture), "oasis-nile-");
        var settings = new NpgsqlConnectionStringBuilder {
            Host="127.0.0.1", Port=int.Parse(Environment.GetEnvironmentVariable("OASIS_NILE_CI_PORT")!),
            Username="00000000-0000-0000-0000-000000000000",
            Password=Environment.GetEnvironmentVariable("OASIS_NILE_CI_PASSWORD"),
            Database="test", SslMode=SslMode.Disable, Timeout=10, CommandTimeout=15,
            Pooling=false
        };
        var outcomes = new List<Outcome>();
        foreach (var profile in new[] { false, true })
        {
            var phase = "open";
            try
            {
                var builder = new NpgsqlDataSourceBuilder(settings.ConnectionString);
                if (profile) builder.ConfigureTypeLoading(options => options.EnableTypeLoading(false));
                await using var source = builder.Build();
                using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
                await using var connection = await source.OpenConnectionAsync(timeout.Token);
                phase = "simple-query";
                await using (var one = new NpgsqlCommand("SELECT 1", connection))
                    Assert.AreEqual(1, Convert.ToInt32(await one.ExecuteScalarAsync(timeout.Token)));
                phase = "parameterized-query";
                var id = Guid.NewGuid();
                await using var query = new NpgsqlCommand("SELECT $1::uuid, $2::text, $3::boolean, $4::integer", connection);
                query.Parameters.AddWithValue(id);
                query.Parameters.AddWithValue("owned nile protocol");
                query.Parameters.AddWithValue(true);
                query.Parameters.AddWithValue(42);
                await using var reader = await query.ExecuteReaderAsync(timeout.Token);
                Assert.IsTrue(await reader.ReadAsync(timeout.Token));
                Assert.AreEqual(id, reader.GetGuid(0));
                Assert.AreEqual("owned nile protocol", reader.GetString(1));
                Assert.IsTrue(reader.GetBoolean(2));
                Assert.AreEqual(42, reader.GetInt32(3));
                Assert.IsFalse(await reader.ReadAsync(timeout.Token));
                outcomes.Add(new(profile, true, "complete", ""));
            }
            catch (Exception error)
            {
                // Only stage and error type are evidence; never report credentials or full wire diagnostics.
                outcomes.Add(new(profile, false, phase, error.GetType().FullName!));
            }
        }
        var actual = outcomes.Single(x => x.TypeLoadingDisabled);
        var receipt = new {
            Source=Environment.GetEnvironmentVariable("EXPECTED_SOURCE"),
            Backend="official niledatabase/testingcontainer",
            Npgsql="9.0.3", Profiles=outcomes, ProfileSucceeded=actual.Succeeded,
            ParameterRoundTrip=actual.Succeeded, NativeStorageAcceptance=false, SharedAtlasCalls=0
        };
        await File.WriteAllTextAsync(Path.Combine(fixture, "protocol.json"), JsonSerializer.Serialize(receipt));
        Console.WriteLine("NILE_PROTOCOL_OUTCOME:"+JsonSerializer.Serialize(receipt));
        Assert.IsTrue(actual.Succeeded, "Explicit supported driver profile failed at "+actual.Phase+" ("+actual.ErrorType+").");
    }

    private sealed record Outcome(bool TypeLoadingDisabled, bool Succeeded, string Phase, string ErrorType);
}
