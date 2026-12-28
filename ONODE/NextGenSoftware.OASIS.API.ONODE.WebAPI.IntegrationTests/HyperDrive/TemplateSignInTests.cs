using System;
using System.IO;
using System.Net;
using System.Net.Http;
using System.Net.Http.Headers;
using System.Reflection;
using System.Threading.Tasks;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Hosting;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.TestHost;
using Microsoft.Extensions.DependencyInjection;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.ONODE.WebAPI;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Middleware;
using Xunit;
using Boot = NextGenSoftware.OASIS.OASISBootLoader.OASISBootLoader;

/// <summary>
/// A server started from the shipped DNA template must be usable: the token a sign-in returns has to be accepted on the
/// next request. The template's HyperDrive mode and session settings are left exactly as shipped; only the store is
/// pointed at a local folder (the template names MongoDB) and email sending is turned off.
/// </summary>
[Collection("sqlite-only-boot")]
public sealed class TemplateSignInTests
{
    private const string LocalFile = "LocalFileOASIS";

    [Fact]
    [Trait("Category", "TemplateSignIn")]
    public async Task ASignInTokenFromTheShippedTemplateIsAcceptedOnASignedInCall()
    {
        var folder = Directory.CreateTempSubdirectory("oasis-template-signin-").FullName;
        var (originalPath, originalDna) = (OASISDNAManager.OASISDNAPath, OASISDNAManager.OASISDNA);
        var managerField = typeof(Program).GetField("_avatarManager", BindingFlags.Static | BindingFlags.NonPublic)!;
        var originalManager = managerField.GetValue(null);
        try
        {
            var path = Path.Combine(folder, "OASIS_DNA.json");
            File.WriteAllText(path, TemplateDna(folder));

            var boot = await Boot.BootOASISAsync(path);
            Assert.False(boot.IsError, boot.Message);
            Assert.True(boot.Result, boot.Message);
            managerField.SetValue(null, null);

            var avatars = AvatarManager.Instance;
            const string email = "template-sign-in@example.test";
            const string password = "Template-Sign-In-1!";

            var registered = await avatars.RegisterAsync("Mr", "Template", "SignIn", email, password, "templatesignin",
                AvatarType.User, OASISType.OASISAPIREST);
            Assert.False(registered.IsError, registered.Message);
            var stored = await avatars.LoadAvatarAsync(registered.Result.Id, hideAuthDetails: false);
            Assert.False(stored.IsError, stored.Message);
            var verified = avatars.VerifyEmail(stored.Result.VerificationToken);
            Assert.False(verified.IsError, verified.Message);

            var signedIn = await avatars.AuthenticateAsync(email, password, "127.0.0.1");
            Assert.False(signedIn.IsError, signedIn.Message);
            Assert.False(string.IsNullOrWhiteSpace(signedIn.Result.JwtToken), "Sign-in returned no access token.");

            // The shipped bearer middleware in front of an endpoint that only answers a signed-in caller.
            var builder = WebApplication.CreateBuilder();
            builder.WebHost.UseTestServer();
            await using var app = builder.Build();
            app.UseMiddleware<JwtMiddleware>();
            app.MapGet("/api/avatar/probe", (HttpContext context) => context.Items["Avatar"] is IAvatar avatar
                ? Results.Text(avatar.Id.ToString())
                : Results.Text(context.Items[JwtMiddleware.AuthenticationErrorItemKey]?.ToString() ?? "No caller.",
                    statusCode: StatusCodes.Status401Unauthorized));
            await app.StartAsync();
            var client = app.GetTestClient();
            client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", signedIn.Result.JwtToken);

            var response = await client.GetAsync("/api/avatar/probe");
            var body = await response.Content.ReadAsStringAsync();
            Assert.True(response.StatusCode == HttpStatusCode.OK, $"{(int)response.StatusCode}: {body}");
            Assert.Equal(registered.Result.Id.ToString(), body);
        }
        finally
        {
            await Boot.ShutdownOASISAsync();
            managerField.SetValue(null, originalManager);
            (OASISDNAManager.OASISDNAPath, OASISDNAManager.OASISDNA) = (originalPath, originalDna);
            Directory.Delete(folder, recursive: true);
        }
    }

    private static string TemplateDna(string folder)
    {
        var dna = JObject.Parse(File.ReadAllText(Path.Combine(AppContext.BaseDirectory, "OASIS_DNA.json")));
        var oasis = (JObject)dna["OASIS"]!;
        // The point of the test: the template itself must name a mode whose sign-in works.
        Assert.Equal(HyperDriveModes.V2, (string?)oasis["HyperDriveMode"]);
        oasis["Email"]!["DisableAllEmails"] = true;

        var hyperDrive = (JObject)oasis["OASISHyperDriveConfig"]!;
        hyperDrive["AutoFailoverProviders"] = new JArray(LocalFile);
        hyperDrive["LoadBalancingProviders"] = new JArray(LocalFile);
        hyperDrive["AutoReplicationEnabled"] = false;
        hyperDrive["AutoReplicationProviders"] = new JArray();

        var storage = (JObject)oasis["StorageProviders"]!;
        storage["AutoReplicationEnabled"] = false;
        storage["AutoReplicationProviders"] = "";
        foreach (var list in new[] { "AutoFailOverProviders", "AutoLoadBalanceProviders", "AutoFailOverLocalProviders",
            "AutoFailOverProvidersForAvatarLogin", "AutoFailOverProvidersForCheckIfEmailAlreadyInUse",
            "AutoFailOverProvidersForCheckIfUsernameAlreadyInUse", "AutoFailOverProvidersForCheckIfOASISSystemAccountExists" })
            storage[list] = LocalFile;
        storage[LocalFile]!["StorageDirectory"] = Path.Combine(folder, "store");

        return dna.ToString();
    }
}
