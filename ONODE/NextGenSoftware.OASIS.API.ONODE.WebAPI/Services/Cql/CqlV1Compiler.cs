using System;
using System.Collections.Generic;
using System.Linq;
using System.Linq.Expressions;
using System.Text.Json;
using System.Globalization;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

public static partial class CqlV1Compiler
{
    private static readonly string[] UtcDateFormats = Enumerable.Range(0, 8)
        .Select(digits => "yyyy-MM-dd'T'HH:mm:ss" + (digits == 0 ? "" : "." + new string('f', digits)) + "'Z'").ToArray();

    // One wire owner for source and selected-result dates. Do not infer a
    // timezone or round input wider than DateTime's100ns resolution.
    private static bool TryUInt64(JsonElement json, out ulong value)
    {
        value = 0;
        if (json.ValueKind != JsonValueKind.String) return false;
        var text = json.GetString();
        return text.Length is >= 1 and <= 20 && text.All(c => c is >= '0' and <= '9')
            && ulong.TryParse(text, NumberStyles.None, CultureInfo.InvariantCulture, out value);
    }

    private static bool TryInt64(JsonElement json, out long value)
    {
        value = default;
        if (json.ValueKind == JsonValueKind.Number) return json.TryGetInt64(out value);
        if (json.ValueKind != JsonValueKind.String) return false;
        var text = json.GetString();
        return text.Length is >= 1 and <= 20 &&
            long.TryParse(text, NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out value) &&
            value.ToString(CultureInfo.InvariantCulture) == text;
    }

    private static bool TryUtcDate(JsonElement json, out DateTime value)
    {
        value = default;
        if (json.ValueKind != JsonValueKind.String) return false;
        return TryUtcDate(json.GetString(), out value);
    }

