using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.MongoOASIS.TestHarness
{
    internal static class Program
    {
        static async Task Main(string[] args)
        {
            Console.WriteLine("MongoOASIS Provider Test Harness");

            // Saves an avatar and a holon, loads each by id and compares it with what was saved.
            OASISDNA dna = OASISDNAManager.LoadDNA("OASIS_DNA.Development.json").Result;
            var provider = new global::NextGenSoftware.OASIS.API.Providers.MongoDBOASIS.MongoDBOASIS(
                dna.OASIS.StorageProviders.MongoDBOASIS.ConnectionString, dna.OASIS.StorageProviders.MongoDBOASIS.DBName, dna);
            await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RoundTripAsync(provider);
        }
    }
}
