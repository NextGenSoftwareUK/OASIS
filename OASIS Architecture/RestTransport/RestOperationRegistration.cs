using Microsoft.AspNetCore.Builder;
using Microsoft.Extensions.DependencyInjection;

namespace NextGenSoftware.OASIS.API.RestTransport
{
    public static class RestOperationRegistration
    {
        /// <summary>
        /// Generated operations are exposed only where OASIS_REST_TRANSPORT=true, because a host that meters
        /// requests must first decide not to meter the outer gRPC/GraphQL request as well as the REST route.
        /// </summary>
        public static bool Enabled => string.Equals(System.Environment.GetEnvironmentVariable("OASIS_REST_TRANSPORT"), "true", System.StringComparison.OrdinalIgnoreCase);

        public static IServiceCollection AddRestOperationDispatcher(this IServiceCollection services)
        {
            services.AddHttpContextAccessor();
            return services.AddSingleton<RestOperationDispatcher>();
        }

        /// <summary>Call before any other middleware: the captured pipeline is what an operation runs through.</summary>
        public static IApplicationBuilder UseRestOperationDispatcher(this IApplicationBuilder app)
        {
            var dispatcher = app.ApplicationServices.GetRequiredService<RestOperationDispatcher>();
            return app.Use(next =>
            {
                dispatcher.Attach(next);
                return next;
            });
        }
    }
}