    internal static bool TryUtcDate(string text, out DateTime value)
    {
        value = default;
        return text?.Length is >= 20 and <= 28 && DateTime.TryParseExact(text, UtcDateFormats,
            CultureInfo.InvariantCulture, DateTimeStyles.AssumeUniversal | DateTimeStyles.AdjustToUniversal, out value);
    }
    // Share the exact source/group literal contract. Decimal.TryParse alone can
    // round excess precision; re-encoding must reproduce the original string.
    private static bool TryDecimal(JsonElement json, out decimal value)
    {
        value = 0;
        if (json.ValueKind != JsonValueKind.String) return false;
        var text = json.GetString();
        return text.Length is >= 1 and <= 31
            && decimal.TryParse(text, NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint,
                CultureInfo.InvariantCulture, out value)
            && value.ToString(CultureInfo.InvariantCulture) == text;
    }
    // Require the exact finite binary64 round-trip spelling. This prevents
    // silently rounding an over-precise string or accepting underflow as zero.
    private static bool TryDouble(JsonElement json, out double value)
    {
        value = 0d;
        if (json.ValueKind != JsonValueKind.String) return false;
        var text = json.GetString();
        if (text.Length is < 1 or > 24 || !double.TryParse(text,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out value) || double.IsNaN(value) || double.IsInfinity(value))
            return false;
        if (value == 0d) value = 0d;
        return value.ToString("R", CultureInfo.InvariantCulture) == text;
    }
    // Canonical binary32 strings prevent silent rounding of over-precise input.
    private static bool TrySingle(JsonElement json, out float value)
    {
        value = 0f;
        if (json.ValueKind != JsonValueKind.String) return false;
        var text = json.GetString();
        if (text.Length is < 1 or > 24 || !float.TryParse(text,
            NumberStyles.AllowLeadingSign | NumberStyles.AllowDecimalPoint | NumberStyles.AllowExponent,
            CultureInfo.InvariantCulture, out value) || float.IsNaN(value) || float.IsInfinity(value))
            return false;
        if (value == 0f) value = 0f;
        return value.ToString("R", CultureInfo.InvariantCulture) == text;
    }
    public static bool Supported(ProviderType type) => type is ProviderType.MongoDBOASIS or ProviderType.SQLLiteDBOASIS or ProviderType.Neo4jOASIS;
    // Read profiles retain their exact native capabilities. Bounded federation
    // admits the complete selected read set; composition keeps its separate scope.
    internal static IReadOnlyList<ProviderType> ReadProfiles { get; } = Array.AsReadOnly(new[]
    {
        ProviderType.MongoDBOASIS, ProviderType.SQLLiteDBOASIS, ProviderType.Neo4jOASIS,
        ProviderType.LocalFileOASIS,
        ProviderType.AzureCosmosDBOASIS, ProviderType.ActivityPubOASIS, ProviderType.IPFSOASIS, ProviderType.SOLIDOASIS,
        ProviderType.ReservoirOASIS, ProviderType.XataOASIS,
        ProviderType.GoldskyOASIS, ProviderType.GelatoNetworkOASIS, ProviderType.LoomOASIS,
        ProviderType.SuiZkLoginOASIS, ProviderType.FaunaOASIS, ProviderType.Web3CoreOASIS,
        ProviderType.AzureStorageOASIS, ProviderType.AWSS3OASIS, ProviderType.PolybaseOASIS, ProviderType.GitcoinPassportOASIS, ProviderType.zkPassOASIS, ProviderType.TelegramOASIS, ProviderType.ChainlinkFunctionsOASIS, ProviderType.AlchemyOASIS, ProviderType.OnionOASIS, ProviderType.BasechainOASIS, ProviderType.FlyIOOASIS, ProviderType.ZkSyncSSOOASIS, ProviderType.LensV2OASIS, ProviderType.LitProtocolOASIS, ProviderType.AztecOASIS, ProviderType.AnkrOASIS, ProviderType.FarcasterOASIS, ProviderType.CeramicOASIS, ProviderType.TablelandOASIS, ProviderType.OracleDBOASIS, ProviderType.SQLServerDBOASIS, ProviderType.DuckDBOASIS, ProviderType.MotherDuckOASIS, ProviderType.CouchDBOASIS, ProviderType.ChromaOASIS, ProviderType.MinIOOASIS, ProviderType.PouchDBOASIS, ProviderType.MeilisearchOASIS, ProviderType.SolrOASIS, ProviderType.ElasticsearchOASIS, ProviderType.OpenSearchOASIS, ProviderType.ArcadeDBOASIS, ProviderType.SurrealDBOASIS, ProviderType.QdrantOASIS, ProviderType.RedisOASIS, ProviderType.ValKeyOASIS, ProviderType.GarnetOASIS, ProviderType.KeyDBOASIS, ProviderType.DragonflyOASIS, ProviderType.DynamoDBOASIS, ProviderType.AWSOASIS, ProviderType.TypesenseOASIS, ProviderType.PocketBaseOASIS, ProviderType.SupabaseOASIS, ProviderType.FirebaseOASIS, ProviderType.WeaviateOASIS, ProviderType.TigrisOASIS, ProviderType.UpstashOASIS, ProviderType.InfluxDBOASIS, ProviderType.CouchbaseOASIS, ProviderType.ArangoDBOASIS, ProviderType.CockroachDBOASIS, ProviderType.TimescaleDBOASIS, ProviderType.CassandraOASIS, ProviderType.RavenDBOASIS, ProviderType.ScyllaDBOASIS, ProviderType.LitestreamOASIS, ProviderType.PineconeOASIS, ProviderType.LanceDBOASIS, ProviderType.NeonOASIS, ProviderType.AlgoliaOASIS, ProviderType.NileOASIS, ProviderType.PlanetScaleOASIS, ProviderType.NetlifyBlobsOASIS, ProviderType.FastlyOASIS, ProviderType.DaprOASIS, ProviderType.HoloOASIS, ProviderType.CloudflareOASIS, ProviderType.VercelKVOASIS, ProviderType.DenoDeployOASIS, ProviderType.AppwriteOASIS, ProviderType.ConvexOASIS, ProviderType.TursoOASIS, ProviderType.MarqoOASIS, ProviderType.PostgreSQLOASIS, ProviderType.ScuttlebuttOASIS, ProviderType.MemcachedOASIS, ProviderType.ENSOffchainOASIS, ProviderType.OrbitDBOASIS, ProviderType.GUNOASIS, ProviderType.MilvusOASIS, ProviderType.ZillizOASIS, ProviderType.CloudinaryOASIS, ProviderType.PgVectorOASIS, ProviderType.ProofOfHumanityOASIS, ProviderType.OracleObjectStorageOASIS, ProviderType.SafeOASIS, ProviderType.DruidOASIS, ProviderType.PinotOASIS, ProviderType.TemporalOASIS, ProviderType.TenderlyOASIS, ProviderType.QuickNodeOASIS, ProviderType.InfuraOASIS, ProviderType.OrionProtocolOASIS, ProviderType.MapboxOASIS, ProviderType.DiscordOASIS, ProviderType.LivepeerOASIS, ProviderType.PinataOASIS, ProviderType.PushProtocolOASIS, ProviderType.LayerZeroOASIS, ProviderType.WorldIDOASIS, ProviderType.ReclaimProtocolOASIS, ProviderType.DecentralandOASIS, ProviderType.WakuOASIS, ProviderType.TheGraphOASIS, ProviderType.SubqueryOASIS, ProviderType.SelfProtocolOASIS, ProviderType.HolonymOASIS, ProviderType.CivicOASIS, ProviderType.MapLibreOASIS, ProviderType.GOMapOASIS, ProviderType.TRONOASIS, ProviderType.TheSandboxOASIS, ProviderType.PolygonIDOASIS, ProviderType.SEEDSOASIS, ProviderType.IntelOpenVINOOASIS, ProviderType.SolanaOASIS, ProviderType.GoogleCloudOASIS, ProviderType.EthereumOASIS, ProviderType.PolygonOASIS, ProviderType.ArbitrumOASIS, ProviderType.CosmosBlockChainOASIS, ProviderType.PolkadotOASIS, ProviderType.NEAROASIS, ProviderType.BaseOASIS, ProviderType.AvalancheOASIS, ProviderType.BNBChainOASIS, ProviderType.RootstockOASIS, ProviderType.StoryProtocolOASIS, ProviderType.LensOASIS, ProviderType.OptimismOASIS, ProviderType.LineaOASIS, ProviderType.ScrollOASIS, ProviderType.ZkSyncOASIS, ProviderType.AbstractOASIS, ProviderType.MonadOASIS, ProviderType.SeiOASIS, ProviderType.BerachainOASIS, ProviderType.RoninOASIS, ProviderType.ImmutableZkEVMOASIS, ProviderType.FlowOASIS, ProviderType.EASOASIS, ProviderType.SignProtocolOASIS, ProviderType.FantomOASIS, ProviderType.FilecoinOASIS, ProviderType.TelosOASIS, ProviderType.EOSIOOASIS, ProviderType.ChainLinkOASIS, ProviderType.BlueSkyOASIS, ProviderType.NostrOASIS, ProviderType.MatrixOASIS, ProviderType.BlockStackOASIS, ProviderType.WormholeOASIS, ProviderType.ChainflipOASIS, ProviderType.HyperlaneOASIS, ProviderType.LayerZeroV2OASIS, ProviderType.StargateOASIS, ProviderType.deBridgeOASIS, ProviderType.SynapseOASIS, ProviderType.ConnextOASIS, ProviderType.MidenOASIS, ProviderType.EspressoSystemsOASIS, ProviderType.EigenLayerOASIS, ProviderType.FhenixOASIS, ProviderType.AxelarOASIS, ProviderType.RitualOASIS, ProviderType.CelestiaOASIS, ProviderType.BlockscoutOASIS, ProviderType.ENSOASIS, ProviderType.EclipseOASIS, ProviderType.AkashOASIS, ProviderType.BittensorOASIS, ProviderType.ZcashOASIS, ProviderType.ClickHouseOASIS, ProviderType.QuestDBOASIS, ProviderType.CloudflareD1OASIS, ProviderType.NATSJetStreamOASIS, ProviderType.ThreeFoldOASIS, ProviderType.BitcoinOASIS, ProviderType.XRPLOASIS, ProviderType.StellarOASIS, ProviderType.AlgorandOASIS, ProviderType.AptosOASIS, ProviderType.HashgraphOASIS, ProviderType.SuiOASIS, ProviderType.ElrondOASIS, ProviderType.TONOASIS, ProviderType.UrbitOASIS, ProviderType.ArweaveOASIS, ProviderType.CardanoOASIS, ProviderType.StarknetOASIS, ProviderType.RadixOASIS
    });
    public static bool SupportedReadProfile(ProviderType type) => ReadProfiles.Contains(type);

