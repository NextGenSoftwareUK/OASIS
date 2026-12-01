using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.Providers.TRONOASIS.TestHarness
{
	class Program
	{
		static async Task Main(string[] args)
		{
			var localRpc = Environment.GetEnvironmentVariable("OASIS_LOCAL_TRON_RPC");
			if (!string.IsNullOrWhiteSpace(localRpc))
			{
				// A throwaway private network: deploy the storage contract with its well-known funded key, then round trip.
				var fullNode = new Uri(Environment.GetEnvironmentVariable("OASIS_LOCAL_TRON_FULL_GRPC"));
				var solidityNode = new Uri(Environment.GetEnvironmentVariable("OASIS_LOCAL_TRON_SOLIDITY_GRPC"));
				var genesis = Environment.GetEnvironmentVariable("OASIS_LOCAL_TRON_GENESIS");
				var signer = Environment.GetEnvironmentVariable("OASIS_TRON_STORAGE_PRIVATE_KEY");
				var owner = new TronNet.TronECKey(signer, TronNet.TronNetwork.MainNet).GetPublicAddress();
				using var timeout = new System.Threading.CancellationTokenSource(TimeSpan.FromMinutes(2));
				await using var runtime = new global::NextGenSoftware.OASIS.API.Providers.TRONOASIS.TronSdkRuntime(fullNode, solidityNode, genesis,
					contractFeeLimitSun: 1000000000);
				await runtime.NativeTransfers.VerifyNetworkAsync(timeout.Token);
				var bytecode = Convert.FromHexString((await System.IO.File.ReadAllTextAsync(
					Environment.GetEnvironmentVariable("OASIS_LOCAL_TRON_BYTECODE"), timeout.Token)).Trim());
				var deployment = await runtime.NativeTransfers.DeployBytecodeAsync(owner, bytecode, signer, timeout.Token);
				var provider = new TRONOASIS(localRpc, "local", Environment.GetEnvironmentVariable("OASIS_LOCAL_TRON_CHAIN_ID"),
					fullNodeGrpcEndpoint: fullNode.AbsoluteUri, solidityNodeGrpcEndpoint: solidityNode.AbsoluteUri,
					genesisBlockId: genesis, storageContractAddress: deployment.ContractAddress, storageOwnerAddress: owner,
					contractFeeLimitSun: 1000000000);
				await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RoundTripAsync(provider);
				return;
			}

			Console.WriteLine("NEXTGEN SOFTWARE TRONOASIS TEST HARNESS");
			Console.WriteLine("");

			var tron = new TRONOASIS();
			tron.ActivateProvider();

			// Test basic provider functionality
			Console.WriteLine("Testing TRON provider activation...");
			var activateResult = await tron.ActivateProviderAsync();
			Console.WriteLine($"Activation: {(activateResult.IsError ? activateResult.Message : "Success")}");

			// Test holon operations (currently not supported)
			var holon = new Holon
			{
				Id = Guid.NewGuid(),
				Name = "Test Holon",
				Description = "Created from TRON TestHarness",
				MetaData = new Dictionary<string, object> { { "env", "harness" }, { "component", "tron" } }
			};

			var saveHolon = await tron.SaveHolonAsync(holon);
			Console.WriteLine($"SaveHolon: {(saveHolon.IsError ? saveHolon.Message : saveHolon.Result?.Id.ToString())}");

			var allHolons = await tron.LoadAllHolonsAsync();
			Console.WriteLine($"LoadAllHolons: {(allHolons.IsError ? allHolons.Message : $"Count: {allHolons.Result?.Count() ?? 0}")}");

			// Test metadata search (currently not supported)
			var metaHolons = await tron.LoadHolonsByMetaDataAsync("env", "harness");
			Console.WriteLine($"LoadHolonsByMetaData: {(metaHolons.IsError ? metaHolons.Message : $"Count: {metaHolons.Result?.Count() ?? 0}")}");

			// Test export functionality (currently not supported)
			var exportAll = await tron.ExportAllAsync();
			Console.WriteLine($"ExportAll: {(exportAll.IsError ? exportAll.Message : $"Count: {exportAll.Result?.Count() ?? 0}")}");

			// Network operations (GetPlayersNearMe not on this provider)

			tron.DeActivateProvider();
			Console.WriteLine("TRON TestHarness completed!");
		}
	}
}