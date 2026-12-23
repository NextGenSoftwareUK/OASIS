#nullable enable
using System;
using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Hosting;
using NextGenSoftware.OASIS.API.Core.Managers;

namespace NextGenSoftware.OASIS.API.HostMiddleware
{
    /// <summary>
    /// Makes a host finish the forgot-password work it has started before it stops. The reply to forgot-password is sent
    /// first and the lookup, token save and email run after it, so a redeploy that stops the process at once would lose
    /// the email of a request that was already answered "sent". One source file, compiled into each host as a linked item,
    /// like <see cref="ApiKeyMiddleware"/>.
    /// </summary>
    internal static class PasswordResetShutdown
    {
        /// <summary>How long a stopping host waits for reset work: less than the 30 second default host shutdown timeout.</summary>
        internal static readonly TimeSpan Wait = TimeSpan.FromSeconds(20);

        /// <summary>Registers the wait on the host's ApplicationStopping token. Call once, after the app is built.</summary>
        internal static void Register(IApplicationBuilder app)
        {
            IHostApplicationLifetime lifetime = app.ApplicationServices.GetRequiredService<IHostApplicationLifetime>();
            lifetime.ApplicationStopping.Register(() => AvatarManager.DrainPendingPasswordResetsForProcessAsync(Wait).GetAwaiter().GetResult());
        }
    }
}