    public static ProviderType? RequestedProvider(string name, bool includeCloudReadProfile = false)
    {
        if (name == null) return null;
        if (name.Length > 40 || !Enum.TryParse<ProviderType>(name, false, out var type) ||
            type.ToString() != name || !(includeCloudReadProfile ? SupportedReadProfile(type) : Supported(type)))
            throw new ArgumentException(includeCloudReadProfile
                ? "Select an enrolled MongoDB, SQLite, Neo4j, Cosmos DB, ActivityPub, IPFS, SOLID or AWS S3 read profile, or omit Provider for the current default."
                : "Select MongoDBOASIS, SQLLiteDBOASIS or Neo4jOASIS, or omit Provider for the current default.");
        return type;
    }

    public static CosmicQuery<Holon> Compile(CqlV1Request request, Guid actor, ProviderType? provider)
        =>Compile(request,actor,provider,null);

    public static CosmicQuery<Holon> Compile(CqlV1Request request, Guid actor, ProviderType? provider,
        CosmicQueryReadAccess access)
    {
        if (request == null || request.Take is < 1 or > 100)
            throw new ArgumentException("Row queries require Take 1â€“100.");
        if (request.Ordering == null)
            return CompileSource(actor, provider, request.Filters, request.AnyOf, request.AnyChildren,
                request.AnyDescendants, request.Graph, request.OrderBy, request.Descending, request.Skip, request.Take,
                access, includeCloudReadProfile: true, where: request.Where);

        var authority = access?.Authority ?? provider;
        if (!authority.HasValue || !Supported(authority.Value) || request.Ordering.Length is < 1 or > 4
            || request.OrderBy != "None" || request.Descending || request.Skip is < 0 or > 1000)
            throw new ArgumentException("Ordering requires one native MongoDB, SQLite or Neo4j source, OrderBy None and Skip 0–1000.");

        var source = CompileSource(actor, provider, request.Filters, request.AnyOf, request.AnyChildren,
            request.AnyDescendants, request.Graph, "Id", false, 0, null, access, includeCloudReadProfile: true, where: request.Where);
        var fields = new HashSet<string>(StringComparer.Ordinal);
        foreach (var term in request.Ordering)
        {
            if (term?.Field is not ("Name" or "Description" or "Version" or "Id") || !fields.Add(term.Field))
                throw new ArgumentException("Ordering accepts unique Name, Description, Version and Id fields.");
            source = CompileSelection(new CqlProjectionV1Column { Alias = term.Field, Field = term.Field },
                new SourceOrderingConsumer(source, term.Descending, fields.Count > 1));
        }
        var ordered = fields.Contains("Id") ? source.Skip(request.Skip) : source.ThenBy(row => row.Id).Skip(request.Skip);
        var page = ordered.Take(request.Take);
        if (page.IsError) throw new ArgumentException(page.Message);
        return page.Result;
    }

    public static CosmicQuery<Holon> CompileScalarSource(CqlScalarV1Request request, Guid actor, ProviderType? provider)
        =>CompileScalarSource(request,actor,provider,null);

    public static CosmicQuery<Holon> CompileScalarSource(CqlScalarV1Request request, Guid actor, ProviderType? provider,
        CosmicQueryReadAccess access)
    {
        if (request == null) throw new ArgumentException("A scalar query description is required.");
        return CompileSource(actor, provider, request.Filters, request.AnyOf, request.AnyChildren,
            request.AnyDescendants, request.Graph, request.OrderBy, request.Descending, request.Skip, request.Take,access,includeCloudReadProfile:true, where: request.Where);
    }

    internal static CosmicQuery<Holon> CompileIndexedScalarSource(CqlScalarV1Request request, Guid actor,
        CosmicChainQueryReadRequirement requirement, CosmicQueryReadAccess access)
    {
        if (request == null || request.Provider != null || request.Graph != null || request.Selection != null
            || request.Operation is not ("Count" or "LongCount" or "Any"))
            throw new ArgumentException("Indexed cardinality requires an alias-owned source and Count, LongCount or Any.");
        var source = CompileSource(actor, requirement.Source.SourceProvider, request.Filters, request.AnyOf,
            request.AnyChildren, request.AnyDescendants, null, request.OrderBy, request.Descending,
            request.Skip, request.Take, access, includeCloudReadProfile: true, indexedSource: true, where: request.Where);
        var indexed = source.WithIndexedSource(requirement);
        if (indexed.IsError) throw new ArgumentException(indexed.Message);
        return indexed.Result;
    }

    internal static CosmicQuery<Holon> CompileIndexedSource(CqlV1Request request, Guid actor,
        CosmicChainQueryReadRequirement requirement, CosmicQueryReadAccess access)
    {
        if (request == null || request.Provider != null || request.Graph != null || request.Ordering != null || request.Take is < 1 or > 100)
            throw new ArgumentException("Indexed rows require Take1-100 with alias-owned provider and no graph.");
        var source = CompileSource(actor, requirement.Source.SourceProvider, request.Filters, request.AnyOf,
            request.AnyChildren, request.AnyDescendants, null, request.OrderBy, request.Descending,
            request.Skip, request.Take, access, includeCloudReadProfile:true, indexedSource:true, where: request.Where);
        var indexed = source.WithIndexedSource(requirement);
        if(indexed.IsError)throw new ArgumentException(indexed.Message);
        return indexed.Result;
    }

    // Only the federation planner may bind this unbound business intent to its
    // complete captured target policies before any native execution.
    internal static CosmicQuery<Holon> CompileFederationSource(CqlV1Request request, Guid actor)
    {
        if (request == null || request.Provider != null || request.Graph != null || request.Ordering != null || request.Take is < 1 or > 100)
            throw new ArgumentException("Federation source requires Take1-100 and no duplicate provider or graph selector.");
        return CompileSource(actor, null, request.Filters, request.AnyOf, request.AnyChildren, request.AnyDescendants,
            null, request.OrderBy, request.Descending, request.Skip, request.Take,
            bindAccess: false, unorderedFederation: true, where: request.Where);
    }

