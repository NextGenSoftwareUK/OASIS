using System;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Npgsql;

namespace NextGenSoftware.OASIS.API.Providers.CockroachDBOASIS.UnitTests
{
    /// <summary>
    /// Runs the read-only sandbox probe against a real CockroachDB engine, supplied by the coverage workflow through
    /// OASIS_COCKROACH_TEST_CONNECTION. A missing engine fails the test: this coverage is never skipped. Signed: Tess (Claude).
    /// </summary>
    [TestClass]
    public class OwnedSandboxProbeEngineTests
    {
        private static string _connectionString = "";
        private static readonly Guid LiveId = Guid.NewGuid();
        private static readonly Guid DeletedId = Guid.NewGuid();

        [ClassInitialize]
        public static async Task SeedEngine(TestContext _)
        {
            _connectionString = Environment.GetEnvironmentVariable("OASIS_COCKROACH_TEST_CONNECTION") ?? "";
            Assert.IsFalse(string.IsNullOrWhiteSpace(_connectionString),
                "OASIS_COCKROACH_TEST_CONNECTION must point at a real CockroachDB engine; this coverage is never skipped.");
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await Execute(connection, "CREATE TABLE IF NOT EXISTS public.oasis_holons (id UUID PRIMARY KEY, is_deleted BOOL NOT NULL DEFAULT false)");
            await Execute(connection, $"UPSERT INTO public.oasis_holons (id, is_deleted) VALUES ('{LiveId}', false), ('{DeletedId}', true)");
        }

        [ClassCleanup]
        public static async Task RemoveSeededRows()
        {
            await using var connection = new NpgsqlConnection(_connectionString);
            await connection.OpenAsync();
            await Execute(connection, $"DELETE FROM public.oasis_holons WHERE id IN ('{LiveId}', '{DeletedId}')");
        }

        private static async Task Execute(NpgsqlConnection connection, string sql)
        {
            await using var command = new NpgsqlCommand(sql, connection);
            await command.ExecuteNonQueryAsync();
        }

        private static ICosmicReadOnlyQueryActivation Source(Guid probeId) =>
            (ICosmicReadOnlyQueryActivation)(object)CockroachDBOASIS.ForQuerySource(_connectionString, probeId);

        [TestMethod]
        public async Task ALiveProbeRecordActivatesTheSource()
        {
            var result = await Source(LiveId).ActivateQuerySourceAsync(CancellationToken.None);
            Assert.IsFalse(result.IsError, result.Message);
            Assert.IsTrue(result.Result);
        }

        [TestMethod]
        public async Task AMissingProbeRecordIsReportedAsAnUnavailableSource()
        {
            var result = await Source(Guid.NewGuid()).ActivateQuerySourceAsync(CancellationToken.None);
            Assert.IsTrue(result.IsError);
            Assert.IsFalse(result.Result);
            Assert.AreEqual("CQL_SOURCE_UNAVAILABLE", result.ErrorCode);
        }

        [TestMethod]
        public async Task ADeletedProbeRecordIsNotAReadableSource()
        {
            var result = await Source(DeletedId).ActivateQuerySourceAsync(CancellationToken.None);
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("CQL_SOURCE_UNAVAILABLE", result.ErrorCode);
        }

        [TestMethod]
        public async Task ACancelledActivationIsReportedAsCancelled()
        {
            using var cancelled = new CancellationTokenSource();
            cancelled.Cancel();
            var result = await Source(LiveId).ActivateQuerySourceAsync(cancelled.Token);
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("CQL_QUERY_CANCELLED", result.ErrorCode);
        }
    }
}
