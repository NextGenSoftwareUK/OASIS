using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.Contracts.IntegrationTests;

[TestClass]
public class ResultOverHttpIntegrationTests
{
    [TestMethod, TestCategory("Integration")]
    public async Task A_result_round_trips_between_serializers_without_leaking_the_exception()
    {
        var outcome = await ResultOverHttp.RunAsync();
        foreach (var result in new[] { outcome.FromSystemText, outcome.FromNewtonsoft })
        {
            Assert.IsTrue(result.IsError);
            Assert.AreEqual("E42", result.ErrorCode);
            Assert.AreEqual("failed", result.Message);
            Assert.AreEqual("value", result.Result);
            Assert.AreEqual(3, result.SavedCount);
            Assert.IsNull(result.Exception);
        }
        Assert.IsFalse(outcome.Wire.Contains("server-only detail"));
    }
}
