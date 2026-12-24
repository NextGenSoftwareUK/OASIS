using FluentAssertions;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.DNA.UnitTests;

/// <summary>A DNA without SecretKey or RecordIdKey on a real file: generated once, saved before it is used, never guessed.</summary>
[Collection("OASISDNAManager")]
public sealed class SecurityKeyGenerationTests : IDisposable
{
    private const string Dna = """
        {
          // a comment an operator wrote
          "OASIS": {
            "Security": {
              "SecretKey": "",
              "AvatarPassword": { "BCryptEncryptionEnabled": true }
            },
            "Other": { "SecretKey": "another-services-secret" }
          }
        }
        """;

    private readonly DirectoryInfo _folder = Directory.CreateTempSubdirectory("oasis-dna-keys-");
    private readonly OASISDNA? _previous = OASISDNAManager.OASISDNA;
    private readonly string? _previousEnvironment = Environment.GetEnvironmentVariable(OASISDNAManager.OASISDNAJsonEnvironmentVariable);
    private string File_ => Path.Combine(_folder.FullName, "OASIS_DNA.json");

    public SecurityKeyGenerationTests()
    {
        Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAJsonEnvironmentVariable, null);
        File.WriteAllText(File_, Dna);
        OASISDNAManager.OASISDNA = new OASISDNA();
    }

    public void Dispose()
    {
        Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAJsonEnvironmentVariable, _previousEnvironment);
        OASISDNAManager.OASISDNA = _previous!;
        _folder.Delete(true);
    }

    private string? Saved(string path) => (string?)JObject.Parse(File.ReadAllText(File_)).SelectToken(path);

    [Fact]
    public async Task EachKeyIsGeneratedSavedAndNotReported()
    {
        var record = await OASISDNAManager.EnsureRecordIdKeyPersistedAsync(File_);
        var secret = await OASISDNAManager.EnsureSecuritySecretKeyPersistedAsync(File_);

        record.IsError.Should().BeFalse(record.Message);
        secret.IsError.Should().BeFalse(secret.Message);
        var recordKey = OASISDNAManager.OASISDNA.OASIS.Security.RecordIdKey;
        var secretKey = OASISDNAManager.OASISDNA.OASIS.Security.SecretKey;
        Convert.FromBase64String(recordKey).Should().HaveCount(32);
        secretKey.Should().NotBe(recordKey);
        Saved("OASIS.Security.RecordIdKey").Should().Be(recordKey);
        Saved("OASIS.Security.SecretKey").Should().Be(secretKey);
        Saved("OASIS.Other.SecretKey").Should().Be("another-services-secret");
        File.ReadAllText(File_).Should().Contain("// a comment an operator wrote");
        (record.Message + secret.Message).Should().NotContain(recordKey).And.NotContain(secretKey);
        Directory.GetFiles(_folder.FullName, "*.tmp").Should().BeEmpty();
    }

    [Fact]
    public async Task ProcessesStartingTogetherEndUpWithOneKey()
    {
        // Each starts from a DNA loaded before any key existed, as separate processes would.
        var keys = await Task.WhenAll(Enumerable.Range(0, 8).Select(async _ =>
        {
            await Task.Yield();
            var mine = new OASISDNA();
            OASISDNAManager.OASISDNA = mine;
            var made = await OASISDNAManager.EnsureRecordIdKeyPersistedAsync(File_);
            made.IsError.Should().BeFalse(made.Message);
            return Saved("OASIS.Security.RecordIdKey");
        }));

        keys.Distinct().Should().ContainSingle();
    }

    [Fact]
    public async Task AHostedServerNeverGeneratesOne()
    {
        Environment.SetEnvironmentVariable(OASISDNAManager.OASISDNAJsonEnvironmentVariable, "{}");

        var made = await OASISDNAManager.EnsureRecordIdKeyPersistedAsync(File_);

        made.IsError.Should().BeTrue();
        made.ErrorCode.Should().Be(OASISDNAManager.SecurityKeyNotSetErrorCode);
        made.Message.Should().Contain("OASIS.Security.RecordIdKey");
        OASISDNAManager.OASISDNA.OASIS.Security.RecordIdKey.Should().BeEmpty();
        File.ReadAllText(File_).Should().Be(Dna);
    }

    [Fact]
    public async Task AKeyThatCannotBeSavedIsNotUsed()
    {
        var missing = await OASISDNAManager.EnsureRecordIdKeyPersistedAsync(Path.Combine(_folder.FullName, "none.json"));
        File.SetAttributes(File_, FileAttributes.ReadOnly);
        OASISResult<bool> readOnly;
        try { readOnly = await OASISDNAManager.EnsureRecordIdKeyPersistedAsync(File_); }
        finally { File.SetAttributes(File_, FileAttributes.Normal); }

        missing.IsError.Should().BeTrue();
        readOnly.IsError.Should().BeTrue();
        OASISDNAManager.OASISDNA.OASIS.Security.RecordIdKey.Should().BeEmpty();
    }
}