    private static CosmicQuery<Holon> CompileSource(Guid actor, ProviderType? provider, CqlV1Filter[] filters,
        CqlV1Filter[] anyOf, CqlV1ChildExists[] anyChildren, CqlV1DescendantExists[] anyDescendants,
        CqlV1Graph graphDescription, string orderBy, bool descending, int skip, int? take,CosmicQueryReadAccess access=null,
        bool bindAccess=true, bool includeCloudReadProfile=false, bool indexedSource=false, bool unorderedFederation=false,
        bool unorderedKeyGrouping=false, Guid? excludedVirtualMappingId=null, CqlWhereV1Predicate where=null)
    {
        if(access!=null)
        {
            if(access.ActorId!=actor || access.Authority.HasValue && provider.HasValue && access.Authority!=provider)
                throw new ArgumentException("Trusted access must bind the same authenticated actor and concrete provider.");
            provider=access.Authority??provider;
        }
        if (actor == Guid.Empty || provider.HasValue && !(indexedSource ? provider.Value==ProviderType.SolanaOASIS : includeCloudReadProfile ? SupportedReadProfile(provider.Value) : Supported(provider.Value)))
            throw new ArgumentException("Authenticated actor and concrete v1 provider required.");
        if (filters == null || anyOf == null || anyChildren == null || anyDescendants == null ||
            anyChildren.Length + (long)anyDescendants.Length > 4 ||
            filters.Length + anyOf.Length > 12 || skip is < 0 or > 1000 || take is < 0 or > 10000)
            throw new ArgumentException("Use at most 12 filters, Skip 0â€“1000 and optional Take 0â€“10000.");
        var filterCount = filters.Length + anyOf.Length;
        void CountGroup(CqlV1Filter[] filters,CqlV1Filter[] anyOf)
        {
            if(filters==null || anyOf==null || filters.Length+(long)anyOf.Length >12)
                throw new ArgumentException("Each relationship group accepts up to twelve bounded filters.");
            filterCount+=filters.Length+anyOf.Length;
            if(filterCount>12)throw new ArgumentException("Use at most twelve filters across roots and relationship groups.");
        }
        foreach(var group in anyChildren)
        {
            if(group==null)throw new ArgumentException("Child-existence groups cannot be null.");
            CountGroup(group.Filters,group.AnyOf);
        }
        foreach(var group in anyDescendants)
        {
            if(group==null)throw new ArgumentException("Descendant-existence groups cannot be null.");
            CountGroup(group.Filters,group.AnyOf);
            var limits=CosmicQueryTraversalOptions.Create(group.MaximumDepth,group.MaximumNodes);
            if(limits.IsError)throw new ArgumentException(limits.Message);
        }

        var relationshipCount = anyChildren.Length + anyDescendants.Length;
        if (where != null) ValidateWhere(where, ref filterCount, ref relationshipCount);

        // Mandatory access restriction enters the SAME native plan before filters, ordering
        // and paging. Shared-index metadata cannot grant access; Wizard does not bypass this.
        var query = CosmicQuery<Holon>.Create(provider.HasValue ? CosmicQueryScope.Named(provider.Value).Result : CosmicQueryScope.CurrentDefault);
        if (bindAccess) query = Add(query, actor, access, provider);
        if (excludedVirtualMappingId.HasValue)
        {
            if (excludedVirtualMappingId.Value == Guid.Empty)
                throw new ArgumentException("An authoritative virtual mapping must be nonempty.");
            var snapshotRow = Expression.Parameter(typeof(Holon), "snapshot");
            var owned = Expression.Equal(Expression.Property(snapshotRow, nameof(Holon.CreatedByAvatarId)),
                Expression.Constant(actor));
            var boundMapping = Predicate(new CqlV1Filter {
                MetadataPath = new[] { VirtualHolonRead.SnapshotProvenanceMetadataKey,
                    VirtualHolonRead.SnapshotMappingIdMetadataKey },
                Scalar = CqlV1Scalar.String, Operator = CqlV1Operator.Equal,
                Value = JsonSerializer.SerializeToElement(excludedVirtualMappingId.Value.ToString("D"))
            }, snapshotRow);
            // The mapped source owns these caches. Exclude them natively before
            // user predicates, projection-domain validation and the branch page.
            query = Add(query, snapshotRow, Expression.Not(Expression.AndAlso(owned, boundMapping)));
        }
        if(graphDescription!=null)
        {
            var graph=graphDescription;
            if(graph.MaxChildDepth is <1 or >CqlV1Projection.MaximumDepth ||
                graph.MaximumNodes is <1 or >1000 || graph.MaximumPayloadBytes is <1 or >CqlV1Endpoint.MaximumResponseBytes ||
                graph.ChildType==null || graph.ChildType.Length>64 ||
                !Enum.TryParse<HolonType>(graph.ChildType,false,out var childType) || childType.ToString()!=graph.ChildType || !Enum.IsDefined(childType) ||
                graph.Consistency==null || graph.Consistency.Length>32 ||
                !Enum.TryParse<CosmicQueryGraphConsistency>(graph.Consistency,false,out var consistency) ||
                consistency.ToString()!=graph.Consistency || !Enum.IsDefined(consistency))
                throw new ArgumentException("Graph requires depth1â€“8, nodes1â€“1000, payload1â€“1048576 and canonical child type/consistency names.");
            var options=CosmicQueryGraphOptions.Create(consistency,graph.Recursive,graph.MaxChildDepth,
                childType,graph.MaximumNodes,graph.MaximumPayloadBytes);
            if(options.IsError)throw new ArgumentException(options.Message);
            var expanded=query.WithChildren(options.Result);
            if(expanded.IsError)throw new ArgumentException(expanded.Message);
            query=expanded.Result;
        }
        var parameter = Expression.Parameter(typeof(Holon), "h");
        if (where != null) query = Add(query, parameter, WhereExpression(where, parameter));
        foreach (var filter in filters)
            query = Add(query, parameter, Predicate(filter, parameter));

        Expression alternatives = null;
        foreach (var filter in anyOf)
        {
            var condition = Predicate(filter, parameter);
            alternatives = alternatives == null ? condition : Expression.OrElse(alternatives, condition);
        }
        if (alternatives != null) query = Add(query, parameter, alternatives);

        foreach(var group in anyChildren)
        {
            var child = RelationshipPredicate(group.Filters, group.AnyOf);
            if (group.Negated)
            {
                var navigation = Expression.Property(parameter, typeof(ISemanticHolon).GetProperty(nameof(ISemanticHolon.Children)));
                var any = Expression.Call(typeof(Enumerable), nameof(Enumerable.Any), new[] { typeof(IHolon) }, navigation, child);
                query = Add(query, parameter, Expression.Not(any));
                continue;
            }
            var related=query.WhereAnyChild(child);
            if(related.IsError)throw new ArgumentException(related.Message);
            query=related.Result;
        }
        foreach(var group in anyDescendants)
        {
            var limits=CosmicQueryTraversalOptions.Create(group.MaximumDepth,group.MaximumNodes);
            if(limits.IsError)throw new ArgumentException(limits.Message);
            var descendant = RelationshipPredicate(group.Filters, group.AnyOf);
            if (group.Negated)
            {
                var any = Expression.Call(typeof(CosmicQueryRelations), nameof(CosmicQueryRelations.AnyDescendant), null,
                    parameter, descendant, Expression.Constant(limits.Result));
                query = Add(query, parameter, Expression.Not(any));
                continue;
            }
            var related=query.WhereAnyDescendant(descendant,limits.Result);
            if(related.IsError)throw new ArgumentException(related.Message);
            query=related.Result;
        }

        if (orderBy == "None")
        {
            if (descending || !unorderedFederation && !unorderedKeyGrouping && (!includeCloudReadProfile
                || provider is not (ProviderType.ReservoirOASIS or ProviderType.XataOASIS or ProviderType.GoldskyOASIS or ProviderType.GelatoNetworkOASIS or ProviderType.LoomOASIS or ProviderType.SuiZkLoginOASIS or ProviderType.FaunaOASIS or ProviderType.Web3CoreOASIS or ProviderType.LocalFileOASIS or ProviderType.AzureStorageOASIS or ProviderType.ActivityPubOASIS or ProviderType.IPFSOASIS or ProviderType.SOLIDOASIS or ProviderType.AWSS3OASIS or ProviderType.PolybaseOASIS or ProviderType.GitcoinPassportOASIS or ProviderType.zkPassOASIS or ProviderType.TelegramOASIS or ProviderType.ChainlinkFunctionsOASIS or ProviderType.AlchemyOASIS or ProviderType.OnionOASIS or ProviderType.BasechainOASIS or ProviderType.FlyIOOASIS or ProviderType.ZkSyncSSOOASIS or ProviderType.LensV2OASIS or ProviderType.LitProtocolOASIS or ProviderType.AztecOASIS or ProviderType.AnkrOASIS or ProviderType.FarcasterOASIS or ProviderType.CeramicOASIS or ProviderType.TablelandOASIS or ProviderType.OracleDBOASIS or ProviderType.SQLServerDBOASIS or ProviderType.DuckDBOASIS or ProviderType.MotherDuckOASIS or ProviderType.CouchDBOASIS or ProviderType.ChromaOASIS or ProviderType.MinIOOASIS or ProviderType.PouchDBOASIS or ProviderType.MeilisearchOASIS or ProviderType.SolrOASIS or ProviderType.ElasticsearchOASIS or ProviderType.OpenSearchOASIS or ProviderType.ArcadeDBOASIS or ProviderType.SurrealDBOASIS or ProviderType.QdrantOASIS or ProviderType.RedisOASIS or ProviderType.ValKeyOASIS or ProviderType.GarnetOASIS or ProviderType.KeyDBOASIS or ProviderType.DragonflyOASIS or ProviderType.DynamoDBOASIS or ProviderType.AWSOASIS or ProviderType.TypesenseOASIS or ProviderType.PocketBaseOASIS or ProviderType.SupabaseOASIS or ProviderType.FirebaseOASIS or ProviderType.WeaviateOASIS or ProviderType.TigrisOASIS or ProviderType.UpstashOASIS or ProviderType.InfluxDBOASIS or ProviderType.CouchbaseOASIS or ProviderType.ArangoDBOASIS or ProviderType.CockroachDBOASIS or ProviderType.TimescaleDBOASIS or ProviderType.CassandraOASIS or ProviderType.RavenDBOASIS or ProviderType.ScyllaDBOASIS or ProviderType.LitestreamOASIS or ProviderType.PineconeOASIS or ProviderType.LanceDBOASIS or ProviderType.NeonOASIS or ProviderType.AlgoliaOASIS or ProviderType.NileOASIS or ProviderType.PlanetScaleOASIS or ProviderType.NetlifyBlobsOASIS or ProviderType.FastlyOASIS or ProviderType.DaprOASIS or ProviderType.HoloOASIS or ProviderType.CloudflareOASIS or ProviderType.VercelKVOASIS or ProviderType.DenoDeployOASIS or ProviderType.AppwriteOASIS or ProviderType.ConvexOASIS or ProviderType.TursoOASIS or ProviderType.MarqoOASIS or ProviderType.PostgreSQLOASIS or ProviderType.ScuttlebuttOASIS or ProviderType.MemcachedOASIS or ProviderType.ENSOffchainOASIS or ProviderType.OrbitDBOASIS or ProviderType.GUNOASIS or ProviderType.MilvusOASIS or ProviderType.ZillizOASIS or ProviderType.CloudinaryOASIS or ProviderType.PgVectorOASIS or ProviderType.ProofOfHumanityOASIS or ProviderType.OracleObjectStorageOASIS or ProviderType.SafeOASIS or ProviderType.DruidOASIS or ProviderType.PinotOASIS or ProviderType.TemporalOASIS or ProviderType.TenderlyOASIS or ProviderType.QuickNodeOASIS or ProviderType.InfuraOASIS or ProviderType.OrionProtocolOASIS or ProviderType.MapboxOASIS or ProviderType.DiscordOASIS or ProviderType.LivepeerOASIS or ProviderType.PinataOASIS or ProviderType.PushProtocolOASIS or ProviderType.LayerZeroOASIS or ProviderType.WorldIDOASIS or ProviderType.ReclaimProtocolOASIS or ProviderType.DecentralandOASIS or ProviderType.WakuOASIS or ProviderType.TheGraphOASIS or ProviderType.SubqueryOASIS or ProviderType.SelfProtocolOASIS or ProviderType.HolonymOASIS or ProviderType.CivicOASIS or ProviderType.MapLibreOASIS or ProviderType.GOMapOASIS or ProviderType.TRONOASIS or ProviderType.TheSandboxOASIS or ProviderType.PolygonIDOASIS or ProviderType.SEEDSOASIS or ProviderType.IntelOpenVINOOASIS or ProviderType.SolanaOASIS or ProviderType.GoogleCloudOASIS or ProviderType.EthereumOASIS or ProviderType.PolygonOASIS or ProviderType.ArbitrumOASIS or ProviderType.CosmosBlockChainOASIS or ProviderType.PolkadotOASIS or ProviderType.NEAROASIS or ProviderType.BaseOASIS or ProviderType.AvalancheOASIS or ProviderType.BNBChainOASIS or ProviderType.RootstockOASIS or ProviderType.StoryProtocolOASIS or ProviderType.LensOASIS or ProviderType.OptimismOASIS or ProviderType.LineaOASIS or ProviderType.ScrollOASIS or ProviderType.ZkSyncOASIS or ProviderType.AbstractOASIS or ProviderType.MonadOASIS or ProviderType.SeiOASIS or ProviderType.BerachainOASIS or ProviderType.RoninOASIS or ProviderType.ImmutableZkEVMOASIS or ProviderType.FlowOASIS or ProviderType.EASOASIS or ProviderType.SignProtocolOASIS or ProviderType.FantomOASIS or ProviderType.FilecoinOASIS or ProviderType.TelosOASIS or ProviderType.EOSIOOASIS or ProviderType.ChainLinkOASIS or ProviderType.BlueSkyOASIS or ProviderType.NostrOASIS or ProviderType.MatrixOASIS or ProviderType.BlockStackOASIS or ProviderType.WormholeOASIS or ProviderType.ChainflipOASIS or ProviderType.HyperlaneOASIS or ProviderType.LayerZeroV2OASIS or ProviderType.StargateOASIS or ProviderType.deBridgeOASIS or ProviderType.SynapseOASIS or ProviderType.ConnextOASIS or ProviderType.MidenOASIS or ProviderType.EspressoSystemsOASIS or ProviderType.EigenLayerOASIS or ProviderType.FhenixOASIS or ProviderType.AxelarOASIS or ProviderType.RitualOASIS or ProviderType.CelestiaOASIS or ProviderType.BlockscoutOASIS or ProviderType.ENSOASIS or ProviderType.EclipseOASIS or ProviderType.AkashOASIS or ProviderType.BittensorOASIS or ProviderType.ZcashOASIS or ProviderType.ClickHouseOASIS or ProviderType.QuestDBOASIS or ProviderType.CloudflareD1OASIS or ProviderType.NATSJetStreamOASIS or ProviderType.ThreeFoldOASIS or ProviderType.BitcoinOASIS or ProviderType.XRPLOASIS or ProviderType.StellarOASIS or ProviderType.AlgorandOASIS or ProviderType.AptosOASIS or ProviderType.HashgraphOASIS or ProviderType.SuiOASIS or ProviderType.ElrondOASIS or ProviderType.RadixOASIS or ProviderType.StarknetOASIS or ProviderType.TONOASIS or ProviderType.UrbitOASIS or ProviderType.ArweaveOASIS or ProviderType.CardanoOASIS)))
                throw new ArgumentException("OrderBy None requires a supported unordered query profile, without Descending.");
            var pointPage = query.Skip(skip);
            if (take.HasValue) pointPage = pointPage.Take(take.Value);
            if (pointPage.IsError) throw new ArgumentException(pointPage.Message);
            return pointPage.Result;
        }
        var ordered = orderBy switch
        {
            "Name" => descending ? query.OrderByDescending(h => h.Name) : query.OrderBy(h => h.Name),
            "Version" => descending ? query.OrderByDescending(h => h.Version) : query.OrderBy(h => h.Version),
            "Id" => descending ? query.OrderByDescending(h => h.Id) : query.OrderBy(h => h.Id),
            _ => throw new ArgumentException("OrderBy accepts Name, Version or Id.")
        };
        if (ordered.IsError) throw new ArgumentException(ordered.Message);
        var page = ordered.ThenBy(h => h.Id).Skip(skip);
        if (take.HasValue) page = page.Take(take.Value);
        if (page.IsError) throw new ArgumentException(page.Message);
        return page.Result;
    }

