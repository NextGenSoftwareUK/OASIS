using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription
{
    public sealed partial class MongoSubscriptionUsageRepository : IUsageSeriesSource
    {
        /// <summary>Daily buckets (period type "day") for the given ledger subjects between two UTC dates inclusive. Read-only.</summary>
        public async Task<List<UsageDay>> GetDailySeriesAsync(IReadOnlyCollection<string> subjects, DateTime from, DateTime to, CancellationToken cancellation)
        {
            if (subjects == null || subjects.Count == 0) return new List<UsageDay>();
            var first = from.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            var last = to.ToString("yyyy-MM-dd", CultureInfo.InvariantCulture);
            // A day counter lives in its month bucket, so the range is the bounded set of months it touches (a series covers at most UsageSeries.MaxDays).
            var months = new List<string>();
            for (var month = new DateTime(from.Year, from.Month, 1); month <= to.Date; month = month.AddMonths(1))
                months.Add(month.ToString("yyyy-MM", CultureInfo.InvariantCulture));
            var subjectIds = subjects.Distinct(StringComparer.Ordinal).ToArray();
            var monthIds = months.ToArray();
            var rows = await ReadAsync((session, ct) => session.FindAsync(LedgerKinds.UsageBuckets, row =>
                subjectIds.Contains(CosmicQueryMetadata.Value<string>(row, LedgerKeys.UserId)) &&
                CosmicQueryMetadata.Value<string>(row, LedgerKeys.PeriodType) == "month" &&
                monthIds.Contains(CosmicQueryMetadata.Value<string>(row, LedgerKeys.Period)), track: false, token: ct), cancellation).ConfigureAwait(false);
            return rows.SelectMany(UsageBucketViews.Expand).Where(b => b.PeriodType == "day" && string.CompareOrdinal(b.Period, first) >= 0 && string.CompareOrdinal(b.Period, last) <= 0)
                .Select(b => new UsageDay { Date = b.Period, Requests = b.Requests, Units = b.SettledUnits, CostUsd = b.SettledCostUsd }).ToList();
        }
    }
}
