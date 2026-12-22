using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests;

/// <summary>
/// The NFT export routes give the exported NFT back to the caller. No caller names a path on the server, so none can write
/// a file anywhere on it.
/// </summary>
public sealed class NftExportRouteTests
{
    [Theory]
    [InlineData(nameof(NftController.ExportWeb4NFTAsync))]
    public void An_export_route_takes_no_server_path_from_the_caller(string action)
    {
        MethodInfo method = typeof(NftController).GetMethod(action)!;

        Assert.DoesNotContain(method.GetParameters(), parameter =>
            parameter.Name!.Contains("path", StringComparison.OrdinalIgnoreCase) ||
            parameter.Name.Contains("file", StringComparison.OrdinalIgnoreCase) ||
            parameter.Name.Contains("folder", StringComparison.OrdinalIgnoreCase) ||
            parameter.Name.Contains("directory", StringComparison.OrdinalIgnoreCase));
        foreach (var route in method.GetCustomAttributes<HttpMethodAttribute>().Select(a => a.Template).Append(method.GetCustomAttribute<RouteAttribute>()?.Template))
            Assert.DoesNotContain("path", route ?? "", StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void No_nft_export_route_takes_a_server_path_from_the_caller()
    {
        var offenders = typeof(NftController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any() && method.Name.Contains("Export", StringComparison.Ordinal))
            .Where(method => method.GetParameters().Any(parameter => parameter.ParameterType == typeof(string) &&
                (parameter.Name!.Contains("path", StringComparison.OrdinalIgnoreCase) || parameter.Name.EndsWith("File", StringComparison.OrdinalIgnoreCase))))
            .Select(method => method.Name)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public async Task Exporting_an_nft_object_returns_it_and_writes_no_file()
    {
        var before = Directory.EnumerateFiles(Path.GetTempPath(), "*.json", SearchOption.TopDirectoryOnly).Count();
        var nft = new NextGenSoftware.OASIS.API.Core.Objects.NFT.Web4NFT { Id = Guid.NewGuid(), Title = "Export fixture" };

        var result = await new NftController().ExportWeb4NFTAsync(nft);

        Assert.False(result.IsError);
        Assert.Same(nft, result.Result);
        Assert.Equal(before, Directory.EnumerateFiles(Path.GetTempPath(), "*.json", SearchOption.TopDirectoryOnly).Count());
        Assert.True((await new NftController().ExportWeb4NFTAsync(null!)).IsError);
    }

    [Fact]
    public void No_nft_route_takes_a_server_path_or_file_name_from_the_caller()
    {
        var offenders = typeof(NftController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .Where(method => method.GetCustomAttributes<HttpMethodAttribute>().Any())
            .Where(method => method.GetParameters().Any(parameter => parameter.ParameterType == typeof(string) &&
                (parameter.Name!.Contains("path", StringComparison.OrdinalIgnoreCase) || parameter.Name.EndsWith("File", StringComparison.OrdinalIgnoreCase))) ||
                (method.GetCustomAttribute<RouteAttribute>()?.Template ?? "").Contains("path", StringComparison.OrdinalIgnoreCase) ||
                (method.GetCustomAttribute<RouteAttribute>()?.Template ?? "").Contains("JsonFile", StringComparison.OrdinalIgnoreCase))
            .Select(method => method.Name)
            .ToList();

        Assert.Empty(offenders);
    }

    [Fact]
    public void The_duplicate_file_import_and_export_routes_are_gone()
    {
        var templates = typeof(NftController).GetMethods(BindingFlags.Public | BindingFlags.Instance | BindingFlags.DeclaredOnly)
            .SelectMany(method => method.GetCustomAttributes<HttpMethodAttribute>().Select(a => a.Template)
                .Append(method.GetCustomAttribute<RouteAttribute>()?.Template))
            .Where(template => template != null)
            .ToList();

        Assert.DoesNotContain(templates, template => template!.Contains("from-file", StringComparison.OrdinalIgnoreCase)
            || template.Contains("to-file", StringComparison.OrdinalIgnoreCase));
        Assert.Null(typeof(NftController).GetMethod("ImportWeb4NFTFromFileAsync"));
        Assert.Null(typeof(NftController).GetMethod("ExportWeb4NFTToFileAsync"));
        Assert.Null(typeof(NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices.NftGrpcService).GetMethod("ImportWeb4NFTFromFile"));
        Assert.Null(typeof(NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices.NftGrpcService).GetMethod("ExportWeb4NFTToFile"));
    }

    [Fact]
    public async Task Importing_takes_the_nfts_content_in_the_body_for_the_callers_own_avatar_only()
    {
        var caller = Guid.NewGuid();
        var http = new Microsoft.AspNetCore.Http.DefaultHttpContext();
        http.Items["Avatar"] = new NextGenSoftware.OASIS.API.Core.Holons.Avatar
        {
            Id = caller, Username = "importer",
            AvatarType = new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.AvatarType>(NextGenSoftware.OASIS.API.Core.Enums.AvatarType.User)
        };
        var controller = new NftController { ControllerContext = new ControllerContext { HttpContext = http } };
        var content = new NextGenSoftware.OASIS.API.Core.Objects.NFT.Web4NFT { Id = Guid.NewGuid(), Title = "Import fixture" };

        var forOther = await controller.ImportWeb4NFTAsync(Guid.NewGuid(), content);

        Assert.True(forOther.IsError);
        Assert.Equal("AVATAR_OPERATION_FORBIDDEN", forOther.ErrorCode);
        Assert.Equal(403, http.Response.StatusCode);

        var noContent = await controller.ImportWeb4NFTAsync(caller, null!);

        Assert.True(noContent.IsError);
        Assert.Equal(400, http.Response.StatusCode);
    }

    [Fact]
    public async Task The_grpc_import_checks_the_avatar_id_and_the_content_before_importing()
    {
        var service = new NextGenSoftware.OASIS.API.ONODE.WebAPI.GrpcServices.NftGrpcService();

        var badId = await service.ImportWeb4NFT(
            new NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc.ImportNftByAvatarRequest { ImportedByAvatarId = "not-a-guid", Json = "{}" }, null!);
        var noContent = await service.ImportWeb4NFT(
            new NextGenSoftware.OASIS.API.ONODE.WebAPI.Grpc.ImportNftByAvatarRequest { ImportedByAvatarId = Guid.NewGuid().ToString(), Json = "" }, null!);

        Assert.True(badId.IsError);
        Assert.Contains("GUID", badId.Message);
        Assert.True(noContent.IsError);
        Assert.Contains("content of an NFT JSON file", noContent.Message);
    }
}
