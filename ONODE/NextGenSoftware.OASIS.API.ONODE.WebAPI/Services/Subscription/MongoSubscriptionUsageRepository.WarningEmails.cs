using System;
using System.Globalization;
using System.Security.Cryptography;
using System.Text;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public sealed record UsageWarningDelivery(string Subject, string Month, int Threshold,
    UsageWarningEmail Email, Guid? ProviderAcknowledgement);

public sealed partial class MongoSubscriptionUsageRepository
{
    private const string WarningEmailKind = "usage-warning-email-v1";

    /// <summary>Persist one immutable warning payload per subject, UTC month and threshold.</summary>
    public async Task<UsageWarningDelivery> PrepareWarningEmailAsync(string subject, string month, int threshold,
        string from, string to, string title, string html, CancellationToken cancellationToken = default)
    {
        if (string.IsNullOrWhiteSpace(subject) || subject.Length > 256 ||
            !DateTime.TryParseExact(month, "yyyy-MM", CultureInfo.InvariantCulture, DateTimeStyles.None, out _) ||
            threshold < 1 || threshold > 100 || string.IsNullOrWhiteSpace(from) || string.IsNullOrWhiteSpace(to) ||
            string.IsNullOrWhiteSpace(title) || string.IsNullOrWhiteSpace(html) || html.Length > 65536 ||
            from.Length > 512 || to.Length > 512 || title.Length > 512)
            throw new ArgumentException("A bounded warning subject, UTC month, threshold and complete email payload are required.");
        var identity = SHA256.HashData(Encoding.UTF8.GetBytes(_scope + "\n" + subject + "\n" + month + "\n" + threshold.ToString(CultureInfo.InvariantCulture)));
        var eventId = new Guid(identity.AsSpan(0, 16));
        var now = _time.GetUtcNow().UtcDateTime;
        now = new DateTime(now.Ticks - now.Ticks % TimeSpan.TicksPerMillisecond, DateTimeKind.Utc);
        var result = await TransactAsync(async (session, ct) =>
        {
            // First preparation wins; every later call returns the stored payload unchanged.
            var stored = await session.GetAsync(LedgerKinds.NotificationSettings, "warning:" + eventId.ToString("D"), ct);
            if (stored == null)
                stored = session.Insert(LedgerKinds.NotificationSettings, LedgerDocument.Create("warning:" + eventId.ToString("D"), WarningEmailKind,
                    ("kind", WarningEmailKind), ("subject", subject), ("month", month), ("threshold", threshold),
                    ("eventId", eventId.ToString("D")), ("preparedAtUtc", now), ("from", from), ("to", to), ("title", title), ("html", html),
                    ("providerAcknowledgement", null)));
            return ReadWarningDelivery(stored);
        }, cancellationToken);
        if (result.Subject != subject || result.Month != month || result.Threshold != threshold)
            throw new SubscriptionUsageConflictException("The warning event identity belongs to another warning.");
        return result;
    }

    /// <summary>Persist only a nonempty provider acceptance ID; repeated identical acknowledgement is idempotent.</summary>
    public Task AcknowledgeWarningEmailAsync(Guid eventId, Guid providerAcknowledgement,
        CancellationToken cancellationToken = default)
    {
        if (eventId == Guid.Empty || providerAcknowledgement == Guid.Empty)
            throw new ArgumentException("Warning event and provider acknowledgement IDs are required.");
        var acknowledgement = providerAcknowledgement.ToString("D");
        return TransactAsync(async (session, ct) =>
        {
            var stored = await session.GetAsync(LedgerKinds.NotificationSettings, "warning:" + eventId.ToString("D"), ct);
            if (stored == null || stored.Text("kind") != WarningEmailKind ||
                (stored.Has("providerAcknowledgement") && stored.Text("providerAcknowledgement") != acknowledgement))
                throw new SubscriptionUsageConflictException("The warning event is missing or already has a different provider acknowledgement.");
            if (!stored.Has("providerAcknowledgement"))
            {
                stored.Set("providerAcknowledgement", acknowledgement);
                session.Replace(LedgerKinds.NotificationSettings, stored);
            }
            return true;
        }, cancellationToken);
    }

    public Task<UsageWarningDelivery> GetWarningEmailAsync(Guid eventId, CancellationToken cancellationToken = default)
    {
        if (eventId == Guid.Empty) throw new ArgumentException("A warning event ID is required.");
        return ReadAsync(async (session, ct) =>
        {
            var stored = await session.GetAsync(LedgerKinds.NotificationSettings, "warning:" + eventId.ToString("D"), ct);
            return stored == null || stored.Text("kind") != WarningEmailKind ? null : ReadWarningDelivery(stored);
        }, cancellationToken);
    }

    private static UsageWarningDelivery ReadWarningDelivery(LedgerDocument stored)
    {
        if (stored == null || stored.Text("kind") != WarningEmailKind)
            throw new SubscriptionUsageConflictException("The persisted warning event has an invalid type.");
        return new UsageWarningDelivery(stored.Text("subject"), stored.Text("month"), stored.Int("threshold"),
            new UsageWarningEmail(Guid.ParseExact(stored.Text("eventId"), "D"), stored.Time("preparedAtUtc").Value,
                stored.Text("from"), stored.Text("to"), stored.Text("title"), stored.Text("html")),
            stored.Has("providerAcknowledgement") ? Guid.ParseExact(stored.Text("providerAcknowledgement"), "D") : null);
    }
}