    private static Expression<Func<IHolon,bool>> RelationshipPredicate(CqlV1Filter[] filters,CqlV1Filter[] anyOf)
    {
        var child=Expression.Parameter(typeof(IHolon),"child");
        Expression condition=null;
        foreach(var filter in filters)
        {
            var next=Predicate(filter,child);
            condition=condition==null?next:Expression.AndAlso(condition,next);
        }
        Expression alternatives=null;
        foreach(var filter in anyOf)
        {
            var next=Predicate(filter,child);
            alternatives=alternatives==null?next:Expression.OrElse(alternatives,next);
        }
        if(alternatives!=null)condition=condition==null?alternatives:Expression.AndAlso(condition,alternatives);
        return Expression.Lambda<Func<IHolon,bool>>(condition ?? Expression.Constant(true),child);
    }

    /// <summary>
    /// What a caller sees by default: their own and public holons, and (when the host provides this) holons their owner shared
    /// with them, a group they are in, or everyone. Null keeps the plain owner/public rule. Set once at start-up.
    /// </summary>
    public static ICqlSharedReads SharedReads { get; set; }

    internal static NextGenSoftware.OASIS.Common.OASISResult<CosmicQueryReadAccess> DefaultReadAccess(Guid actor, ProviderType? provider)
        =>DefaultReadAccess(actor,provider,SharedReads);

