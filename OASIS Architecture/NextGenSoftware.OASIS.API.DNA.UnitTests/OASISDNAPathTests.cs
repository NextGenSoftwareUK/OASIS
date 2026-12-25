using System;
using System.IO;
using FluentAssertions;
using Xunit;

namespace NextGenSoftware.OASIS.API.DNA.UnitTests
{
    /// <summary>
    /// OASIS reads and writes exactly the DNA file it was given. It used to switch silently to a per-user copy whenever
    /// the folder was not writable (including a folder that did not exist yet), so a save could land in a different file
    /// from the one configured. Read-only installs now set OASIS_DNA_PATH instead.
    /// </summary>
    public sealed class OASISDNAPathTests : IDisposable
    {
        private readonly string _root = Path.Combine(Path.GetTempPath(), "oasis-dna-path-" + Guid.NewGuid().ToString("N"));

        public OASISDNAPathTests() => Directory.CreateDirectory(_root);

        public void Dispose()
        {
            try { Directory.Delete(_root, recursive: true); } catch (IOException) { }
        }

        [Fact]
        public void A_path_in_a_folder_that_is_not_writable_yet_resolves_to_itself()
        {
            string requested = Path.Combine(_root, "not-created-yet", "OASIS_DNA.json");

            OASISDNAManager.ResolveEffectiveOASISDNAPath(requested).Should().Be(Path.GetFullPath(requested));
        }

        [Fact]
        public void Save_keeps_root_sections_that_belong_to_other_tools()
        {
            string requested = Path.Combine(_root, "OASIS_DNA.json");
            File.WriteAllText(requested, "{\"OASIS\":{},\"Supervisor\":{\"AvatarId\":\"abc\"}}");
            var loaded = OASISDNAManager.LoadDNA(requested);
            loaded.IsError.Should().BeFalse(loaded.Message);

            OASISDNAManager.SaveDNA(requested, loaded.Result).IsError.Should().BeFalse();

            var saved = Newtonsoft.Json.Linq.JObject.Parse(File.ReadAllText(requested));
            ((string)saved["Supervisor"]["AvatarId"]).Should().Be("abc");
        }

        [Fact]
        public void Save_writes_the_requested_file_and_load_reads_it_back()
        {
            string requested = Path.Combine(_root, "not-created-yet", "OASIS_DNA.json");
            var dna = new OASISDNA();
            dna.OASIS.OASISAPIURL = "https://dna-path-test.invalid";

            var saved = OASISDNAManager.SaveDNA(requested, dna);

            saved.IsError.Should().BeFalse(saved.Message);
            File.Exists(requested).Should().BeTrue("the DNA must be written to the configured file, not to a per-user copy");
            OASISDNAManager.OASISDNAPath.Should().Be(Path.GetFullPath(requested));
        }

        [Fact]
        public void A_save_that_cannot_write_the_file_fails_and_names_the_setting_to_use()
        {
            // A folder where the DNA file should be: the write fails exactly as a read-only install does.
            string requested = Path.Combine(_root, "OASIS_DNA.json");
            Directory.CreateDirectory(requested);

            var saved = OASISDNAManager.SaveDNA(requested, new OASISDNA());

            saved.IsError.Should().BeTrue();
            saved.Message.Should().Contain(OASISDNAManager.OASISDNAPathEnvironmentVariable);
        }
    }
}
