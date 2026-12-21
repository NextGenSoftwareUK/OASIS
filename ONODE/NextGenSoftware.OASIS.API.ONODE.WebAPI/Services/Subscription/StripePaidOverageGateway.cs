using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading;
using System.Threading.Tasks;
using Microsoft.Extensions.Configuration;
using Stripe;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;

public interface IPaidOverageGateway
{
    Task<PaidOverageInvoiceResult> CollectAsync(PaidOverageStatement statement,Func<string,Task> attachInvoice,CancellationToken token,bool retryPayment=false);
    Task VerifyPaymentReadyAsync(SubscriptionRecord subscriber,CancellationToken token);
    Task<PaidOverageInvoiceResult> GetAsync(PaidOverageStatement statement,string invoiceId,CancellationToken token);
}
public sealed class StripePaidOverageGateway(IConfiguration configuration) : IPaidOverageGateway
{
    public const string CostBasis="overage_charge_usd_v1";
    private StripeClient Client() => new(SubscriptionStripeConfiguration.SecretKey(configuration));
    private static RequestOptions Options(string id,string action) => new(){IdempotencyKey=id+":"+action};
    public async Task VerifyPaymentReadyAsync(SubscriptionRecord subscriber,CancellationToken token)
    {
        var client=Client();
        var canonical=await new Stripe.SubscriptionService(client).GetAsync(subscriber.StripeSubscriptionId,cancellationToken:token);
        if(canonical.CustomerId!=subscriber.StripeCustomerId || canonical.Status is not ("active" or "trialing") ||
            canonical.Metadata?.GetValueOrDefault("avatar_id") is string owner && !string.IsNullOrEmpty(owner) && owner!=subscriber.UserId)
            throw new InvalidOperationException("The paid Stripe subscription must be active and belong to this avatar.");
        string method=canonical.DefaultPaymentMethodId;
        if(string.IsNullOrWhiteSpace(method))method=(await new CustomerService(client).GetAsync(subscriber.StripeCustomerId,cancellationToken:token)).InvoiceSettings?.DefaultPaymentMethodId;
        if(string.IsNullOrWhiteSpace(method))throw new InvalidOperationException("Add a default payment method in Manage billing before enabling overages.");
    }
    public async Task<PaidOverageInvoiceResult> CollectAsync(PaidOverageStatement statement,Func<string,Task> attachInvoice,CancellationToken token,bool retryPayment=false)
    {
        var identity = IdentityMetadata(statement);
        if(statement.AmountMinorUsd==0)return new(null,"paid",null,0,0,false);
        var client=Client();var invoices=new InvoiceService(client);Invoice invoice=null;
        if(statement.StripeInvoiceId!=null)invoice=await invoices.GetAsync(statement.StripeInvoiceId,cancellationToken:token);
        else
        {
            // Recover by immutable metadata even after Stripe's 24-hour idempotency cache expires.
            await foreach(var candidate in invoices.ListAutoPagingAsync(new InvoiceListOptions{Customer=statement.StripeCustomerId,Limit=100},cancellationToken:token))
                if(candidate.Metadata?.GetValueOrDefault("oasis_overage_statement_id")==statement.Id && candidate.Metadata?.GetValueOrDefault("oasis_ledger_scope")==statement.Scope)
                {
                    if(invoice!=null)throw new InvalidOperationException("Multiple Stripe invoices reference this immutable overage statement; reconcile them before collection.");
                    invoice=candidate;
                }
            if(invoice==null)
            {
                string method=await ResolvePayerMethodAsync(client,statement,token);
                if(statement.AmountMinorUsd>0 && string.IsNullOrWhiteSpace(method))throw new InvalidOperationException("A default Stripe payment method is required to collect the agreed USD overages.");
                invoice=await invoices.CreateAsync(new InvoiceCreateOptions {Customer=statement.StripeCustomerId,Currency="usd",AutoAdvance=false,
                    CollectionMethod="charge_automatically",DefaultPaymentMethod=method,PendingInvoiceItemsBehavior="exclude",
                    Description="OASIS USD overages for "+statement.Month+" (separate from the monthly subscription)",
                    Metadata=identity},Options(statement.Id,"create"),token);
            }
            await attachInvoice(invoice.Id);
        }
        ValidateIdentity(statement,invoice);
        if(invoice.Status=="draft")
        {
            if(invoice.Lines.Data.Count==0)
                await new InvoiceItemService(client).CreateAsync(new InvoiceItemCreateOptions {Customer=statement.StripeCustomerId,Invoice=invoice.Id,
                    Currency="usd",Amount=statement.AmountMinorUsd,
                    Description="Extra requests USD "+statement.RequestChargesUsd.ToString(System.Globalization.CultureInfo.InvariantCulture)+
                        "; AI usage and credits USD "+statement.AiChargesUsd.ToString(System.Globalization.CultureInfo.InvariantCulture)+"; no AI margin",
                    Metadata=new(){{"oasis_overage_statement_id",statement.Id}}},Options(statement.Id,"line"),token);
            invoice=await invoices.GetAsync(invoice.Id,cancellationToken:token);
            if(invoice.Subtotal!=statement.AmountMinorUsd)throw new InvalidOperationException("The Stripe draft subtotal differs from its immutable USD overage statement.");
            invoice=await invoices.FinalizeInvoiceAsync(invoice.Id,new InvoiceFinalizeOptions {AutoAdvance=true},Options(statement.Id,"finalize"),token);
        }
        if(invoice.Status=="open" && (!invoice.Attempted || retryPayment && invoice.AmountRemaining>0))
        {
            // A user explicitly retrying the same open invoice may have repaired their payment method.
            // A background observation never starts a second attempt. The Stripe attempt count makes a
            // retry idempotent across a lost acknowledgement, while permitting a later deliberate retry.
            bool retry=invoice.Attempted;
            long attemptBefore=invoice.AttemptCount;
            var payOptions=new InvoicePayOptions();
            if(retry)
            {
                payOptions.PaymentMethod=await ResolvePayerMethodAsync(client,statement,token);
                if(string.IsNullOrWhiteSpace(payOptions.PaymentMethod))throw new InvalidOperationException("A current Stripe payment method is required to retry this invoice.");
            }
            string action=retry ? "retry-pay:"+attemptBefore.ToString(System.Globalization.CultureInfo.InvariantCulture) : "pay";
            try {invoice=await invoices.PayAsync(invoice.Id,payOptions,Options(statement.Id,action),token);}
            catch(StripeException)
            {
                invoice=await invoices.GetAsync(invoice.Id,cancellationToken:token);
                if(invoice.Status!="paid" && (!invoice.Attempted || retry && invoice.AttemptCount<=attemptBefore))throw;
            }
        }
        return Result(statement,invoice);
    }