    internal static NextGenSoftware.OASIS.Common.OASISResult<CosmicQueryReadAccess> DefaultReadAccess(Guid actor, ProviderType? provider,
        ICqlSharedReads shared)
    {
        if(shared==null||!shared.SharedReads)return CosmicQueryReadAccess.OwnerOrPublic(actor);
        // Inherited reads need the provider to walk up the parent chain natively; one that cannot keeps the plain shared rule.
        var inherited=shared.InheritedReads&&shared.ProviderWalksAncestors(provider);
        return CosmicQueryReadAccess.OwnerPublicOrShared(actor,shared.GroupsOf(actor),inherited);
    }

    private static CosmicQuery<Holon> Add(CosmicQuery<Holon> query, Guid actor,CosmicQueryReadAccess trusted,ProviderType? provider=null)
    {
        var access=trusted==null?DefaultReadAccess(actor,provider):new NextGenSoftware.OASIS.Common.OASISResult<CosmicQueryReadAccess>(trusted);
        if(access.IsError)throw new ArgumentException(access.Message);
        var secured = query.WithReadAccess(access.Result);
        if (secured.IsError) throw new ArgumentException(secured.Message);
        return secured.Result;
    }

    private static CosmicQuery<Holon> Add(CosmicQuery<Holon> query, ParameterExpression parameter, Expression predicate)
    {
        var result = query.Where(Expression.Lambda<Func<Holon, bool>>(predicate, parameter));
        if (result.IsError) throw new ArgumentException(result.Message);
        return result.Result;
    }

