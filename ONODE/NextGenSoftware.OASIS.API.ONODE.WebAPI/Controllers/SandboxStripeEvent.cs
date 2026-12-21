using System;
using System.Threading;
using System.Threading.Tasks;
using Newtonsoft.Json.Linq;
using Stripe;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

internal static class SandboxStripeEvent
{
    // Use the signed event only as a notification. Read the resource through
    // the installed SDK so a newer snapshot never enters an older SDK model.
    internal static async Task<Event> ReadAsync(string body, string signature, string secret,
        IStripeClient client, CancellationToken cancellation)
    {
        EventUtility.ValidateSignature(body, signature, secret);
        var message = JObject.Parse(body, new JsonLoadSettings {
            DuplicatePropertyNameHandling = DuplicatePropertyNameHandling.Error
        });
        if ((string)message["api_version"] != "2026-04-22.dahlia")
            return EventUtility.ConstructEvent(body, signature, secret, throwOnApiVersionMismatch: true);

        var kind = (string)message["type"];
        var checkout = kind is "checkout.session.completed" or "checkout.session.expired";
        var subscription = kind is "customer.subscription.created" or "customer.subscription.updated"
            or "customer.subscription.deleted";
        if ((!checkout && !subscription) || (string)message["object"] != "event" ||
            message["livemode"]?.Type != JTokenType.Boolean || (bool)message["livemode"] ||
            message["account"] is { Type: not JTokenType.Null } || message["context"] is { Type: not JTokenType.Null } ||
            message["created"]?.Type != JTokenType.Integer ||
            message["data"] is not JObject data || data["object"] is not JObject snapshot ||
            snapshot["livemode"]?.Type != JTokenType.Boolean || (bool)snapshot["livemode"] ||
            (string)snapshot["object"] != (checkout ? "checkout.session" : "subscription"))
            throw new ArgumentException("Unsupported Stripe Sandbox event.");

        var eventId = Identifier(message, "evt_");
        var id = Identifier(snapshot, checkout ? "cs_test_" : "sub_");
        var created = DateTimeOffset.FromUnixTimeSeconds((long)message["created"]).UtcDateTime;
        IHasObject resource;
        if (checkout)
        {
            var session = await new Stripe.Checkout.SessionService(client).GetAsync(id, cancellationToken: cancellation);
            if (session.Id != id || session.Livemode || session.Mode != "subscription" ||
                session.Status != (kind == "checkout.session.completed" ? "complete" : "expired"))
                throw new ArgumentException("Stripe Sandbox checkout does not match the event.");
            resource = session;
        }
        else
        {
            var current = await new Stripe.SubscriptionService(client).GetAsync(id, cancellationToken: cancellation);
            if (current.Id != id || current.Livemode)
                throw new ArgumentException("Stripe Sandbox subscription does not match the event.");
            resource = current;
        }
        return new Event { Id = eventId, Type = kind, Created = created, Livemode = false,
            Data = new EventData { Object = resource } };
    }

    private static string Identifier(JObject item, string prefix)
    {
        if (item["id"]?.Type != JTokenType.String || item["id"]?.Value<string>() is not string id ||
            !id.StartsWith(prefix, StringComparison.Ordinal) || id.Length <= prefix.Length || id.Length > 255)
            throw new ArgumentException("Invalid Stripe Sandbox identifier.");
        foreach (var c in id.AsSpan(prefix.Length))
            if (!char.IsAsciiLetterOrDigit(c)) throw new ArgumentException("Invalid Stripe Sandbox identifier.");
        return id;
    }
}