    private static async Task<string> ResolvePayerMethodAsync(StripeClient client,PaidOverageStatement statement,CancellationToken token)
    {
        var subscription=await new Stripe.SubscriptionService(client).GetAsync(statement.StripeSubscriptionId,cancellationToken:token);
        if(subscription.CustomerId!=statement.StripeCustomerId)throw new InvalidOperationException("The Stripe subscription/customer owner changed.");
        string method=subscription.DefaultPaymentMethodId;
        if(string.IsNullOrWhiteSpace(method))method=(await new CustomerService(client).GetAsync(statement.StripeCustomerId,cancellationToken:token)).InvoiceSettings?.DefaultPaymentMethodId;
        return method;
    }
    public async Task<PaidOverageInvoiceResult> GetAsync(PaidOverageStatement statement,string invoiceId,CancellationToken token)
        => Result(statement,await new InvoiceService(Client()).GetAsync(invoiceId,cancellationToken:token));
    private static Dictionary<string,string> IdentityMetadata(PaidOverageStatement statement)
    {
        bool app = statement.AppId != null;
        PaidOverageStatementBinding.RequirePayer(statement);
        var metadata = new Dictionary<string,string> {
            ["oasis_overage_statement_id"] = statement.Id, ["oasis_ledger_scope"] = statement.Scope,
            ["oasis_avatar_id"] = app ? statement.PayerAvatarId : statement.UserId,
            ["oasis_usage_month"] = statement.Month, ["oasis_usage_cost_basis"] = CostBasis
        };
        if (app) { metadata["oasis_app_id"] = statement.AppId; metadata["oasis_ledger_subject"] = statement.UserId; metadata["oasis_billing_kind"] = AppRequestChargeTerms.LedgerKind; }
        return metadata;
    }

    private static void ValidateIdentity(PaidOverageStatement statement,Invoice invoice)
    {
        var identity = IdentityMetadata(statement);
        if(invoice.CustomerId!=statement.StripeCustomerId || invoice.Currency!="usd" || invoice.SubscriptionId!=null ||
            invoice.Metadata?.GetValueOrDefault("oasis_overage_statement_id")!=statement.Id ||
            invoice.Metadata?.GetValueOrDefault("oasis_ledger_scope")!=statement.Scope ||
            invoice.Metadata?.GetValueOrDefault("oasis_avatar_id")!=identity["oasis_avatar_id"] ||
            invoice.Metadata?.GetValueOrDefault("oasis_usage_month")!=statement.Month ||
            invoice.Metadata?.GetValueOrDefault("oasis_usage_cost_basis")!=CostBasis)
            throw new InvalidOperationException("Stripe invoice does not belong to this immutable standalone USD overage statement.");
        if (statement.AppId != null &&
            (invoice.Metadata?.GetValueOrDefault("oasis_app_id") != statement.AppId ||
             invoice.Metadata?.GetValueOrDefault("oasis_ledger_subject") != statement.UserId ||
             invoice.Metadata?.GetValueOrDefault("oasis_billing_kind") != AppRequestChargeTerms.LedgerKind))
            throw new InvalidOperationException("Stripe invoice does not belong to the original app and payer.");
    }
    private static PaidOverageInvoiceResult Result(PaidOverageStatement statement,Invoice invoice)
    {
        ValidateIdentity(statement,invoice);
        if(invoice.Subtotal!=statement.AmountMinorUsd)throw new InvalidOperationException("Finalized Stripe subtotal differs from the approved USD overage statement.");
        return new(invoice.Id,invoice.Status,invoice.HostedInvoiceUrl,invoice.Subtotal,invoice.AmountPaid,invoice.Attempted);
    }
}
