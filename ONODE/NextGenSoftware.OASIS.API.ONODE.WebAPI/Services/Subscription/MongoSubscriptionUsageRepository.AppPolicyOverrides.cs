using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public sealed class AppPolicyOverrides
{
    public string AppId { get; set; }
    public bool? AccessLogEnabled { get; set; }
    public bool? SealedHistoryEnabled { get; set; }
}

public sealed partial class MongoSubscriptionUsageRepository
{
    /// <summary>Complete policy input, projected from the app accounts; no admin-page cap or credential/billing fields.</summary>
    public async Task<IReadOnlyList<AppPolicyOverrides>> ListAppPolicyOverridesAsync(CancellationToken cancellationToken = default)
    {
        var apps = new List<AppPolicyOverrides>();
        await ReadAsync(async (session, ct) =>
        {
            await foreach (var account in session.StreamAsync(LedgerKinds.AppAccounts, null,
                q => q.OrderBy(row => NextGenSoftware.OASIS.API.Core.Queries.CosmicQueryMetadata.Value<string>(row, LedgerKeys.AppId)), 500, ct))
                apps.Add(new AppPolicyOverrides
                {
                    AppId = account.AppId,
                    AccessLogEnabled = account.Overrides?.AccessLogEnabled,
                    SealedHistoryEnabled = account.Overrides?.SealedHistoryEnabled
                });
            return true;
        }, cancellationToken).ConfigureAwait(false);
        return apps;
    }
}
