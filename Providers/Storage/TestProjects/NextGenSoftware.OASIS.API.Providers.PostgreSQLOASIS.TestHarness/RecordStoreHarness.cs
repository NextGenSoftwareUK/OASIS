using System;
using System.Linq;
using System.Text;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS;

namespace NextGenSoftware.OASIS.API.Providers.PostgreSQLOASIS.TestHarness
{
    /// <summary>
    /// "record-store write ID" stores a record, "record-store verify ID" checks it is still there and still guarded.
    /// The workflow kills the server between the two. Any failure exits non-zero.
    /// </summary>
    public static class RecordStoreHarness
    {
        public static async Task RunAsync(string[] args)
        {
            if (args.Length != 3 || (args[1] != "write" && args[1] != "verify"))
                throw new ArgumentException("Usage: record-store write|verify <id>");
            var text = Environment.GetEnvironmentVariable("POSTGRESQLOASIS_CONNECTIONSTRING");
            if (string.IsNullOrWhiteSpace(text)) throw new InvalidOperationException("POSTGRESQLOASIS_CONNECTIONSTRING is required.");

            var store = new PostgreSQLOASIS(text);
            var activated = await store.ActivateProviderAsync();
            if (activated.IsError) throw new InvalidOperationException(activated.Message);
            if (!store.RecordStoreCapabilities.CanTakeSaves) throw new InvalidOperationException("This server may not take saves.");

            var id = args[2];
            var expected = Encoding.UTF8.GetBytes("survives " + id);
            if (args[1] == "write")
            {
                var written = await store.CreateIfAbsentAsync(id, expected);
                if (written.Outcome != RecordWriteOutcome.Done) throw new InvalidOperationException($"Create: {written.Outcome} {written.Error}");
            }
            else
            {
                var read = await store.GetAsync(id);
                if (read == null || !read.Data.SequenceEqual(expected)) throw new InvalidOperationException("The record was lost.");
                var again = await store.CreateIfAbsentAsync(id, expected);
                if (again.Outcome != RecordWriteOutcome.Conflict) throw new InvalidOperationException($"Second create: {again.Outcome}");
                var listed = await store.ListIdsAsync(id, null, 10);
                if (listed.Ids.Count != 1) throw new InvalidOperationException("The record is not listed.");
            }
            Console.WriteLine($"PASS  record-store {args[1]} {id}");
        }
    }
}
