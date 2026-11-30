using System;
using System.Collections.Generic;
using System.Linq;
using System.Text.Json;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Data;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Cql;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

public sealed class CqlVirtualProjectionTests
{
    [Fact]
    public void SharedProjectionKeepsExactTypedMetadataAndIdentity()
    {
        var request = Request();
        var projection = CqlV1Compiler.CompileVirtualProjection(request);
        var match = Assert.Single(projection.Matches);
        Assert.Equal("category", match.Field);
        Assert.Equal("coffee", match.Value);
        Assert.Equal(new[] { "stock" }, projection.ProjectedFields);

        var column = Assert.Single(projection.Columns);
        Assert.Equal("Stock", column.Alias);
        Assert.Equal(typeof(long), column.InputType);
        Assert.Equal(typeof(long), column.ValueType);
        Assert.False(column.Nullable);
    }

    [Fact]
    public void MappingCannotBeDroppedBySingleSourceCompilerOrUnsupportedPredicate()
    {
        var request = Request();
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileProjection(request, Guid.NewGuid(), ProviderType.MongoDBOASIS));
        request.Filters[0].Operator = CqlV1Operator.In;
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileVirtualProjection(request));
    }

    [Theory]
    [InlineData(CqlV1Operator.Contains, NativeRecordFunction.Contains)]
    [InlineData(CqlV1Operator.StartsWith, NativeRecordFunction.StartsWith)]
    [InlineData(CqlV1Operator.EndsWith, NativeRecordFunction.EndsWith)]
    [InlineData(CqlV1Operator.NotContains, NativeRecordFunction.Contains)]
    [InlineData(CqlV1Operator.NotStartsWith, NativeRecordFunction.StartsWith)]
    [InlineData(CqlV1Operator.NotEndsWith, NativeRecordFunction.EndsWith)]
    public void MixedStringMatchKeepsItsLiteralAndInputDomain(CqlV1Operator operation, NativeRecordFunction function)
    {
        var request = Request();
        request.Filters[0].Operator = operation;
        request.Filters[0].Value = JsonSerializer.SerializeToElement("$.*'\u0000\U0001F600");
        var match = Assert.Single(CqlV1Compiler.CompileVirtualProjection(request).Matches);
        Assert.Equal(function, match.Function);
        Assert.Equal(operation is CqlV1Operator.NotContains or CqlV1Operator.NotStartsWith or CqlV1Operator.NotEndsWith
            ? NextGenSoftware.OASIS.API.Core.Queries.CosmicQueryComparisonOperator.NotEqual
            : NextGenSoftware.OASIS.API.Core.Queries.CosmicQueryComparisonOperator.Equal, match.Operator);
        Assert.Equal("$.*'\u0000\U0001F600", match.Value);
        request.Filters[0].Scalar = CqlV1Scalar.Integer;
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileVirtualProjection(request));
        request.Filters[0].Scalar = CqlV1Scalar.String;
        request.Filters[0].Function = CqlV1Function.Utf16Length;
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileVirtualProjection(request));
    }

    [Fact]
    public void MixedProjectionPreservesTheStoredBranchBudgetUntilAfterMerge()
    {
        var request = Request();
        request.Take = 1;
        request.Skip = 2;
        request.Descending = true;
        CqlV1Compiler.CompileVirtualProjection(request);
        var actor = Guid.NewGuid();
        var mixed = CqlV1Compiler.CompileProjection(request, actor, ProviderType.MongoDBOASIS,
            null, CqlVirtualProjection.MaximumRows);
        Assert.Equal(CqlVirtualProjection.MaximumRows, mixed.Source.Limit);
        Assert.Equal(0, mixed.Source.Offset);
        Assert.Equal(1, request.Take);
        Assert.Equal(2, request.Skip);

        request.VirtualMappingId = null;
        var ordinary = CqlV1Compiler.CompileProjection(request, actor, ProviderType.MongoDBOASIS);
        Assert.Equal(1, ordinary.Source.Limit);
        Assert.Equal(2, ordinary.Source.Offset);

        request.Skip = CqlVirtualProjection.MaximumRows * 2;
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileVirtualProjection(request));
    }

    [Theory]
    [InlineData("customer name", true)]
    [InlineData(" ", false)]
    [InlineData("OASIS.Native.key", false)]
    [InlineData("oasis.virtual.snapshot", false)]
    [InlineData("name\nline", false)]
    public void MappingAndQueryUseTheSameMetadataAliases(string field, bool allowed)
    {
        Assert.Equal(allowed, CqlV1Compiler.IsVirtualField(field));
        Assert.True(CqlV1Compiler.IsVirtualField(new string('a', 64)));
        Assert.False(CqlV1Compiler.IsVirtualField(new string('a', 65)));
    }

    [Fact]
    public void MixedProjectionPreservesAllTypedPredicatesAndSnapshotBindings()
    {
        var request = Request();
        request.Filters = request.Filters.Append(new CqlV1Filter { MetadataPath = new[] { "active" },
            Scalar = CqlV1Scalar.Boolean, Operator = CqlV1Operator.Equal,
            Value = JsonSerializer.SerializeToElement(true) }).ToArray();

        var projection = CqlV1Compiler.CompileVirtualProjection(request);
        Assert.Equal(new[] { "category", "active" }, projection.Matches.Select(match => match.Field));
        Assert.Equal(true, Assert.IsType<bool>(projection.Matches[1].Value));
        Assert.Equal(new[] { "name", "category", "active" },
            NativeDataController.VirtualSnapshotFields(projection.Matches.Select(match => match.Field), new[] { "name" }));
    }

    [Fact]
    public void SnapshotRetainsTheFilterFieldWithoutExceedingTheNativeProjectionLimit()
    {
        Assert.Equal(new[] { "name", "tier" }, NativeDataController.VirtualSnapshotFields(new[] { "tier" }, new[] { "name" }));
        Assert.Equal(new[] { "tier", "name" }, NativeDataController.VirtualSnapshotFields(new[] { "tier" }, new[] { "tier", "name" }));
        Assert.Null(NativeDataController.VirtualSnapshotFields(new[] { "tier" }, new[] { "name", "name" }));
        Assert.Null(NativeDataController.VirtualSnapshotFields(new[] { "tier" }, new[] { "" }));

        var maximum = Enumerable.Range(1, 32).Select(index => "field" + index).ToArray();
        Assert.Null(NativeDataController.VirtualSnapshotFields(new[] { "tier" }, maximum));
        Assert.Equal(maximum, NativeDataController.VirtualSnapshotFields(new[] { "field32" }, maximum));
    }

    [Theory]
    [InlineData(CqlProjectionV1ResultOperation.CountValues)]
    [InlineData(CqlProjectionV1ResultOperation.CountDistinct)]
    public void MixedComputedCountRetainsTheTypedNativeValue(CqlProjectionV1ResultOperation operation)
    {
        var mapping = Guid.NewGuid();
        var distinct = operation == CqlProjectionV1ResultOperation.CountDistinct ? "DISTINCT " : "";
        var compiled = new CqlTextCompiler().Compile(
            $"SELECT COUNT({distinct}COALESCE(CAST(metadata.label AS STRING), 'unknown')) AS Total " +
            $"FROM MongoDBOASIS WITH VIRTUAL MAPPING '{mapping:D}' WHERE metadata.category = 'coffee'");
        Assert.Equal("data/query-cql/projection/mixed", compiled.Path);
        Assert.Equal("Total", compiled.ScalarAlias);
        var request = compiled.Body.Deserialize<CqlProjectionV1Request>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal<Guid?>(mapping, request.VirtualMappingId);
        Assert.Equal(operation, request.ResultOperation);

        var mapped = CqlV1Compiler.CompileVirtualProjection(request);
        var column = Assert.Single(mapped.Columns);
        Assert.Equal(NativeRecordFunction.TextCoalesce, column.Function);
        Assert.Equal(typeof(string), column.ValueType);
        Assert.False(column.Nullable);

        var stored = CqlV1Compiler.CompileProjection(request, Guid.NewGuid(), ProviderType.MongoDBOASIS,
            null, CqlVirtualProjection.MaximumRows);
        Assert.Equal(typeof(string), stored.Columns[1].ValueType);

        request.ResultOperation = CqlProjectionV1ResultOperation.Sum;
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileVirtualProjection(request));
    }

    [Theory]
    [InlineData("MIN", "COALESCE(CAST(metadata.label AS STRING), 'unknown')", CqlProjectionV1ResultOperation.Min, typeof(string))]
    [InlineData("MAX", "CASE WHEN CAST(metadata.enabled AS BOOLEAN) = TRUE THEN 'yes' ELSE 'no' END", CqlProjectionV1ResultOperation.Max, typeof(string))]
    [InlineData("SUM", "COALESCE(CAST(metadata.score AS INT32), 0)", CqlProjectionV1ResultOperation.Sum, typeof(int))]
    [InlineData("AVG", "COALESCE(CAST(metadata.score AS INT32), 0)", CqlProjectionV1ResultOperation.Average, typeof(int))]
    public void MixedComputedReductionUsesTheNativeOutputDomain(string aggregate, string expression,
        CqlProjectionV1ResultOperation operation, Type outputType)
    {
        var mapping = Guid.NewGuid();
        var compiled = new CqlTextCompiler().Compile(
            $"SELECT {aggregate}({expression}) FROM MongoDBOASIS WITH VIRTUAL MAPPING '{mapping:D}'");
        Assert.Equal("data/query-cql/projection/mixed", compiled.Path);
        var request = compiled.Body.Deserialize<CqlProjectionV1Request>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(operation, request.ResultOperation);
        var mapped = Assert.Single(CqlV1Compiler.CompileVirtualProjection(request).Columns);
        Assert.Equal(outputType, mapped.ValueType);
        var stored = CqlV1Compiler.CompileProjection(request, Guid.NewGuid(), ProviderType.MongoDBOASIS,
            null, CqlVirtualProjection.MaximumRows);
        Assert.Equal(outputType, stored.Columns[1].ValueType);
    }

    [Fact]
    public void MixedComputedGroupingBindsExactReplacementAndAcceptsDistinctInputs()
    {
        var mapping = Guid.NewGuid();
        var actor = Guid.NewGuid();
        var compiled = new CqlTextCompiler().Compile(
            "SELECT COALESCE(CAST(metadata.region AS STRING), 'unknown') AS Region, "
            + "COALESCE(CAST(metadata.region AS STRING), 'missing') AS AlternateRegion, COUNT(*) AS Total "
            + $"FROM MongoDBOASIS WITH VIRTUAL MAPPING '{mapping:D}' GROUP BY Region, AlternateRegion");
        Assert.Equal("data/query-cql/projection/mixed", compiled.Path);
        var request = compiled.Body.Deserialize<CqlProjectionV1Request>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(CqlProjectionV1ResultOperation.Group, request.ResultOperation);
        Assert.Equal(2, CqlV1Compiler.CompileVirtualProjection(request).Columns.Length);
        var stored = CqlV1Compiler.CompileProjection(request, actor, ProviderType.MongoDBOASIS,
            CosmicQueryReadAccess.OwnerOrPublic(actor).Result, CqlVirtualProjection.MaximumRows);
        Assert.NotNull(CqlV1Compiler.CompileMixedGrouping(stored, request.Grouping));

        request.Grouping.Keys[0].NullReplacement = "different";
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileMixedGrouping(stored, request.Grouping));
    }

    [Fact]
    public void MixedCaseGroupingBindsBothArmsOfEachProjectedKey()
    {
        var mapping = Guid.NewGuid();
        var actor = Guid.NewGuid();
        const string status = "CASE WHEN CAST(metadata.enabled AS BOOLEAN) = TRUE THEN 'yes' ELSE 'no' END";
        const string label = "CASE WHEN CAST(metadata.enabled AS BOOLEAN) = TRUE THEN 'on' ELSE 'off' END";
        var sql = $"SELECT {status} AS Status, {label} AS Label, "
            + $"COUNT(*) AS Total FROM MongoDBOASIS WITH VIRTUAL MAPPING '{mapping:D}'";
        var compiler = new CqlTextCompiler();
        var compiled = compiler.Compile($"{sql} GROUP BY {status}, {label} HAVING {status} = 'yes' ORDER BY {label}");
        var aliasGrouping = compiler.Compile($"{sql} GROUP BY Status, Label HAVING Status = 'yes' ORDER BY Label");
        Assert.Equal(aliasGrouping.Body.GetRawText(), compiled.Body.GetRawText());
        Assert.Equal("data/query-cql/projection/mixed", compiled.Path);
        var request = compiled.Body.Deserialize<CqlProjectionV1Request>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        Assert.Equal(2, CqlV1Compiler.CompileVirtualProjection(request).Columns.Length);
        var stored = CqlV1Compiler.CompileProjection(request, actor, ProviderType.MongoDBOASIS,
            CosmicQueryReadAccess.OwnerOrPublic(actor).Result, CqlVirtualProjection.MaximumRows);
        Assert.NotNull(CqlV1Compiler.CompileMixedGrouping(stored, request.Grouping));

        request.Grouping.Keys[0].WhenTrue = "on";
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileMixedGrouping(stored, request.Grouping));
        request.Grouping.Keys[0].WhenTrue = "yes";
        request.Grouping.Keys[0].WhenFalse = "off";
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileMixedGrouping(stored, request.Grouping));
    }

    [Fact]
    public void MixedGroupedComputedReductionsBindOnlyExactCapturedInputAliases()
    {
        var actor = Guid.NewGuid();
        var mapping = Guid.NewGuid();
        var compiled = new CqlTextCompiler().Compile(
            "SELECT CAST(metadata.team AS STRING) AS Team, "
            + "SUM(COALESCE(CAST(metadata.amount AS INT32), 0)) AS Total, "
            + "COUNT(DISTINCT COALESCE(CAST(metadata.amount AS INT32), 1)) AS UniqueAmounts "
            + $"FROM MongoDBOASIS WITH VIRTUAL MAPPING '{mapping:D}' GROUP BY Team");
        var decoded = compiled.Body.Deserialize<CqlProjectionV1Request>(new JsonSerializerOptions(JsonSerializerDefaults.Web));
        var request = CqlRequestCapture.Capture(decoded);
        Assert.Equal(decoded.Grouping.Columns[1].ProjectedInputAlias, request.Grouping.Columns[1].ProjectedInputAlias);
        decoded.Grouping.Columns[1].ProjectedInputAlias = "discarded-caller-mutation";
        Assert.Equal(3, CqlV1Compiler.CompileVirtualProjection(request).Columns.Length);
        var projection = CqlV1Compiler.CompileProjection(request, actor, ProviderType.MongoDBOASIS,
            CosmicQueryReadAccess.OwnerOrPublic(actor).Result, CqlVirtualProjection.MaximumRows);
        var prepared = CqlV1Compiler.CompileMixedGrouping(projection, request.Grouping);
        Assert.Equal(typeof(int), prepared.Selection.Columns[1].ValueType);
        Assert.Equal(typeof(long), prepared.Selection.Columns[2].ValueType);
        Assert.NotEqual(request.Grouping.Columns[1].ProjectedInputAlias, request.Grouping.Columns[2].ProjectedInputAlias);

        request.Grouping.Columns[1].ProjectedInputAlias = "missing";
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileMixedGrouping(projection, request.Grouping));
        request.Grouping.Columns[1].ProjectedInputAlias = request.Columns[1].Alias;
        Assert.Throws<ArgumentException>(() => CqlV1Compiler.CompileMixedGrouping(projection, request.Grouping));
    }

    private static CqlProjectionV1Request Request() => new()
    {
        VirtualMappingId = Guid.NewGuid(),
        OrderBy = "Id",
        Take = 10,
        Filters = new[]
        {
            new CqlV1Filter { MetadataPath = new[] { "category" }, Scalar = CqlV1Scalar.String,
                Operator = CqlV1Operator.Equal, Value = JsonSerializer.SerializeToElement("coffee") }
        },
        Columns = new[]
        {
            new CqlProjectionV1Column { Alias = "Id", Field = "Id" },
            new CqlProjectionV1Column { Alias = "Stock", MetadataPath = new[] { "stock" }, ValueType = "Int64" }
        }
    };

    [Fact]
    public void LengthSnapshotRetainsTheStringFieldAndOriginalValue()
    {
        var filter = new CqlV1Filter { MetadataPath = new[] { "title" }, Scalar = CqlV1Scalar.String,
            Function = CqlV1Function.Utf16Length, Operator = CqlV1Operator.GreaterThanOrEqual,
            Value = JsonSerializer.SerializeToElement("2") };
        var filters = CqlV1Compiler.CompileVirtualMatches(new[] { filter });
        Assert.Equal(new[] { "name", "title" }, NativeDataController.VirtualSnapshotFields(
            filters.Select(item => item.Field), new[] { "name" }));
        var owner = Guid.NewGuid();
        var native = new NativeRecord("items", "one", new Dictionary<string, object>
            { ["title"] = "\U0001F600", ["name"] = "selected" });
        var row = VirtualHolonRead.FromNative(owner, ProviderType.MongoDBOASIS, Guid.NewGuid(), 1,
            "mongodb://example.test/fixture", "items", DateTimeOffset.UtcNow, native,
            new Dictionary<string, string> { ["title"] = "title", ["name"] = "name" });
        Assert.Equal("\U0001F600", row.PrepareSnapshot(owner).MetaData["title"]);
    }
}
