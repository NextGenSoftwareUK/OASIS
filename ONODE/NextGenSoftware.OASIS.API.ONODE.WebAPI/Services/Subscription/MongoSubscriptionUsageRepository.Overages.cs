using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Queries;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription.Ledger;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public sealed partial class MongoSubscriptionUsageRepository
{
<<<<<<< ../m3/MongoSubscriptionUsageRepository.Overages.cs.ours
    private IMongoCollection<PaidOverageStatement> OverageStatements => _database.GetCollection<PaidOverageStatement>("subscription_overage_statements");
    private IMongoCollection<PaidOverageAdjustment> OverageAdjustments => _database.GetCollection<PaidOverageAdjustment>("subscription_overage_adjustments");
    private string OverageScope => _stripeLedgerScope;
=======
    private string OverageScope => _scope;
>>>>>>> ../m3/MongoSubscriptionUsageRepository.Overages.cs.theirs
    private static string StatementId(string user,string month,string key) => "ovg_"+Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(user+":"+month+":"+key)));
    private static DateTime MonthStart(string month) => DateTime.SpecifyKind(DateTime.ParseExact(month,"yyyy-MM",CultureInfo.InvariantCulture),DateTimeKind.Utc);

    public Task<PaidOverageStatement> PrepareAsync(string userId,string month,string requestKey,CancellationToken token,bool creditsOnly=false)
    {
        if (userId?.StartsWith("app:", StringComparison.Ordinal) == true)
            return PrepareAppStatementAsync(userId.Substring(4), month, requestKey, creditsOnly, token);
        return PreparePersonalStatementAsync(userId, month, requestKey, creditsOnly, token);
    }

    public Task<IReadOnlyList<PaidOverageAccount>> GetClosedAccountsAsync(DateTime now,CancellationToken token)
    {
        var cutoff=new DateTime(now.Year,now.Month,1,0,0,0,DateTimeKind.Utc);
        long cutoffTicks=LedgerFields.Ticks(cutoff);
        var month=now.ToString("yyyy-MM",CultureInfo.InvariantCulture);
        long monthKey=LedgerKinds.MonthKey(month);
        return ReadAsync<IReadOnlyList<PaidOverageAccount>>(async (session,ct)=>
        {
            // One group per avatar and UTC authorization month of unbilled personal charges.
            var personal=new HashSet<(string Month,string UserId)>();
            await foreach(var x in session.StreamAsync(LedgerKinds.UsageEvents,row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.Status)=="settled" &&
                CosmicQueryMetadata.Value<string>(row,LedgerKeys.PaidOveragePricingVersion)!="" && CosmicQueryMetadata.Value<string>(row,LedgerKeys.BillingStatementId)=="" &&
                CosmicQueryMetadata.Value<long>(row,LedgerKeys.AuthorizedAtUtc)<cutoffTicks && CosmicQueryMetadata.Value<bool>(row,LedgerKeys.PersonalOverageCharge),
                q=>q.OrderBy(row=>CosmicQueryMetadata.Value<long>(row,LedgerKeys.AuthorizedAtUtc)).ThenBy(row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.OperationId)),500,ct))
                personal.Add((x.AuthorizedAtUtc.ToUniversalTime().ToString("yyyy-MM",CultureInfo.InvariantCulture),x.UserId));
            var accounts=personal.OrderBy(x=>x.Month,StringComparer.Ordinal).ThenBy(x=>x.UserId,StringComparer.Ordinal).Take(25)
                .Select(x=>new PaidOverageAccount(x.UserId,x.Month)).ToList();
            var apps=new HashSet<(string Month,string AppId)>();
            await foreach(var x in session.StreamAsync(LedgerKinds.UsageEvents,row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.Status)=="settled" &&
                CosmicQueryMetadata.Value<string>(row,LedgerKeys.PooledAppId)!="" && CosmicQueryMetadata.Value<string>(row,LedgerKeys.AppBillingStatementId)=="" &&
                CosmicQueryMetadata.Value<long>(row,LedgerKeys.AuthorizedAtUtc)<cutoffTicks && CosmicQueryMetadata.Value<bool>(row,LedgerKeys.AppRequestCharge),
                q=>q.OrderBy(row=>CosmicQueryMetadata.Value<long>(row,LedgerKeys.AuthorizedAtUtc)).ThenBy(row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.OperationId)),500,ct))
                apps.Add((x.AuthorizedAtUtc.ToUniversalTime().ToString("yyyy-MM",CultureInfo.InvariantCulture),x.PooledAppId));
            accounts.AddRange(apps.OrderBy(x=>x.Month,StringComparer.Ordinal).ThenBy(x=>x.AppId,StringComparer.Ordinal).Take(25)
                .Select(x=>new PaidOverageAccount(PoolSubject(x.AppId),x.Month)));
            var credits=await session.FindAsync(LedgerKinds.OverageAdjustments,row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.BillingStatementId)=="" &&
                (CosmicQueryMetadata.Value<long>(row,LedgerKeys.MonthKey)<monthKey || CosmicQueryMetadata.Value<bool>(row,LedgerKeys.Credit)),
                q=>q.OrderBy(row=>CosmicQueryMetadata.Value<long>(row,LedgerKeys.MonthKey)).ThenBy(row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.Id)).Take(100),100,track:false,token:ct);
            accounts.AddRange(credits.Select(x=>new PaidOverageAccount(x.UserId,x.Month,x.Month==month)));
            return accounts.Distinct().OrderBy(x=>x.Month,StringComparer.Ordinal).ThenBy(x=>x.UserId,StringComparer.Ordinal).Take(25).ToArray();
        },token);
    }
    public Task<IReadOnlyList<PaidOverageStatement>> GetReadyAsync(DateTime now,CancellationToken token)
    {
        string scope=_scope; long nowTicks=LedgerFields.Ticks(now);
        return ReadAsync<IReadOnlyList<PaidOverageStatement>>(async (session,ct)=>await session.FindAsync(LedgerKinds.OverageStatements,
            row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.Scope)==scope && CosmicQueryMetadata.Value<string>(row,LedgerKeys.State)!="paid" &&
                CosmicQueryMetadata.Value<string>(row,LedgerKeys.State)!="void" && CosmicQueryMetadata.Value<string>(row,LedgerKeys.State)!="uncollectible" &&
                CosmicQueryMetadata.Value<long>(row,LedgerKeys.NextAttemptAtUtc)<=nowTicks && CosmicQueryMetadata.Value<long>(row,LedgerKeys.LeaseUntilUtc)<=nowTicks,
            q=>q.OrderBy(row=>CosmicQueryMetadata.Value<long>(row,LedgerKeys.NextAttemptAtUtc)).ThenBy(row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.Id)).Take(25),
            25,track:false,token:ct),token);
    }
    public Task<IReadOnlyList<PaidOverageStatement>> GetStatementsAsync(string userId,int limit,CancellationToken token)
    {
        string scope=_scope; int take=Math.Clamp(limit,1,500);
        return ReadAsync<IReadOnlyList<PaidOverageStatement>>(async (session,ct)=>
            userId==null
                ? await session.FindAsync(LedgerKinds.OverageStatements,row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.Scope)==scope,
                    q=>q.OrderByDescending(row=>CosmicQueryMetadata.Value<long>(row,LedgerKeys.CreatedAtUtc)).ThenByDescending(row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.Id)).Take(take),take,track:false,token:ct)
                : await session.FindAsync(LedgerKinds.OverageStatements,row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.Scope)==scope && CosmicQueryMetadata.Value<string>(row,LedgerKeys.UserId)==userId,
                    q=>q.OrderByDescending(row=>CosmicQueryMetadata.Value<long>(row,LedgerKeys.CreatedAtUtc)).ThenByDescending(row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.Id)).Take(take),take,track:false,token:ct),token);
    }
    public async Task<PaidOverageStatement> GetStatementAsync(string id,CancellationToken token)
    {
        var statement=await ReadAsync((session,ct)=>session.GetAsync(LedgerKinds.OverageStatements,id,ct),token);
        if(statement!=null)RequireStoredStatementBinding(statement);
        return statement;
    }

    private void RequireStoredStatementBinding(PaidOverageStatement statement)
    {
        if(statement.Scope!=OverageScope)
            throw new SubscriptionUsageConflictException("OVERAGE_STATEMENT_SCOPE_MISMATCH: Statement does not belong to this storage scope.");
        PaidOverageStatementBinding.RequirePayer(statement);
    }
    public async Task<PaidOverageStatement> GetStatementForSubscriberAsync(string userId,string id,CancellationToken token)
    {
        if(!Guid.TryParseExact(userId,"D",out var avatar) || avatar==Guid.Empty)
            throw new UnauthorizedAccessException("An authenticated subscriber is required.");
        if(id==null || id.Length!=68 || !id.StartsWith("ovg_",StringComparison.Ordinal) ||
            !id.Substring(4).All(c=>c is >= '0' and <= '9' or >= 'a' and <= 'f'))
            throw new ArgumentException("A valid personal overage statement identity is required.");
        var statement=await ReadAsync((session,ct)=>session.GetAsync(LedgerKinds.OverageStatements,id,ct),token);
        return statement!=null && statement.UserId==userId && statement.Scope==OverageScope && statement.AppId==null && statement.PayerAvatarId==null
            ? statement : throw new KeyNotFoundException("The subscriber billing statement was not found.");
    }

    public Task<PaidOverageStatement> ClaimAsync(string id,string owner,DateTime now,CancellationToken token) =>
        TransactAsync(async(session,ct)=>
        {
            var statement=await session.GetAsync(LedgerKinds.OverageStatements,id,ct);
            if(statement==null)return null;
            // Validate before any lease write or gateway call, in the same unit of work as the claim.
            RequireStoredStatementBinding(statement);
            bool eligible=statement.State!="paid" && statement.State!="void" && statement.State!="uncollectible" &&
                (statement.LeaseUntilUtc==null || statement.LeaseUntilUtc<=now);
            if(!eligible)return null;
            statement.LeaseOwner=owner;statement.LeaseUntilUtc=now.AddMinutes(10);statement.UpdatedAtUtc=now;statement.Attempts=checked(statement.Attempts+1);
            session.Replace(LedgerKinds.OverageStatements,statement);
            return statement;
        },token);
    public Task AttachInvoiceAsync(string id,string owner,string invoiceId,CancellationToken token) =>
        TransactAsync(async(session,ct)=>
        {
            var statement=await session.GetAsync(LedgerKinds.OverageStatements,id,ct);
            if(statement==null || statement.Scope!=OverageScope || statement.LeaseOwner!=owner ||
                (statement.StripeInvoiceId!=null && statement.StripeInvoiceId!=invoiceId))
                throw new SubscriptionUsageConflictException("The billing lease was lost or another invoice owns this statement.");
            statement.StripeInvoiceId=invoiceId;
            session.Replace(LedgerKinds.OverageStatements,statement);
            return true;
        },token);
    public Task RecordInvoiceAsync(string id,string owner,PaidOverageInvoiceResult invoice,string eventId,string fingerprint,CancellationToken token) =>
        TransactAsync(async(session,ct)=>
        {
            var statement=await session.GetAsync(LedgerKinds.OverageStatements,id,ct) ?? throw new KeyNotFoundException("Overage statement not found.");
            RequireStoredStatementBinding(statement);
            bool appScope = statement.AppId != null;
            if(statement.State=="paid" && invoice.Status!="paid")return true;
            if(owner!=null && statement.LeaseOwner!=owner && !(statement.State=="paid" && statement.StripeInvoiceId==invoice.InvoiceId && invoice.Status=="paid"))throw new SubscriptionUsageConflictException("The billing collection lease was lost.");
            if(invoice.Subtotal!=statement.AmountMinorUsd || (statement.StripeInvoiceId!=null && statement.StripeInvoiceId!=invoice.InvoiceId) ||
                invoice.Status is not ("paid" or "open" or "uncollectible" or "void"))throw new SubscriptionUsageConflictException("Canonical USD invoice differs from its immutable statement.");
            if(eventId!=null)
            {
                var prior=await session.GetAsync(LedgerKinds.BillingAudit,"overage-stripe:"+eventId,ct);
                if(prior!=null)
                {
                    if(prior.Text("SourceFingerprint")!=fingerprint)throw new SubscriptionUsageConflictException("Stripe event id was reused with another payload.");
                    return true;
                }
            }
            statement.StripeInvoiceId=invoice.InvoiceId;statement.State=invoice.Status;statement.HostedInvoiceUrl=invoice.HostedInvoiceUrl;
            statement.PaymentFailed=invoice.Status is "open" or "uncollectible" && invoice.Attempted;
            statement.LeaseOwner=null;statement.LeaseUntilUtc=null;statement.LastError=null;
            statement.UpdatedAtUtc=_time.GetUtcNow().UtcDateTime;statement.NextAttemptAtUtc=statement.UpdatedAtUtc.AddMinutes(5);
            session.Replace(LedgerKinds.OverageStatements,statement);
            string statementUser=statement.UserId;
            var blocked=statement.PaymentFailed || await session.AnyAsync(LedgerKinds.OverageStatements,row=>CosmicQueryMetadata.Value<string>(row,LedgerKeys.UserId)==statementUser &&
                CosmicQueryMetadata.Value<string>(row,LedgerKeys.Id)!=id && CosmicQueryMetadata.Value<bool>(row,LedgerKeys.PaymentFailed) &&
                CosmicQueryMetadata.Value<string>(row,LedgerKeys.State)!="paid",ct);
            if (appScope)
            {
                var app = await session.GetAsync(LedgerKinds.AppAccounts, statement.AppId, ct)
                    ?? throw new SubscriptionUsageConflictException("APP_STATEMENT_BINDING_REQUIRED: The app billing account is unavailable.");
                app.AppOveragePaymentBlocked = blocked;
                app.AuthorizationVersion = checked(app.AuthorizationVersion + 1);
                session.Replace(LedgerKinds.AppAccounts, app);
            }
            else
            {
                var subscriber = await session.GetAsync(LedgerKinds.Subscriptions, statement.UserId, ct);
                if (subscriber != null)
                {
                    subscriber.OveragePaymentBlocked = blocked;
                    subscriber.AuthorizationVersion = checked(subscriber.AuthorizationVersion + 1);
                    session.Replace(LedgerKinds.Subscriptions, subscriber);
                }
            }
            if(invoice.Status=="paid" && invoice.InvoiceId!=null)
                await InsertInvoiceAsync(session,new OrderRecord {UserId=appScope ? statement.PayerAvatarId : statement.UserId,StripeInvoiceId=invoice.InvoiceId,Amount=invoice.AmountPaid/100m,
                    BilledAmount=invoice.Subtotal/100m,Currency="USD",Description="OASIS USD paid overages "+statement.Month+(appScope ? " app "+statement.AppId : ""),Status="paid",CreatedAt=_time.GetUtcNow().UtcDateTime},ct);
            if(eventId!=null)
                session.Insert(LedgerKinds.BillingAudit,Evidence("overage-stripe:"+eventId,"overage-stripe-event",statement.UserId,statement.UpdatedAtUtc,
                    JsonSerializer.Serialize(invoice),("SourceFingerprint",fingerprint)));
            return true;
        },token);
    public Task RetryAsync(string id,string owner,string error,CancellationToken token)
    {
        var now=_time.GetUtcNow().UtcDateTime;
        return TransactAsync(async(session,ct)=>
        {
            var statement=await session.GetAsync(LedgerKinds.OverageStatements,id,ct);
            // The lease owner must still hold the statement; otherwise nothing is rescheduled (as before: no match, no change).
            if(statement==null || statement.Scope!=OverageScope || statement.LeaseOwner!=owner)return false;
            statement.LeaseOwner=null;statement.LeaseUntilUtc=null;statement.State="retry";statement.LastError=error;
            statement.NextAttemptAtUtc=now.AddMinutes(5);statement.UpdatedAtUtc=now;
            session.Replace(LedgerKinds.OverageStatements,statement);
            return true;
        },token);
    }
}
