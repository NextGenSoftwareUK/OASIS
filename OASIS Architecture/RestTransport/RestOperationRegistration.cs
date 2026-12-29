using System;
using System.Linq;
using Grpc.AspNetCore.Server;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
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
            // Filter external calls before capturing the pipeline. Internal REST dispatch
            // still runs through the normal authentication and metering middleware.
            var url = app.ApplicationServices.GetService<IConfiguration>()?["Kestrel:Endpoints:Grpc:Url"];
            if (!string.IsNullOrWhiteSpace(url))
            {
                var listener = new Uri(url, UriKind.Absolute);
                if (listener.Scheme != Uri.UriSchemeHttps)
                    throw new InvalidOperationException("The dedicated Grpc listener requires HTTPS.");
                var methods = new Lazy<System.Collections.Generic.HashSet<string>>(() =>
                    app.ApplicationServices.GetRequiredService<EndpointDataSource>().Endpoints
                        .Select(e => e.Metadata.GetMetadata<GrpcMethodMetadata>())
                        .Where(m => m != null).Select(m => m!.Method.FullName)
                        .ToHashSet(StringComparer.Ordinal));
                app.Use(async (context, next) =>
                {
                    var request = context.Request;
                    // Port zero is for loopback tests with a single ephemeral TLS endpoint.
                    bool dedicated = listener.Port == 0 ? request.IsHttps : context.Connection.LocalPort == listener.Port;
                    if (!dedicated)
                    {
                        await next();
                        return;
                    }
                    var mediaType = request.ContentType?.Split(';')[0].Trim();
                    bool native = string.Equals(mediaType, "application/grpc", StringComparison.OrdinalIgnoreCase) ||
                        string.Equals(mediaType, "application/grpc+proto", StringComparison.OrdinalIgnoreCase);
                    if (!request.IsHttps || request.Protocol != "HTTP/2" ||
                        !HttpMethods.IsPost(request.Method) || !native || !methods.Value.Contains(request.Path.Value ?? ""))
                    {
                        context.Response.StatusCode = StatusCodes.Status404NotFound;
                        return;
                    }
                    await next();
                });
            }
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