    private static string StringFilterMethod(CqlV1Operator operation) => operation switch
    {
        CqlV1Operator.Contains or CqlV1Operator.NotContains => nameof(string.Contains),
        CqlV1Operator.StartsWith or CqlV1Operator.NotStartsWith => nameof(string.StartsWith),
        CqlV1Operator.EndsWith or CqlV1Operator.NotEndsWith => nameof(string.EndsWith),
        _ => null
    };

    private static bool IsNegatedStringFilter(CqlV1Operator operation)
        => operation is CqlV1Operator.NotContains or CqlV1Operator.NotStartsWith or CqlV1Operator.NotEndsWith;

    private static Expression Predicate(CqlV1Filter filter, ParameterExpression parameter, bool projectionCondition = false)
    {
        if (filter == null || !Enum.IsDefined(filter.Operator) || !Enum.IsDefined(filter.Scalar))
            throw new ArgumentException("Defined filter operator and scalar required.");
        if (filter.Function.HasValue && (filter.Function != CqlV1Function.Utf16Length
            || filter.Operator is not (CqlV1Operator.Equal or CqlV1Operator.NotEqual
                or CqlV1Operator.GreaterThan or CqlV1Operator.GreaterThanOrEqual
                or CqlV1Operator.LessThan or CqlV1Operator.LessThanOrEqual)))
            throw new ArgumentException("Utf16Length requires an integer comparison.");
        var presenceTest = filter.Operator is CqlV1Operator.Exists or CqlV1Operator.IsNull
            or CqlV1Operator.IsMissing or CqlV1Operator.IsNotNull;
        Expression path;
        if (filter.MetadataPath != null)
        {
            if (filter.Field != null || filter.MetadataPath.Length is < 1 or > 4 ||
                filter.MetadataPath.Any(s => string.IsNullOrEmpty(s) || s.Length > 64 || s.Any(char.IsControl)))
                throw new ArgumentException("Use a metadata path of one to four bounded segments, without Field.");
            var segments = Expression.NewArrayInit(typeof(string), filter.MetadataPath.Select(s => Expression.Constant(s)));
            if (presenceTest)
            {
                if (filter.Value.ValueKind != JsonValueKind.Undefined) throw new ArgumentException("Existence/null tests do not accept Value.");
                Expression MetadataCall(string method) => Expression.Call(typeof(CosmicQueryMetadata), method, null, parameter, segments);
                return filter.Operator switch
                {
                    CqlV1Operator.Exists => MetadataCall(nameof(CosmicQueryMetadata.Exists)),
                    CqlV1Operator.IsNull => MetadataCall(nameof(CosmicQueryMetadata.IsNull)),
                    CqlV1Operator.IsMissing => Expression.Not(MetadataCall(nameof(CosmicQueryMetadata.Exists))),
                    _ => Expression.AndAlso(MetadataCall(nameof(CosmicQueryMetadata.Exists)),
                        Expression.Not(MetadataCall(nameof(CosmicQueryMetadata.IsNull))))
                };
            }
            var type = filter.Scalar switch
            {
                CqlV1Scalar.String => typeof(string), CqlV1Scalar.Integer => typeof(long), CqlV1Scalar.Int32 => typeof(int),
                CqlV1Scalar.UInt64 => typeof(ulong), CqlV1Scalar.Decimal => typeof(decimal), CqlV1Scalar.Double => typeof(double), CqlV1Scalar.Single => typeof(float),
                CqlV1Scalar.Boolean => typeof(bool), CqlV1Scalar.DateTime => typeof(DateTime), _ => typeof(Guid)
            };
            path = Expression.Call(typeof(CosmicQueryMetadata), "Value", new[] { type }, parameter, segments);
        }
        else
        {
            if (filter.Field is not ("Id" or "Name" or "Description" or "Version" or "IsActive" or "ParentHolonId")
                && !(projectionCondition && filter.Field == "IsPublic"))
                throw new ArgumentException("Unsupported canonical query field.");
            // Reflection on an interface does not include inherited interfaces.
            // Bind the one declared contract member (e.g. IHolonBase.Name).
            var property = parameter.Type.IsInterface
                ? parameter.Type.GetInterfaces().Append(parameter.Type).SelectMany(type => type.GetProperties())
                    .Where(member => member.Name == filter.Field).Distinct().Single()
                : parameter.Type.GetProperty(filter.Field);
            path = Expression.Property(parameter, property);
            if (presenceTest)
            {
                if (path.Type != typeof(string) || filter.Operator is not (CqlV1Operator.IsNull or CqlV1Operator.IsNotNull))
                    throw new ArgumentException("Canonical null tests require a text field; metadata presence tests require MetadataPath.");
                if (filter.Value.ValueKind != JsonValueKind.Undefined)
                    throw new ArgumentException("Null tests do not accept Value.");
                var absent = Expression.Constant(null, path.Type);
                return filter.Operator == CqlV1Operator.IsNull
                    ? Expression.Equal(path, absent) : Expression.NotEqual(path, absent);
            }
        }

        if (filter.Function == CqlV1Function.Utf16Length)
        {
            if (path.Type != typeof(string))
                throw new ArgumentException("Utf16Length requires a declared string path.");
            path = Expression.Convert(Expression.Property(path, nameof(string.Length)), typeof(long));
        }

        if (filter.Operator == CqlV1Operator.In)
        {
            if (filter.Value.ValueKind != JsonValueKind.Array || filter.Value.GetArrayLength() is < 1 or > 100)
                throw new ArgumentException("In requires an array of1â€“100 exact bounded literals.");
            var values = Expression.NewArrayInit(path.Type,
                filter.Value.EnumerateArray().Select(json => Literal(json, path.Type)));
            // One membership AST. Never expand this into point queries or in-memory filtering.
            return Expression.Call(typeof(Enumerable), nameof(Enumerable.Contains), new[] { path.Type }, values, path);
        }

        if (filter.Operator is CqlV1Operator.Like or CqlV1Operator.NotLike)
        {
            if (path.Type != typeof(string) || filter.Scalar != CqlV1Scalar.String || filter.Value.ValueKind != JsonValueKind.Object)
                throw new ArgumentException("LIKE requires a string field and a pattern value object.");
            string pattern = null;
            string escape = null;
            var hasEscape = false;
            var hasComparison = false;
            var ignoreCase = false;
            foreach (var property in filter.Value.EnumerateObject())
            {
                if (property.Name == "pattern" && pattern == null && property.Value.ValueKind == JsonValueKind.String)
                    pattern = property.Value.GetString();
                else if (property.Name == "escape" && !hasEscape && property.Value.ValueKind == JsonValueKind.String)
                {
                    escape = property.Value.GetString();
                    hasEscape = true;
                }
                else if (property.Name == "comparison" && !hasComparison && property.Value.ValueKind == JsonValueKind.String
                    && property.Value.GetString() is "Ordinal" or "OrdinalIgnoreCase")
                {
                    hasComparison = true;
                    ignoreCase = property.Value.GetString() == "OrdinalIgnoreCase";
                }
                else throw new ArgumentException("LIKE accepts a pattern, one optional escape and Ordinal or OrdinalIgnoreCase comparison.");
            }
            if (pattern == null) throw new ArgumentException("LIKE requires a pattern.");
            var marker = ignoreCase ? nameof(CosmicQueryText.ILike) : nameof(CosmicQueryText.Like);
            var match = Expression.Call(typeof(CosmicQueryText), marker, null,
                path, Expression.Constant(pattern), Expression.Constant(escape, typeof(string)));
            return filter.Operator == CqlV1Operator.Like ? match : RejectMissingText(filter, parameter, match);
        }

        var literal = Literal(filter.Value, path.Type);
        var stringMethod = StringFilterMethod(filter.Operator);
        if (stringMethod != null)
        {
            if (path.Type != typeof(string)) throw new ArgumentException("String operation requires a string field.");
            // Prefix/suffix single-argument overloads use the current culture. CQL's
            // portable native contract requires ordinal semantics explicitly.
            var method = typeof(string).GetMethod(stringMethod, new[] { typeof(string), typeof(StringComparison) });
            var match = Expression.Call(path, method, literal, Expression.Constant(StringComparison.Ordinal));
            if (!IsNegatedStringFilter(filter.Operator))
                return match;

            return RejectMissingText(filter, parameter, match);
        }
        var node = filter.Operator switch
        {
            CqlV1Operator.Equal => ExpressionType.Equal, CqlV1Operator.NotEqual => ExpressionType.NotEqual,
            CqlV1Operator.GreaterThan => ExpressionType.GreaterThan, CqlV1Operator.GreaterThanOrEqual => ExpressionType.GreaterThanOrEqual,
            CqlV1Operator.LessThan => ExpressionType.LessThan, CqlV1Operator.LessThanOrEqual => ExpressionType.LessThanOrEqual,
            _ => throw new ArgumentException("Unsupported filter operation.")
        };
        return Expression.MakeBinary(node, path, literal);
    }

