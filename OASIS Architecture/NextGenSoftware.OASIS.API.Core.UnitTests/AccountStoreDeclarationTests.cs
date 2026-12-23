using System.Text.RegularExpressions;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

/// <summary>Reads every provider's source, so a store can only be given an account's secrets on purpose.</summary>
public sealed class AccountStoreDeclarationTests
{
    [Fact]
    public void OnlyTheListedProvidersDeclareThemselvesPrivate()
    {
        DirectoryInfo? root = new DirectoryInfo(AppContext.BaseDirectory);
        while (root != null && !Directory.Exists(Path.Combine(root.FullName, "Providers", "Storage")))
            root = root.Parent;
        Assert.NotNull(root);

        var declared = new SortedSet<string>(StringComparer.Ordinal);
        foreach (string file in Directory.EnumerateFiles(Path.Combine(root!.FullName, "Providers"), "*.cs", SearchOption.AllDirectories))
        {
            string[] parts = file.Split(Path.DirectorySeparatorChar);
            if (parts.Contains("bin") || parts.Contains("obj") || parts.Contains("TestProjects"))
                continue;
            foreach (Match match in Regex.Matches(File.ReadAllText(file), @"class\s+(\w+)\s*:[^{]*\bIPrivateAccountStore\b"))
                declared.Add(match.Groups[1].Value);
        }

        Assert.Equal(new[]
        {
            "AzureCosmosDBOASIS", "LocalFileOASIS", "MongoDBOASIS", "Neo4jOASIS", "OracleDBOASIS", "PostgreSQLOASIS",
            "SQLLiteDBOASIS", "SQLServerDBOASIS"
        }, declared);
    }
}
