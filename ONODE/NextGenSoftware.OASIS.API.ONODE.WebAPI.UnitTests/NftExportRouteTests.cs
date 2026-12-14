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
    [InlineData(nameof(NftController.ExportWeb4NFTToFileAsync))]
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
}
