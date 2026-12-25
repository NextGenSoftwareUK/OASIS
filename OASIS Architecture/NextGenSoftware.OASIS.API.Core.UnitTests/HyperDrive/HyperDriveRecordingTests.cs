using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Managers.OASISHyperDrive;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests.HyperDrive;

/// <summary>
/// Recording every storage operation must give the same analytics and provider scores as holding every point in a list
/// (what the engines did before), from many threads at once, at a cost that does not grow with what has been recorded.
/// </summary>
public class HyperDriveRecordingTests
{
    private static readonly ProviderType[] Providers = { ProviderType.MongoDBOASIS, ProviderType.Neo4jOASIS, ProviderType.EthereumOASIS };

    private sealed record Sample(ProviderType Provider, PerformanceDataPoint Point);

    // Ages sit well away from the 5 minute, 24 hour and 7 day window edges.
    private static List<Sample> Samples(int count)
    {
        var random = new Random(17);
        var now = DateTime.UtcNow;
        double[] ages = { 1, 3, 30, 600, 1000, 2000, 8000, 9500 };
        return Enumerable.Range(0, count).Select(_ => new Sample(Providers[random.Next(Providers.Length)], new PerformanceDataPoint
        {
            Operation = "SaveHolon",
            Success = random.Next(10) > 1,
            Duration = TimeSpan.FromMilliseconds(random.Next(1, 7000)),
            Timestamp = now.AddMinutes(-ages[random.Next(ages.Length)])
        })).ToList();
    }

    private static async Task<Dictionary<ProviderType, double>> Scores(AIOptimizationEngine engine) =>
        (await engine.GetProviderRecommendationsAsync(new StorageOperationRequest { Operation = "SaveHolon" }, Providers.ToList()))
        .ToDictionary(r => r.ProviderType, r => r.Score);

    [Fact]
    public async Task TrainedScoresMatchAPlainListOfTheSameSevenDays()
    {
        var samples = Samples(5000);
        var engine = new AIOptimizationEngine();
        Parallel.ForEach(samples, s => Assert.False(engine.RecordPerformanceData(s.Provider, s.Point).IsError));
        Assert.False((await engine.TrainAsync()).IsError);
        var actual = await Scores(engine);

        // The reference: the same formulas over a list of every point.
        var reference = new AIOptimizationEngine();
        var expected = new Dictionary<ProviderType, double>();
        var now = DateTime.UtcNow;
        foreach (var provider in Providers)
        {
            var mine = samples.Where(s => s.Provider == provider).Select(s => s.Point).ToList();
            var day = mine.Where(p => p.Timestamp > now.AddHours(-24)).ToList();
            var week = mine.Where(p => p.Timestamp >= now.AddDays(-7)).ToList();
            double historical = (Math.Max(0, 1.0 - day.Average(p => (long)p.Duration.TotalMilliseconds) / 5000.0) +
                day.Count(p => p.Success) / (double)day.Count) / 2.0;
            double trained = (week.Count(p => p.Success) / (double)week.Count +
                (1.0 - Math.Min(1.0, week.Average(p => (long)p.Duration.TotalMilliseconds) / 5000.0))) / 2.0;
            double load = Math.Max(0, 1.0 - mine.Count(p => p.Timestamp > now.AddMinutes(-5)) / 100.0);

            // A fresh engine gives the parts of the score that do not depend on history.
            double empty = (await Scores(reference))[provider];
            double fixedParts = empty - 0.5 * 0.4 - 1.0 * 0.2;
            expected[provider] = Math.Clamp(historical * 0.4 + load * 0.2 + fixedParts + (trained - 0.5), 0, 1);
        }

        foreach (var provider in Providers)
            Assert.Equal(expected[provider], actual[provider], 9);
    }

    [Fact]
    public async Task ConcurrentRecordingLosesNothing()
    {
        var engine = new AIOptimizationEngine();
        var now = DateTime.UtcNow.AddMinutes(-1);
        Parallel.For(0, 20000, i => engine.RecordPerformanceData(ProviderType.MongoDBOASIS,
            new PerformanceDataPoint { Success = i % 4 != 0, Duration = TimeSpan.FromMilliseconds(5000), Timestamp = now }));
        await engine.TrainAsync();

        // 75% success and a 5 second average train to 0.375; with no lost update the trained score is exactly that.
        var fresh = (await Scores(new AIOptimizationEngine()))[ProviderType.MongoDBOASIS];
        double historical = 0.375, load = 0;
        double expected = historical * 0.4 + load * 0.2 + (fresh - 0.4) + (0.375 - 0.5);
        Assert.Equal(Math.Clamp(expected, 0, 1), (await Scores(engine))[ProviderType.MongoDBOASIS], 9);
    }

