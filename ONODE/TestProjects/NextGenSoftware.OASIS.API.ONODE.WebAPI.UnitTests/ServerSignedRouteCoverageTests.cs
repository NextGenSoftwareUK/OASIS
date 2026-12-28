using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Microsoft.AspNetCore.Mvc;
using Microsoft.AspNetCore.Mvc.Routing;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Controllers;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Security;
using NextGenSoftware.OASIS.Tests.ServerSigning;
using Xunit;
using Xunit.Abstractions;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests
{
    /// <summary>
    /// Finds every REST route that can reach a provider method signing with this node's key, from the compiled code, and
    /// fails for one that is neither Wizard-only nor listed below with the reason it cannot spend the node's money.
    /// </summary>
    public class ServerSignedRouteCoverageTests
    {
        private readonly ITestOutputHelper _output;
        public ServerSignedRouteCoverageTests(ITestOutputHelper output) => _output = output;

        // "Controller.Action" to why an ordinary avatar may call it although it reaches a signing method.
        private static readonly Dictionary<string, string> SignedByTheCaller = new(StringComparer.Ordinal)
        {
            ["NftController.SendNFTAsync"] = "The action refuses every avatar that is not a Wizard before reading the request.",
            ["OLandController.Fulfil"] = "Delivers only the caller's own order, and only once its payment is verified.",
            ["OLandController.PurchaseOland"] = "The same delivery as Fulfil: the caller's own order, once its payment is verified.",
            ["WalletController.SendTokenAsync"] = "Signs with the caller's own wallet or a key the caller supplies; between two chains it is Wizard only.",
            ["WalletController.TransferBetweenWalletsAsync"] = "The same action as SendTokenAsync.",
            ["WalletTokenController.BurnToken"] = "Signs with a wallet the avatar has proven control of; naming another avatar is Wizard only.",
        };

        private static readonly FieldInfo AllowedTypes =
            typeof(global::AuthorizeAttribute).GetField("_avatarTypes", BindingFlags.Instance | BindingFlags.NonPublic);

        // [NftMint] is the other gate: a Wizard or an active paid plan, limited by NFTManager to what a plan may mint.
        private static bool Gated(MethodInfo action) =>
            action.GetCustomAttributes<NextGenSoftware.OASIS.API.ONODE.WebAPI.Security.NftMintAttribute>(true).Any() ||
            action.GetCustomAttributes<global::AuthorizeAttribute>(true)
                .Concat(action.DeclaringType.GetCustomAttributes<global::AuthorizeAttribute>(true))
                .Any(a => AllowedTypes.GetValue(a) is IList<AvatarType> types && types.Count == 1 && types[0] == AvatarType.Wizard);

        [Fact]
        public void EveryRouteThatCanSignWithTheNodesKeyIsWizardOnlyOrSignedByTheCaller()
        {
            var web = typeof(NftController).Assembly;
            var graph = new ServerSigningCallGraph(web,
                typeof(NextGenSoftware.OASIS.API.ONODE.Core.Managers.NFTManager).Assembly,
                typeof(NextGenSoftware.OASIS.API.Core.Managers.WalletManager).Assembly);

            var reaching = web.GetTypes().Where(t => typeof(ControllerBase).IsAssignableFrom(t) && !t.IsAbstract)
                .SelectMany(t => t.GetMethods(BindingFlags.Instance | BindingFlags.Public))
                .Where(m => m.GetCustomAttributes<HttpMethodAttribute>(true).Any())
                .Select(m => (Action: m, Path: graph.PathToSigning(m)))
                .Where(x => x.Path != null)
                .ToList();

            var unmarked = reaching.Where(x => !Gated(x.Action)
                    && !SignedByTheCaller.ContainsKey($"{x.Action.DeclaringType.Name}.{x.Action.Name}"))
                .Select(x => $"{x.Action.DeclaringType.Name}.{x.Action.Name}: {x.Path}")
                .OrderBy(x => x).ToList();
            foreach (var line in unmarked) _output.WriteLine(line);

            Assert.NotEmpty(reaching);
            Assert.True(unmarked.Count == 0, "Routes that can sign with the node's key and are not Wizard-only:\n" + string.Join("\n", unmarked));
            var stale = SignedByTheCaller.Keys.Except(reaching.Select(x => $"{x.Action.DeclaringType.Name}.{x.Action.Name}")).ToList();
            Assert.True(stale.Count == 0, "Listed routes that no longer reach a signing method: " + string.Join(", ", stale));
        }
    }
}
