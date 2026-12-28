using System.Reflection;
using System.Text.Json;
using HotChocolate;
using HotChocolate.Execution;
using Microsoft.AspNetCore.Authorization;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Abstractions;
using Microsoft.AspNetCore.Mvc.Filters;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL;
using NextGenSoftware.Utilities;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>The route that returns a provider activates it, so only a Wizard may call it, and a provider is written
/// with its six public descriptions and nothing it was configured with.</summary>
public class NftProviderRouteTests
{
    private static readonly string[] Described =
        { "isProviderActivated", "providerCapabilities", "providerCategory", "providerDescription", "providerName", "providerType" };

    private static int? Call(AvatarType? caller)
    {
        var route = typeof(NftController).GetMethod(nameof(NftController.GetNFTProviderFromProviderType))!;
        var attributes = route.GetCustomAttributes().Concat(typeof(NftController).GetCustomAttributes()).ToList();
        Assert.Empty(attributes.OfType<IAllowAnonymous>());
        var rules = attributes.OfType<global::AuthorizeAttribute>().ToList();
        Assert.NotEmpty(rules);

        var http = new DefaultHttpContext();
        if (caller.HasValue)
            http.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar { Id = Guid.NewGuid(), AvatarType = new EnumValue<AvatarType>(caller.Value) };
        var context = new AuthorizationFilterContext(
            new ActionContext(http, new RouteData(), new ActionDescriptor { EndpointMetadata = new List<object>() }),
            new List<IFilterMetadata>());
        foreach (var rule in rules)
            if (context.Result == null) rule.OnAuthorization(context);
        return (context.Result as JsonResult)?.StatusCode;
    }

    [Fact]
    public void OnlyAWizardMayAskForAProvider()
    {
        Assert.Equal(StatusCodes.Status401Unauthorized, Call(null));
        Assert.Equal(StatusCodes.Status403Forbidden, Call(AvatarType.User));
        Assert.Null(Call(AvatarType.Wizard));
    }

    /// <summary>Stands in for a configured provider: what it was configured with is public on the object.</summary>
    public class Configured : DispatchProxy
    {
        public object OASISDNA { get; set; } = new { Setting = "MARKER-dna" };
        public string ConnectionString { get; set; } = "MARKER-connection";
        public string ChainPrivateKey { get; set; } = "MARKER-key";

        protected override object? Invoke(MethodInfo? method, object?[]? args) => method!.Name switch
        {
            "get_ProviderName" => "TestOASIS",
            "get_ProviderDescription" => "A test provider",
            "get_ProviderCategory" => new EnumValue<ProviderCategory>(ProviderCategory.Storage),
            "get_ProviderCapabilities" => new List<EnumValue<ProviderCategory>>(),
            "get_ProviderType" => new EnumValue<ProviderType>(ProviderType.EthereumOASIS),
            "get_IsProviderActivated" => true,
            _ => null
        };
    }

    private static void AssertDescriptionsOnly<T>() where T : class, IOASISProvider
    {
        var options = new JsonSerializerOptions(JsonSerializerDefaults.Web);
        Startup.ConfigureApiJson(options);
        var provider = DispatchProxy.Create<T, Configured>();

        foreach (var (json, many) in new[] { (JsonSerializer.Serialize(provider, options), false), (JsonSerializer.Serialize(new List<T> { provider }, options), true) })
        {
            Assert.DoesNotContain("MARKER", json);
            using var document = JsonDocument.Parse(json);
            var written = many ? document.RootElement[0] : document.RootElement;
            Assert.Equal(Described, written.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));
        }
    }

    [Fact]
    public void AProviderIsWrittenWithItsDescriptionsOnly()
    {
        AssertDescriptionsOnly<IOASISProvider>();
        AssertDescriptionsOnly<IOASISStorageProvider>();
        AssertDescriptionsOnly<IOASISNFTProvider>();
    }

    [Fact]
    public async Task GraphQlProviderTypesHaveNoOtherFields()
    {
        var services = new ServiceCollection();
        services.AddGraphQLServer()
            .DisableIntrospection(false)
            .AddType(new HotChocolate.Types.AnyType("JSON"))
            .BindRuntimeType<Dictionary<string, object>>("JSON")
            .AddQueryType<Query>()
            .AddMutationType<Mutation>()
            .AddType<GraphQL.Types.AvatarType>()
            .AddType<GraphQL.Types.HolonType>()
            .AddOasisDataTypes()
            .TryAddTypeInterceptor<OASISMethodFieldTypeInterceptor>();

        await using var provider = services.BuildServiceProvider();
        var executor = await provider.GetRequiredService<IRequestExecutorProvider>().GetExecutorAsync();
        var lines = executor.Schema.ToString().Replace("\r", "").Split('\n');

        var declarations = lines.Select((line, index) => (line, index))
            .Where(x => System.Text.RegularExpressions.Regex.IsMatch(x.line, @"^(interface|type) IOASIS(Storage|NFT)?Provider\b")).ToList();
        Assert.NotEmpty(declarations);
        foreach (var (_, index) in declarations)
        {
            var fields = lines.Skip(index + 1).TakeWhile(line => line != "}")
                .Select(line => line.Trim()).Where(line => line.Length > 0 && !line.StartsWith('"') && line != "{")
                .Select(line => line.Split(':', '(')[0]).ToList();
            Assert.Empty(fields.Except(Described));
        }
    }
}
