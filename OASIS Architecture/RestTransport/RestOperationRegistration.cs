using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace NextGenSoftware.OASIS.API.RestTransport
{
    public static class RestOperationRegistration
    {
        /// <summary>
        /// Generated operations are exposed only where OASIS_REST_TRANSPORT=true. A host that meters requests wraps
        /// its metering in RestOperationMetering so that a generated operation is charged once, as its REST route.
        /// </summary>
        public static bool Enabled => string.Equals(System.Environment.GetEnvironmentVariable("OASIS_REST_TRANSPORT"), "true", System.StringComparison.OrdinalIgnoreCase);

        public static IServiceCollection AddRestOperationDispatcher(this IServiceCollection services)
        {
            services.AddHttpContextAccessor();
            OperationSwitch.FromEnvironment().AddTo(services);
            return services.AddSingleton<RestOperationDispatcher>();
        }

        /// <summary>Call before any other middleware: the captured pipeline is what an operation runs through.</summary>
        public static IApplicationBuilder UseRestOperationDispatcher(this IApplicationBuilder app)
        {
            var dispatcher = app.ApplicationServices.GetRequiredService<RestOperationDispatcher>();
            app.Use(next =>
            {
                dispatcher.Attach(next);
                return next;
            });
            // Inside the captured pipeline, so a generated operation is switched off together with its REST route.
            OperationSwitch.FromEnvironment().AddTo(app);
            return app;
        }
    }
}
