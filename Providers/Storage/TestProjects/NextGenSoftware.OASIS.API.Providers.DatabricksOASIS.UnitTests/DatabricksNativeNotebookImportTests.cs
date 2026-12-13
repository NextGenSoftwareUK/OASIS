using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Objects.NativeData;

namespace NextGenSoftware.OASIS.API.Providers.DatabricksOASIS.UnitTests;

[TestClass]
public sealed class DatabricksNativeNotebookImportTests
{
    [TestMethod]
    public async Task ImportsOrderedPythonAndSqlSourceNotebookCells()
    {
        const string source = "databricks-notebook-cells";
        var reader = new DatabricksNativeNotebookReader();
        var settings = new NativeConnection
        {
            ["notebookId"] = "notebook-gallery",
            ["language"] = "python",
            ["sourceBase64"] = Fixture("OASIS_DATABRICKS_PYTHON_NOTEBOOK")
        };

        var available = await reader.ListNativeDataSourcesAsync(settings);
        Assert.IsFalse(available.IsError, available.Message);
        Assert.AreEqual(source, available.Result.Single().Name);
        var first = await reader.ReadNativeRecordsAsync(source, null, 3, settings);
        Assert.IsFalse(first.IsError, first.Message);
        Assert.AreEqual("0", first.Result.Records[0].NativeKey);
        Assert.AreEqual("md", first.Result.Records[0].Fields["DatabricksCellMagic"]);
        Assert.AreEqual("source", first.Result.Records[2].Fields["DatabricksCellKind"]);
        StringAssert.StartsWith((string)first.Result.Records[2].Fields["DatabricksCellSource"], "import numpy as np");
        Assert.IsNotNull(first.Result.ContinuationToken);
        var rest = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 100, settings);
        Assert.IsFalse(rest.IsError, rest.Message);
        Assert.AreEqual(26, rest.Result.Records.Count);
        Assert.IsNull(rest.Result.ContinuationToken);

        var mapped = await reader.QueryNativeRecordsAsync(source, "DatabricksCellMagic", "debug",
            ["DatabricksCellOrder", "DatabricksNotebookLanguage"], 2, settings);
        Assert.IsFalse(mapped.IsError, mapped.Message);
        var debug = mapped.Result.Single();
        Assert.AreEqual("22", debug.NativeKey);
        Assert.AreEqual(22L, debug.Fields["DatabricksCellOrder"]);
        Assert.AreEqual("python", debug.Fields["DatabricksNotebookLanguage"]);
        Assert.AreEqual(2, debug.Fields.Count);

        settings["language"] = "sql";
        settings["sourceBase64"] = Fixture("OASIS_DATABRICKS_SQL_NOTEBOOK");
        var foreign = await reader.ReadNativeRecordsAsync(source, first.Result.ContinuationToken, 1, settings);
        Assert.IsTrue(foreign.IsError, "The Python cursor must reject a different notebook.");
        settings["notebookId"] = "delta-lake-demo";
        var sql = await reader.ReadNativeRecordsAsync(source, null, 100, settings);
        Assert.IsFalse(sql.IsError, sql.Message);
        Assert.AreEqual(12, sql.Result.Records.Count);
        Assert.AreEqual("sql", sql.Result.Records[0].Fields["DatabricksNotebookLanguage"]);
        StringAssert.StartsWith((string)sql.Result.Records[0].Fields["DatabricksCellSource"],
            "CREATE TABLE IF NOT EXISTS databricks_components");
    }

    private static string Fixture(string name)
    {
        var path = Environment.GetEnvironmentVariable(name);
        Assert.IsFalse(string.IsNullOrWhiteSpace(path), $"Set {name} to the pinned Databricks SOURCE notebook.");
        return Convert.ToBase64String(File.ReadAllBytes(path!));
    }
}