    private static Expression RejectMissingText(CqlV1Filter filter, ParameterExpression parameter, Expression match)
    {
        var exists = Predicate(new CqlV1Filter
        {
            Field = filter.Field,
            MetadataPath = filter.MetadataPath,
            Operator = CqlV1Operator.IsNotNull
        }, parameter);
        return Expression.AndAlso(exists, Expression.Not(match));
    }

    // Scalar comparisons and membership share the same precision/type boundary.
    private static ConstantExpression Literal(JsonElement json, Type type)
    {
        object value;
        if (type == typeof(string) && json.ValueKind == JsonValueKind.String && json.GetString().Length <= 512) value = json.GetString();
        else if (type == typeof(bool) && json.ValueKind is JsonValueKind.True or JsonValueKind.False) value = json.GetBoolean();
        else if (type == typeof(long) && TryInt64(json, out var number)) value = number;
        else if (type == typeof(int) && json.ValueKind == JsonValueKind.Number && json.TryGetInt32(out var integer)) value = integer;
        else if (type == typeof(Guid) && json.ValueKind == JsonValueKind.String && Guid.TryParseExact(json.GetString(), "D", out var guid)) value = guid;
        else if (type == typeof(ulong) && TryUInt64(json, out var unsigned)) value = unsigned;
        else if (type == typeof(float) && TrySingle(json, out var finiteSingle)) value = finiteSingle;
        else if (type == typeof(double) && TryDouble(json, out var finiteDouble)) value = finiteDouble;
        else if (type == typeof(decimal) && TryDecimal(json, out var exactDecimal)) value = exactDecimal;
        else if (type == typeof(DateTime) && TryUtcDate(json, out var utc)) value = utc;
        else throw new ArgumentException("Value must match the exact bounded scalar type.");
        return Expression.Constant(value, type);
    }
}

/// <summary>
/// The host's answer to "what has been shared with this caller": whether shared reads are on, the caller's groups, and
/// whether the provider about to run the query can walk up the parent chain natively.
/// </summary>
public interface ICqlSharedReads
{
    /// <summary>Queries also return holons shared with the caller, their groups, or everyone.</summary>
    bool SharedReads { get; }
    /// <summary>Also return holons below one that granted read to everything beneath it, where the provider can.</summary>
    bool InheritedReads { get; }
    /// <summary>The groups the caller belongs to, including groups of groups. A failed lookup returns none (shares less, never more).</summary>
    System.Collections.Generic.IReadOnlyCollection<Guid> GroupsOf(Guid actor);
    /// <summary>The provider (null: the current default) declares native ancestor support.</summary>
    bool ProviderWalksAncestors(ProviderType? provider);
}
