using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

/// <summary>One provider's certified CQL features (phase 2b matrix) with its live hosted availability on this node.</summary>
public sealed record CqlProviderCapability(string Provider, IReadOnlyDictionary<string, string> Features, int NativeCount,
    int FeatureCount, string CqlTier, IReadOnlyList<string> WriteConsistency, IReadOnlyList<string> EvidenceRuns, string Evidence, bool HostedHere, bool AvailableHere, string LiveFeatures);

/// <summary>The certified matrix (recommendations 1-3; write consistency is derived from native outbox presence): <c>cqlTier</c> is derived from verified cells only; <c>native</c> means a native CI journey verified the feature; <c>refused</c> means the
/// provider returns a CQL error instead of evaluating it (there is no in-memory fallback).</summary>
public sealed record CqlCapabilityMatrix(IReadOnlyList<string> FeatureOrder, IReadOnlyDictionary<string, string> Tiers, IReadOnlyDictionary<string, string> WriteConsistencyClasses, IReadOnlyDictionary<string, string> States,
    IReadOnlyList<CqlProviderCapability> Providers, string Source);

public static class CqlCertifiedCapabilities
{
    private sealed record Row(string provider, Dictionary<string, string> features, int nativeCount, int featureCount,
        string cqlTier, List<string> writeConsistency, List<string> evidenceRuns, string evidence);
    private sealed record Document(string source, List<string> featureOrder, Dictionary<string, string> tiers,
        Dictionary<string, string> writeConsistency, Dictionary<string, string> states, List<Row> providers);

    private static readonly Lazy<Document> Certified = new(() =>
    {
        using var stream = typeof(CqlCertifiedCapabilities).Assembly.GetManifestResourceStream("OASIS.Cql.CqlCertifiedCapabilities.json")
            ?? throw new InvalidOperationException("The certified CQL capability resource is missing from this build.");
        return JsonSerializer.Deserialize<Document>(stream)
            ?? throw new InvalidDataException("The certified CQL capability resource is empty.");
    });

    /// <summary>Merge the certified matrix with this node's hosted sources. Matrix rows are matched to hosted
    /// providers by name (the matrix names products, e.g. "PostgreSQL", the host names enums, e.g. "PostgreSQLOASIS").</summary>
    public static CqlCapabilityMatrix Describe(IReadOnlyList<CqlHostedSourceDescription> hosted)
    {
        var document = Certified.Value;
        string Key(string name) => new string(name.Where(char.IsLetterOrDigit).ToArray()).ToLowerInvariant();
        var live = (hosted ?? Array.Empty<CqlHostedSourceDescription>())
            .GroupBy(source => Key(source.Provider.EndsWith("OASIS", StringComparison.Ordinal) ? source.Provider[..^5] : source.Provider))
            .ToDictionary(group => group.Key, group => group.First());
        var rows = document.providers.Select(row =>
        {
            var key = Key(row.provider.Split('(')[0]);
            live.TryGetValue(key, out var source);
            return new CqlProviderCapability(row.provider, row.features, row.nativeCount, row.featureCount, row.cqlTier, row.writeConsistency, row.evidenceRuns,
                row.evidence, source != null, source?.Available == true, source?.Features);
        }).ToArray();
        return new CqlCapabilityMatrix(document.featureOrder, document.tiers, document.writeConsistency, document.states, rows, document.source);
    }
}
