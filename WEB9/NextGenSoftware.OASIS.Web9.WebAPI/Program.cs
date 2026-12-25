using NextGenSoftware.OASIS.API.Core.Services.Subscriptions;
using NextGenSoftware.OASIS.API.Core.Services.Hosting;
using System.Reflection;
using Microsoft.AspNetCore.RateLimiting;
using System.Threading.RateLimiting;
using Microsoft.OpenApi.Models;
using NextGenSoftware.OASIS.OASISBootLoader;
using NextGenSoftware.OASIS.Web9.WebAPI.GraphQL;
using NextGenSoftware.OASIS.Web9.WebAPI.GraphQL.Types;
using NextGenSoftware.OASIS.Web9.WebAPI.GrpcServices;

// A shared API host: only the avatar of the current request may sign or read its keys, never the process-wide
// signed-in avatar. Set first, before anything can run on behalf of an avatar.
NextGenSoftware.OASIS.API.Core.OASISCallerIdentity.UseApiHostMode();

var builder = WebApplication.CreateBuilder(args);

builder.Services.Configure<HostOptions>(options =>
    options.BackgroundServiceExceptionBehavior = BackgroundServiceExceptionBehavior.Ignore);

builder.WebHost.ConfigureKestrel(options =>
{
    var port = int.Parse(Environment.GetEnvironmentVariable("PORT") ?? "8080");
    options.ListenAnyIP(port, o => o.Protocols = Microsoft.AspNetCore.Server.Kestrel.Core.HttpProtocols.Http1AndHttp2);
});

builder.Services.AddControllers()
    .AddJsonOptions(options =>
    {
        options.JsonSerializerOptions.Converters.Add(new System.Text.Json.Serialization.JsonStringEnumConverter());
    });

builder.Services.AddGrpc();
builder.Services.AddHttpClient();
builder.Services.AddEndpointsApiExplorer();
builder.Services.AddSwaggerGen(c =>
{
    c.SwaggerDoc("v1", new OpenApiInfo
    {
        Contact = new OpenApiContact { Email = "ourworld@nextgensoftware.co.uk", Name = "WEB9 OASIS Singularity Layer API" },
        Description = $"WEB9 v{OASISBootLoader.WEB9APIVersion} - the Singularity Layer made literal: a live unified status aggregator that probes WEB4-WEB8 and reports back as one - the network observing itself." +
            "<br><a href='https://github.com/dellamsOmega/OASIS/blob/master/WEB9/NextGenSoftware.OASIS.Web9.WebAPI/WEB9%20API%20RELEASE%20HISTORY.md'>Release History</a>",
        Title = string.Concat("WEB9 OASIS Singularity Layer API v", OASISBootLoader.WEB9APIVersion),
        Version = "v1"
    });

    var path = System.IO.Path.Combine(AppContext.BaseDirectory, $"{Assembly.GetExecutingAssembly().GetName().Name}.xml");
    if (File.Exists(path))
        c.IncludeXmlComments(path, includeControllerXmlComments: true);
});

builder.Services
    .AddGraphQLServer()
    .DisableIntrospection(false)
    .AddQueryType<Query>()
    .AddMutationType<Mutation>()
    .AddType<UnifiedStatusType>()
    .AddType<LayerStatusType>();

builder.Services.AddCors(options =>
{
    options.AddPolicy("AllowAll", policy => policy.AllowAnyOrigin().AllowAnyMethod().AllowAnyHeader());
});

builder.Services.AddRateLimiter(options =>
{
    options.GlobalLimiter = PartitionedRateLimiter.Create<HttpContext, string>(context =>
    {
        var cfg = OASISBootLoader.OASISDNA?.OASIS?.Security?.RateLimiting;
        if (cfg == null || !cfg.Enabled)
            return RateLimitPartition.GetNoLimiter("no-limit");

        var clientIp = NextGenSoftware.OASIS.API.Core.Services.Hosting.ClientAddress.Of(context) ?? "unknown";
        return RateLimitPartition.GetSlidingWindowLimiter(clientIp,
            _ => new SlidingWindowRateLimiterOptions
            {
                PermitLimit          = cfg.RequestsPerWindow,
                Window               = TimeSpan.FromSeconds(cfg.WindowSeconds),
                SegmentsPerWindow    = cfg.WindowSegments,
                QueueProcessingOrder = QueueProcessingOrder.OldestFirst,
                QueueLimit           = cfg.QueueLimit
            });
    });

    options.OnRejected = async (ctx, token) =>
    {
        ctx.HttpContext.Response.StatusCode = 429;
        ctx.HttpContext.Response.ContentType = "application/json";
        await ctx.HttpContext.Response.WriteAsync(
            "{\"IsError\":true,\"Message\":\"Too many requests. Please slow down and try again later.\"}", token);
    };
});

bool subscriptionUsageEnabled = string.Equals(builder.Configuration["SUBSCRIPTION_USAGE_ENABLED"], "true", StringComparison.OrdinalIgnoreCase);
var storageUsagePolicy=builder.Services.AddConfiguredStorageAdmission(builder.Configuration,subscriptionUsageEnabled,NextGenSoftware.OASIS.Web9.WebAPI.Middleware.SubscriptionPolicy.Resolve,
    ()=>NextGenSoftware.OASIS.API.Core.Managers.ProviderManager.Instance.GetAllRegisteredProviders());