    [Fact]
    public async Task AnalyticsKeepExactlyTheNewestPointsOfEachProvider()
    {
        var engine = new AdvancedAnalyticsEngine(new ProviderManager(null));
        var now = DateTime.UtcNow;
        int extra = 500;
        for (int i = 0; i < AdvancedAnalyticsEngine.MaxDataPointsPerProvider + extra; i++)
            engine.RecordAnalyticsData(ProviderType.MongoDBOASIS, new AnalyticsDataPoint { Timestamp = now, ResponseTimeMs = i, Success = true });

        var report = await engine.GetAnalyticsReportAsync(ProviderType.MongoDBOASIS, TimeRange.Last24Hours);
        var analytics = Assert.Single(report.ProviderAnalytics);
        Assert.Equal(AdvancedAnalyticsEngine.MaxDataPointsPerProvider, analytics.TotalRequests);
        Assert.Equal(extra, analytics.MinResponseTime);

        Parallel.For(0, 50000, i => engine.RecordAnalyticsData(ProviderType.MongoDBOASIS,
            new AnalyticsDataPoint { Timestamp = now, ResponseTimeMs = 1, Success = true }));
        report = await engine.GetAnalyticsReportAsync(ProviderType.MongoDBOASIS, TimeRange.Last24Hours);
        Assert.Equal(AdvancedAnalyticsEngine.MaxDataPointsPerProvider, Assert.Single(report.ProviderAnalytics).TotalRequests);
    }

    [Fact]
    public async Task ATimeInTheFutureCountsAsNowAndHidesNothing()
    {
        static PerformanceDataPoint Point(DateTime at, bool success) =>
            new() { Success = success, Duration = TimeSpan.FromMilliseconds(100), Timestamp = at };

        var withFuture = new AIOptimizationEngine();
        var allNow = new AIOptimizationEngine();
        var now = DateTime.UtcNow;
        for (int i = 0; i < 20; i++)
        {
            withFuture.RecordPerformanceData(ProviderType.MongoDBOASIS, Point(DateTime.MaxValue, false));
            allNow.RecordPerformanceData(ProviderType.MongoDBOASIS, Point(now, false));
        }
        for (int i = 0; i < 20; i++)
        {
            withFuture.RecordPerformanceData(ProviderType.MongoDBOASIS, Point(DateTime.UtcNow, true));
            allNow.RecordPerformanceData(ProviderType.MongoDBOASIS, Point(now, true));
        }
        await withFuture.TrainAsync();
        await allNow.TrainAsync();

        Assert.Equal((await Scores(allNow))[ProviderType.MongoDBOASIS], (await Scores(withFuture))[ProviderType.MongoDBOASIS], 9);
    }

    [Fact]
    public void RecordingCostDoesNotGrowWithHistory()
    {
        var optimisation = new AIOptimizationEngine();
        var analytics = new AdvancedAnalyticsEngine(new ProviderManager(null));
        var point = new PerformanceDataPoint { Success = true, Duration = TimeSpan.FromMilliseconds(5), Timestamp = DateTime.UtcNow };
        var analyticsPoint = new AnalyticsDataPoint { Success = true, Timestamp = DateTime.UtcNow };

        long Allocated(int records)
        {
            long before = GC.GetAllocatedBytesForCurrentThread();
            for (int i = 0; i < records; i++)
            {
                optimisation.RecordPerformanceData(ProviderType.MongoDBOASIS, point);
                analytics.RecordAnalyticsData(ProviderType.MongoDBOASIS, analyticsPoint);
            }
            return (GC.GetAllocatedBytesForCurrentThread() - before) / records;
        }

        Allocated(100);
        long early = Allocated(5000);
        Allocated(200000);
        long late = Allocated(5000);

        // Copying the history on each record allocated tens of kilobytes here.
        Assert.True(late < early + 200, $"{early} bytes per record at first, {late} after 200,000");
        Assert.True(late < 1000, $"{late} bytes per record");
    }
}
