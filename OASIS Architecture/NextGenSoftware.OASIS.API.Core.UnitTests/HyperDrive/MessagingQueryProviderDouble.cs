using System.Collections.ObjectModel;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

/// <summary>
/// Gives a mocked storage provider the typed-query contract messaging reads through, answered from the records the test
/// holds. The predicate, ordering and window are evaluated here exactly as a provider must: equality, inequality,
/// greater-than and membership over metadata, ordered by metadata or Id, then offset and limit. As in the shared query
/// contract (and the SQLite and MongoDB translators), a missing value or a value of another type than the path declares
/// never satisfies a comparison, inequality included, and orders as missing; a metadata existence test is true when the
/// key is stored. A test can instead make every query fail, to prove a provider that cannot answer is reported and never
/// read as empty. <see cref="AttachConditionalStore"/> adds the conditional writes every messaging record write uses.
/// </summary>
internal static class MessagingQueryProviderDouble
{
    internal static void Attach(Mock<IOASISStorageProvider> provider, Func<IEnumerable<IHolon>> records, string failure = null)
    {
        var type = provider.Object.ProviderType.Value;
        var equality = new[] { CosmicQueryComparisonOperator.Equal, CosmicQueryComparisonOperator.NotEqual };
        var ordered = Enum.GetValues<CosmicQueryComparisonOperator>();
        var metadata = new[]
        {
            new CosmicQueryMetadataCapability(typeof(string), equality, Enum.GetValues<CosmicQueryStringOperator>(), supportsMembership: true, supportsOrdering: true),
            new CosmicQueryMetadataCapability(typeof(long), ordered, supportsMembership: true, supportsOrdering: true)
        };
        var fields = new[] { new CosmicQueryFieldCapability("Id", typeof(Guid), equality, Array.Empty<CosmicQueryStringOperator>(), supportsOrdering: true) };
        var capabilities = new CosmicQueryCapabilities(
            CosmicQueryFeatures.Metadata | CosmicQueryFeatures.MetadataExists | CosmicQueryFeatures.Membership | CosmicQueryFeatures.Ordering
            | CosmicQueryFeatures.Paging | CosmicQueryFeatures.And | CosmicQueryFeatures.Or | CosmicQueryFeatures.Not | CosmicQueryFeatures.BooleanConstant,
            fields, metadata);
        var scalars = new CosmicScalarCapabilities(CosmicScalarOperation.Count, CosmicScalarOperation.LongCount);

        var rows = provider.As<ICosmicQueryScalarStorageProvider>();
        rows.SetupGet(x => x.QueryProviderType).Returns(type);
        rows.SetupGet(x => x.QueryCapabilities).Returns(capabilities);
        rows.Setup(x => x.ExecuteCosmicQueryAsync(It.IsAny<CosmicQueryPlan<Holon>>(), It.IsAny<int>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CosmicQueryPlan<Holon> plan, int maximum, CancellationToken _) =>
            {
                if (failure != null)
                    return new OASISResult<IReadOnlyList<IHolon>> { IsError = true, Message = failure };
                var window = Evaluate(plan.Query, records()).ToList();
                return new OASISResult<IReadOnlyList<IHolon>>(window.Take(Math.Min(maximum, plan.Query.Limit ?? int.MaxValue)).ToList());
            });
        var counts = rows;
        counts.SetupGet(x => x.QueryProviderType).Returns(type);
        counts.SetupGet(x => x.QueryCapabilities).Returns(capabilities);
        counts.SetupGet(x => x.ScalarCapabilities).Returns(scalars);
        counts.Setup(x => x.ExecuteCosmicScalarAsync<Holon, long>(It.IsAny<CosmicScalarPlan<Holon, long>>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((CosmicScalarPlan<Holon, long> plan, CancellationToken _) =>
                failure != null
                    ? new OASISResult<long> { IsError = true, Message = failure }
                    : CosmicScalarResults.FromCount(plan.Query, Filter(plan.Query.Source, records()).Count()));
    }

    /// <summary>
    /// Stores records in <paramref name="stored"/> the way a conditional provider must: a load returns the record with
    /// its native revision (a missing one is a RecordNotFound error, as MongoDBOASIS answers), and a conditional write commits only when every expected
    /// revision is the stored one (absent for a create), otherwise it is refused with the concurrency conflict code.
    /// <paramref name="reject"/> may refuse a write with a message, as a failing store would. The mock must have been
    /// created with <see cref="IConditionalHolonStorageProvider"/>.
    /// </summary>
    internal static Mock<IConditionalHolonStorageProvider> AttachConditionalStore(Mock<IOASISStorageProvider> provider,
        IDictionary<Guid, IHolon> stored, Func<IHolon, string?>? reject = null)
    {
        provider.Setup(x => x.LoadHolonAsync(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(),
                It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .ReturnsAsync((Guid id, bool _, bool _, int _, bool _, bool _, int _) => Load(stored, id));
        provider.Setup(x => x.LoadHolon(It.IsAny<Guid>(), It.IsAny<bool>(), It.IsAny<bool>(),
                It.IsAny<int>(), It.IsAny<bool>(), It.IsAny<bool>(), It.IsAny<int>()))
            .Returns((Guid id, bool _, bool _, int _, bool _, bool _, int _) => Load(stored, id));
        var conditional = provider.As<IConditionalHolonStorageProvider>();
        conditional.Setup(x => x.ExecuteConditionalHolonWriteAsync(It.IsAny<ConditionalHolonWriteRequest>(), It.IsAny<CancellationToken>()))
            .ReturnsAsync((ConditionalHolonWriteRequest request, CancellationToken _) => Write(stored, request, reject));
        conditional.Setup(x => x.ExecuteConditionalHolonWrite(It.IsAny<ConditionalHolonWriteRequest>()))
            .Returns((ConditionalHolonWriteRequest request) => Write(stored, request, reject));
        return conditional;
    }

    private static OASISResult<IHolon> Load(IDictionary<Guid, IHolon> stored, Guid id) =>
        stored.TryGetValue(id, out var holon)
            ? new OASISResult<IHolon>(holon) { IsLoaded = true }
            // The shape MongoDBOASIS, the deployed store, answers for an absent record.
            : new OASISResult<IHolon> { IsError = true, ErrorCount = 1, ErrorCode = OASISResultErrorCodes.RecordNotFound, Message = "Holon not found." };

    private static OASISResult<IEnumerable<IHolon>> Write(IDictionary<Guid, IHolon> stored, ConditionalHolonWriteRequest request, Func<IHolon, string?>? reject)
    {
        var authority = request.Write.Authority;
        foreach (var condition in request.Write.Conditions)
        {
            var current = stored.TryGetValue(condition.HolonId, out var existing) ? CosmicConcurrency.GetProviderRevisionId(existing, authority) : null;
            if (current != condition.ExpectedRevisionId)
                return new OASISResult<IEnumerable<IHolon>> { IsError = true, ErrorCode = CosmicConcurrencyException.Code, Message = "The stored revision changed." };
        }
        foreach (var root in request.Roots)
        {
            var refusal = reject?.Invoke(root);
            if (refusal != null) return new OASISResult<IEnumerable<IHolon>> { IsError = true, Message = refusal };
        }
        foreach (var root in request.Roots)
        {
            CosmicConcurrency.SetProviderRevisionId(root, authority, Guid.NewGuid());
            stored[root.Id] = root;
        }
        return new OASISResult<IEnumerable<IHolon>>(request.Roots.ToList()) { IsSaved = true };
    }

    private static IEnumerable<IHolon> Filter(CosmicQuery<Holon> query, IEnumerable<IHolon> records) =>
        records.Where(h => query.Predicates.All(p => Matches(p, h)));

    private static IEnumerable<IHolon> Evaluate(CosmicQuery<Holon> query, IEnumerable<IHolon> records)
    {
        IEnumerable<IHolon> rows = Filter(query, records);
        IOrderedEnumerable<IHolon> sorted = null;
        foreach (var order in query.Orderings)
        {
            Func<IHolon, object> key = h => Read(order.Path, h);
            var comparer = Comparer<object>.Create(CompareValues);
            sorted = sorted == null
                ? (order.Descending ? rows.OrderByDescending(key, comparer) : rows.OrderBy(key, comparer))
                : (order.Descending ? sorted.ThenByDescending(key, comparer) : sorted.ThenBy(key, comparer));
        }
        return (sorted ?? rows).Skip(query.Offset);
    }

    /// <summary>The stored value at a path, or null when it is missing or not of the path's declared type.</summary>
    private static object Read(CosmicQueryPath path, IHolon holon)
    {
        if (!path.IsMetadata)
            return path.Segments[0] == "Id" ? holon.Id : throw new NotSupportedException(path.Segments[0]);
        if (holon.MetaData == null || !holon.MetaData.TryGetValue(path.Segments[0], out var value) || value == null)
            return null;
        return path.ScalarKind switch
        {
            CosmicQueryScalarKind.String => value as string,
            CosmicQueryScalarKind.Int64 => value is long or int or short or sbyte or byte or ushort or uint ? value : null,
            CosmicQueryScalarKind.Guid => value is Guid ? value : null,
            _ => throw new NotSupportedException(path.ScalarKind.ToString())
        };
    }

    private static int CompareValues(object left, object right)
    {
        if (left == null || right == null) return left == null ? (right == null ? 0 : -1) : 1;
        if (left is Guid a && right is Guid b) return a.CompareTo(b);
        if (left is string x && right is string y) return string.CompareOrdinal(x, y);
        return Convert.ToInt64(left).CompareTo(Convert.ToInt64(right));
    }

    private static bool Matches(CosmicQueryPredicate predicate, IHolon holon)
    {
        switch (predicate)
        {
            case CosmicQueryBoolean boolean: return boolean.Value;
            case CosmicQueryMetadataTest test when test.Kind == CosmicQueryMetadataTestKind.Exists:
                return holon.MetaData != null && holon.MetaData.ContainsKey(test.Segments[0]);
            case CosmicQueryNot not: return !Matches(not.Operand, holon);
            case CosmicQueryLogical logical:
                return logical.IsAnd ? Matches(logical.Left, holon) && Matches(logical.Right, holon)
                                     : Matches(logical.Left, holon) || Matches(logical.Right, holon);
            case CosmicQueryMembership membership:
                var member = Read(membership.Path, holon);
                return member != null && membership.Values.Any(v => CompareValues(member, v.Value) == 0);
            case CosmicQueryComparison comparison:
                var actual = Read(comparison.Path, holon);
                if (actual == null) return false;
                var compared = CompareValues(actual, comparison.Literal.Value);
                return comparison.Operator switch
                {
                    CosmicQueryComparisonOperator.Equal => compared == 0,
                    CosmicQueryComparisonOperator.NotEqual => compared != 0,
                    CosmicQueryComparisonOperator.GreaterThan => compared > 0,
                    CosmicQueryComparisonOperator.GreaterThanOrEqual => compared >= 0,
                    CosmicQueryComparisonOperator.LessThan => compared < 0,
                    _ => compared <= 0
                };
            default: throw new NotSupportedException(predicate.GetType().Name);
        }
    }
}
