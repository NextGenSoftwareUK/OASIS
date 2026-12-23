using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests;

public class AdvancedAnalyticsEngineTests
{
    private static AdvancedAnalyticsEngine NewEngine() => new(new ProviderManager(null));

    private static AnalyticsDataPoint Point(ProviderType type, DateTime at, bool ok = true, double ms = 100, double cost = 1) => new()
    {
        Timestamp = at, ProviderType = type, Success = ok, ResponseTimeMs = ms, ThroughputMbps = 10, Cost = cost, Region = "eu", UserId = "u", Operation = "load"
    };

    [Fact]
    public void Constructor_RejectsNullProviderManager() =>
        Assert.Throws<ArgumentNullException>(() => new AdvancedAnalyticsEngine(null));

    [Fact]
    public async Task Report_AggregatesRecordedPointsForOneProvider()
    {
        var engine = NewEngine();
        var now = DateTime.UtcNow;
        engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, Point(ProviderType.MongoDBOASIS, now.AddMinutes(-30), true, 100, 1));
        engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, Point(ProviderType.MongoDBOASIS, now.AddMinutes(-20), false, 300, 3));
        engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, Point(ProviderType.MongoDBOASIS, now.AddMinutes(-10), true, 200, 2));

        var report = await engine.GetAnalyticsReportAsync(ProviderType.MongoDBOASIS, TimeRange.Last24Hours);

        var analytics = Assert.Single(report.ProviderAnalytics);
        Assert.Equal(3, analytics.TotalRequests);
        Assert.Equal(2, analytics.SuccessfulRequests);
        Assert.Equal(1, analytics.FailedRequests);
        Assert.Equal(200, analytics.AverageResponseTime);
        Assert.Equal(100, analytics.MinResponseTime);
        Assert.Equal(300, analytics.MaxResponseTime);
        Assert.Equal(6, analytics.TotalCost);
        Assert.Equal(2, analytics.AverageCost);
        Assert.Equal(1 / 3d, analytics.ErrorRate, 6);
    }

    [Fact]
    public async Task Report_ExcludesPointsOutsideTheTimeRange()
    {
        var engine = NewEngine();
        engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, Point(ProviderType.MongoDBOASIS, DateTime.UtcNow.AddDays(-3)));

        var report = await engine.GetAnalyticsReportAsync(ProviderType.MongoDBOASIS, TimeRange.Last24Hours);
        Assert.Empty(report.ProviderAnalytics);

        var wider = await engine.GetAnalyticsReportAsync(ProviderType.MongoDBOASIS, TimeRange.Last7Days);
        Assert.Single(wider.ProviderAnalytics);
    }

    [Fact]
    public async Task Report_ForProviderWithoutData_IsEmpty()
    {
        var report = await NewEngine().GetAnalyticsReportAsync(ProviderType.SQLLiteDBOASIS);
        Assert.Empty(report.ProviderAnalytics);
        Assert.Equal(ProviderType.SQLLiteDBOASIS, report.ProviderType);
    }

    [Fact]
    public async Task Predictive_WithFewerThanTenPoints_ReportsInsufficientData()
    {
        var engine = NewEngine();
        engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, Point(ProviderType.MongoDBOASIS, DateTime.UtcNow.AddMinutes(-5)));

        var result = await engine.GetPredictiveAnalyticsAsync(ProviderType.MongoDBOASIS, 3);

        Assert.Equal(0.1, result.Confidence);
        Assert.Equal(3, result.ForecastDays);
        Assert.Contains("Insufficient", result.Message);
    }

    [Fact]
    public async Task Predictive_WithEnoughPoints_ProducesForecast()
    {
        var engine = NewEngine();
        var now = DateTime.UtcNow;
        for (var i = 0; i < 20; i++)
            engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, Point(ProviderType.MongoDBOASIS, now.AddHours(-20 + i), i % 7 != 0, 100 + i, 1 + i * 0.1));

        var result = await engine.GetPredictiveAnalyticsAsync(ProviderType.MongoDBOASIS, 5);

        Assert.Equal(5, result.ForecastDays);
        Assert.NotEqual(0.1, result.Confidence);
        Assert.Null(result.Message);
    }

    [Fact]
    public async Task RecordAnalyticsData_KeepsOnlyTheMostRecentPoints()
    {
        var engine = NewEngine();
        var now = DateTime.UtcNow;
        for (var i = 0; i < AdvancedAnalyticsEngine.MaximumPointsPerProvider + 5; i++)
            engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, Point(ProviderType.MongoDBOASIS, now.AddSeconds(-AdvancedAnalyticsEngine.MaximumPointsPerProvider - 5 + i)));

        var report = await engine.GetAnalyticsReportAsync(ProviderType.MongoDBOASIS, TimeRange.Last24Hours);

        Assert.Equal(AdvancedAnalyticsEngine.MaximumPointsPerProvider, Assert.Single(report.ProviderAnalytics).TotalRequests);
    }

    [Fact]
    public async Task SecurityRecommendations_ListsTheStandardAdvice()
    {
        var result = await NewEngine().GetSecurityRecommendationsAsync();
        var list = Assert.IsType<List<string>>(result["security_recommendations"]);
        Assert.Equal(5, list.Count);
    }

    [Fact]
    public async Task CostAndPerformanceRecommendations_AreEmptyWithoutEnoughData()
    {
        var engine = NewEngine();
        engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, Point(ProviderType.MongoDBOASIS, DateTime.UtcNow.AddMinutes(-1)));

        Assert.Empty(await engine.GetCostOptimizationRecommendationsAsync());
        Assert.Empty(await engine.GetPerformanceOptimizationRecommendationsAsync());
    }

    [Fact]
    public async Task PerformanceRecommendations_FlagSlowFailingProvider()
    {
        var engine = NewEngine();
        var now = DateTime.UtcNow;
        for (var i = 0; i < 8; i++)
            engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, Point(ProviderType.MongoDBOASIS, now.AddMinutes(-60 + i), i % 2 == 0, 2000, 1));

        var recommendations = await engine.GetPerformanceOptimizationRecommendationsAsync();

        var recommendation = Assert.Single(recommendations);
        Assert.Equal(ProviderType.MongoDBOASIS, recommendation.ProviderType);
        Assert.Equal(2000, recommendation.CurrentPerformance);
        Assert.Equal(0.5, recommendation.ErrorRate);
    }

    [Fact]
    public async Task CostRecommendations_FlagRisingCostsWithHighPriority()
    {
        var engine = NewEngine();
        var now = DateTime.UtcNow;
        for (var i = 0; i < 10; i++)
            engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, Point(ProviderType.MongoDBOASIS, now.AddMinutes(-100 + i), true, 100, i < 5 ? 1 : 2));

        var recommendation = Assert.Single(await engine.GetCostOptimizationRecommendationsAsync());

        Assert.Equal(ProviderType.MongoDBOASIS, recommendation.ProviderType);
        Assert.Equal(Priority.High, recommendation.Priority);
        Assert.Equal(1, recommendation.CostTrend, 6);
    }
}
