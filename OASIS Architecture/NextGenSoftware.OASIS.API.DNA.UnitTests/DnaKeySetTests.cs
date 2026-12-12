using System.Collections.Generic;
using System.IO;
using FluentAssertions;
using Newtonsoft.Json;
using Xunit;

namespace NextGenSoftware.OASIS.API.DNA.UnitTests
{
    /// <summary>
    /// Every setting in the shipped default DNA (the one key set all copies follow, see Scripts/check_dna_key_sync.py) must
    /// bind to a typed property of the DNA classes, so each one has a typed default in code. A key the classes do not know
    /// would be silently ignored at load time.
    /// </summary>
    public class DnaKeySetTests
    {
        [Fact]
        public void EveryKeyInTheDefaultDnaBindsToATypedProperty()
        {
            var directory = new DirectoryInfo(Directory.GetCurrentDirectory());
            while (directory != null && !File.Exists(Path.Combine(directory.FullName, "NextGenSoftware.OASIS.API.DNA", "Default", "OASIS_DNA.json")))
                directory = directory.Parent;
            directory.Should().NotBeNull("the default DNA file must be reachable from the test output");
            var json = File.ReadAllText(Path.Combine(directory!.FullName, "NextGenSoftware.OASIS.API.DNA", "Default", "OASIS_DNA.json"));

            var unbound = new List<string>();
            var settings = new JsonSerializerSettings
            {
                MissingMemberHandling = MissingMemberHandling.Error,
                Error = (_, args) =>
                {
                    unbound.Add(args.ErrorContext.Path);
                    args.ErrorContext.Handled = true;
                }
            };

            var dna = JsonConvert.DeserializeObject<OASISDNA>(json, settings);

            unbound.Should().BeEmpty("every default DNA key needs a typed property in the DNA classes");
            dna!.OASIS.IsProduction.Should().BeFalse();
            dna.OASIS.StorageProviders.HoloOASIS.BaseSTARPath.Should().BeEmpty();
            dna.OASIS.OASISHyperDriveConfig.ProviderConfigs.Should().ContainKeys("MongoDBOASIS", "SQLLiteDBOASIS", "EthereumOASIS", "IPFSOASIS");
        }
    }
}