if (subscriptionUsageEnabled)
    builder.Services.AddWeb4UsageLedger(builder.Configuration, "WEB9", storageUsagePolicy);

// One sign-in rule for REST, GraphQL and gRPC: every endpoint needs the signed-in avatar unless it is mapped AllowAnonymous.
builder.Services.AddSignedInAvatarAuthorization();

var app = builder.Build();

// Baseline security headers (2026-12-04 security audit: the hosted APIs sent none). Same set as WEB4's SecurityHeadersMiddleware; HSTS always sent because TLS ends at Railway and browsers ignore it over plain HTTP.
app.Use(async (context, next) =>
{
    context.Response.OnStarting(() =>
    {
        var h = context.Response.Headers;
        h["X-Content-Type-Options"] = "nosniff";
        h["X-Frame-Options"] = "DENY";
        h["Referrer-Policy"] = "no-referrer";
        h["Permissions-Policy"] = "camera=(), microphone=(), geolocation=()";
        if (!h.ContainsKey("Content-Security-Policy") && !context.Request.Path.StartsWithSegments("/swagger"))
            h["Content-Security-Policy"] = "default-src 'none'; frame-ancestors 'none'";
        h["Strict-Transport-Security"] = "max-age=31536000; includeSubDomains";
        return Task.CompletedTask;
    });
    await next();
});
// First: a request wakes an idle host before anything else handles it.
NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleepMiddleware.UseOASISIdleSleep(app);
// Client address and scheme from X-Forwarded-For/Proto only via OASIS.Security.TrustedProxyNetworks.
NextGenSoftware.OASIS.API.Core.Services.Hosting.TrustedProxyForwarding.UseOASISForwardedHeaders(app);

app.UseSwagger();
app.UseSwaggerUI(c => c.SwaggerEndpoint("/swagger/v1/swagger.json", string.Concat("WEB9 OASIS Singularity Layer API v", OASISBootLoader.WEB9APIVersion)));

if (!string.Equals(app.Environment.EnvironmentName, "Testing", StringComparison.OrdinalIgnoreCase)
    && !app.Environment.IsDevelopment())
    app.UseHttpsRedirection();

app.UseCors("AllowAll");
app.UseRateLimiter();
app.UseRouting();
app.UseMiddleware<NextGenSoftware.OASIS.Web9.WebAPI.Middleware.JwtMiddleware>();
// A request without the API key is answered by the key gate, before authorization asks who is signed in.
// The Docker HEALTHCHECK (Docker/Dockerfile.web9) and the OPORTAL API Health screen probe /health.
NextGenSoftware.OASIS.API.HostMiddleware.ApiKeyMiddleware.Use(app, new NextGenSoftware.OASIS.API.HostMiddleware.ApiKeyGatePaths("/health"));
// After the gate, so a request without the key is told about the key, not asked to sign in.
app.UseAuthorization();
NextGenSoftware.OASIS.API.HostMiddleware.PasswordResetShutdown.Register(app); // finish pending forgot-password emails before stopping
if (subscriptionUsageEnabled)
{
    app.UseMiddleware<Web4UsageLedgerMiddleware>();
    app.UseConfiguredStorageAdmission();
}

app.MapGrpcService<SingularityGrpcService>().RequireAuthorization(SignedInAvatarAccess.PolicyName);
app.MapGraphQL().RequireAuthorization(SignedInAvatarAccess.PolicyName);
app.MapControllers().RequireAuthorization(SignedInAvatarAccess.PolicyName);
app.MapGet("/", () => Results.Redirect("/swagger")).AllowAnonymous();
// Unauthenticated liveness probe used by the OPORTAL API Health screen and uptime checks.
// "/health" is the health path named to the API key gate above; no billing policy applies.
app.MapGet("/health", () => Results.Ok(new { status = "healthy", service = "WEB9 OASIS Singularity Layer API", timestamp = DateTime.UtcNow })).AllowAnonymous();

// Boot OASIS on every host, as WEB6-WEB8 do. Without it the provider manager has no
// avatar-login authorities, so every bearer is refused (ACCESS_SESSION_AUTHORITY_NOT_ADMITTED).
var dnaPath=OASISBootLoader.OASISDNAPath??System.IO.Path.Combine(AppContext.BaseDirectory,"OASIS_DNA.json");
var admittedBoot=builder.Configuration["PREPARED_STORAGE_ADMISSION_JSON"]!=null;
var bootResult=admittedBoot?await OASISBootLoader.BootOASISForAdmittedStorageAsync(dnaPath):await OASISBootLoader.BootOASISAsync(dnaPath);
if(admittedBoot&&(bootResult.IsError||!bootResult.Result))throw new InvalidOperationException(bootResult.Message);
if(bootResult.IsError)
    NextGenSoftware.OASIS.Common.OASISErrorHandling.HandleError($"Warning: WEB9 OASIS boot failed: {bootResult.Message}");
app.Run();
