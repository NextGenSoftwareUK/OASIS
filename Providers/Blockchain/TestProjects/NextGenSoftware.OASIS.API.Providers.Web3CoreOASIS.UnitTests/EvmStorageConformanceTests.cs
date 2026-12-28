using System.Numerics;
using System.Text.Json;
using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.OASISBootLoader;
using NextGenSoftware.OASIS.Providers.TestSupport;

namespace NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.UnitTests;

// Opt-in breadth binding. The same canonical suite, shipping V2 factories, no new contracts or routing work.
[TestClass,DoNotParallelize]
public class EvmStorageConformanceTests
{
    [DataTestMethod]
    [DataRow("Web3CoreOASIS",false)] [DataRow("Web3CoreOASIS",true)]
    [DataRow("EthereumOASIS",false)] [DataRow("EthereumOASIS",true)]
    [DataRow("ArbitrumOASIS",false)] [DataRow("ArbitrumOASIS",true)]
    [DataRow("PolygonOASIS",false)] [DataRow("PolygonOASIS",true)]
    [DataRow("OptimismOASIS",false)] [DataRow("OptimismOASIS",true)]
    [DataRow("BaseOASIS",false)] [DataRow("BaseOASIS",true)]
    [DataRow("LineaOASIS",false)] [DataRow("LineaOASIS",true)]
    [DataRow("ScrollOASIS",false)] [DataRow("ScrollOASIS",true)]
    [DataRow("zkSyncOASIS",false)] [DataRow("zkSyncOASIS",true)]
    [DataRow("AbstractOASIS",false)] [DataRow("AbstractOASIS",true)]
    [DataRow("BerachainOASIS",false)] [DataRow("BerachainOASIS",true)]
    [DataRow("FantomOASIS",false)] [DataRow("FantomOASIS",true)]
    [DataRow("MonadOASIS",false)] [DataRow("MonadOASIS",true)]
    [DataRow("RootstockOASIS",false)] [DataRow("RootstockOASIS",true)]
    [DataRow("SeiOASIS",false)] [DataRow("SeiOASIS",true)] [DataRow("FhenixOASIS",false)] [DataRow("FhenixOASIS",true)] [DataRow("BasechainOASIS",false)] [DataRow("BasechainOASIS",true)]
    [DataRow("RoninOASIS",false)] [DataRow("RoninOASIS",true)] [DataRow("ImmutableZkEVMOASIS",false)] [DataRow("ImmutableZkEVMOASIS",true)]
    [DataRow("StoryProtocolOASIS",false)] [DataRow("StoryProtocolOASIS",true)] [DataRow("LitProtocolOASIS",false)] [DataRow("LitProtocolOASIS",true)] [DataRow("BittensorOASIS",false)] [DataRow("BittensorOASIS",true)] [DataRow("EASOASIS",false)] [DataRow("EASOASIS",true)] [DataRow("ChainLinkOASIS",false)] [DataRow("ChainLinkOASIS",true)] [DataRow("ZeroDevOASIS",false)] [DataRow("ZeroDevOASIS",true)] [DataRow("PimlicoOASIS",false)] [DataRow("PimlicoOASIS",true)] [DataRow("BiconomyOASIS",false)] [DataRow("BiconomyOASIS",true)] [DataRow("PolygonIDOASIS",false)] [DataRow("PolygonIDOASIS",true)] [DataRow("XMTPOASIS",false)] [DataRow("XMTPOASIS",true)] [DataRow("OrionProtocolOASIS",false)] [DataRow("OrionProtocolOASIS",true)] [DataRow("GelatoNetworkOASIS",false)] [DataRow("GelatoNetworkOASIS",true)] [DataRow("RitualOASIS",false)] [DataRow("RitualOASIS",true)] [DataRow("ChainlinkFunctionsOASIS",false)] [DataRow("ChainlinkFunctionsOASIS",true)] [DataRow("AnkrOASIS",false)] [DataRow("AnkrOASIS",true)] [DataRow("QuickNodeOASIS",false)] [DataRow("QuickNodeOASIS",true)] [DataRow("EigenLayerOASIS",false)] [DataRow("EigenLayerOASIS",true)] [DataRow("ConnextOASIS",false)] [DataRow("ConnextOASIS",true)] [DataRow("ZkSyncSSOOASIS",false)] [DataRow("ZkSyncSSOOASIS",true)]
    [DataRow("InfuraOASIS",false)] [DataRow("InfuraOASIS",true)]
    public async Task SharedStorageInterfaceAgainstConfiguredLocalEvm(string name,bool sync)
    {
        var root=new DirectoryInfo(AppContext.BaseDirectory);
        while(root!=null&&!Directory.Exists(Path.Combine(root.FullName,"Scripts","TestHosts")))root=root.Parent;
        Assert.IsNotNull(root);
        var work=Path.Combine(root.FullName,"TestResults","ProviderConformanceCurrent",name,sync?"sync":"async");
        Directory.CreateDirectory(work);var reportPath=Path.Combine(work,"report.json");
        Assert.IsFalse(File.Exists(reportPath)||File.Exists(reportPath+".next"),"Preserve previous fixture/report before another run.");
        using var lease=new FileStream(Path.Combine(work,"environment.lock"),FileMode.OpenOrCreate,FileAccess.ReadWrite,FileShare.None);
        async Task Checkpoint(CoreStorageConformance.Report report)
        {
            await using(var file=new FileStream(reportPath+".next",FileMode.CreateNew,FileAccess.Write,FileShare.None))
            {await JsonSerializer.SerializeAsync(file,report);file.Flush(true);}
            File.Move(reportPath+".next",reportPath,overwrite:true);
        }
        IOASISStorageProvider provider;
        try
        {
            static string Read(string variable)=>Environment.GetEnvironmentVariable(variable) is string value&&!string.IsNullOrWhiteSpace(value)
                ? value : throw new InvalidOperationException("Protected local EVM conformance configuration is missing.");
            var endpoint=new Uri(Read("OASIS_EVM_CONFORMANCE_RPC"));
            if(!endpoint.IsLoopback||endpoint.Scheme!="http"||endpoint.Query.Length!=0||endpoint.UserInfo.Length!=0)
                throw new InvalidOperationException("This native binding uses only the retained loopback test EVM, never public/mainnet funds.");
            var chain=BigInteger.Parse(Read("OASIS_EVM_CONFORMANCE_CHAIN_ID"));
            if(chain!=31337&&chain!=1337)throw new InvalidOperationException("Retained local test chain identity required.");
            var key=Read("OASIS_EVM_CONFORMANCE_PRIVATE_KEY");var contract=Environment.GetEnvironmentVariable($"OASIS_EVM_CONFORMANCE_CONTRACT_{name}_{(sync ? "SYNC" : "ASYNC")}") ?? Read("OASIS_EVM_CONFORMANCE_CONTRACT");
            _=Read("OASIS_WEB3CORE_STORAGE_ENCRYPTION_KEY");
            provider=name switch
            {
                // Web3CoreOASIS itself: the shared EVM provider registered under its own provider type (as its test harness builds it).
                "Web3CoreOASIS"=>new NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.Web3CoreOASISBaseProvider(endpoint.AbsoluteUri,key,contract,chain)
                {
                    ProviderName="Web3CoreOASIS",
                    ProviderType=new NextGenSoftware.Utilities.EnumValue<NextGenSoftware.OASIS.API.Core.Enums.ProviderType>(NextGenSoftware.OASIS.API.Core.Enums.ProviderType.Web3CoreOASIS)
                },
                // Web3Core L2 providers: same canonical storage contract, bound to the retained local chain identity.
                "OptimismOASIS"=>new NextGenSoftware.OASIS.API.Providers.OptimismOASIS.OptimismOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "BaseOASIS"=>new NextGenSoftware.OASIS.API.Providers.BaseOASIS.BaseOASIS(endpoint.AbsoluteUri,key,chain,contract),
                "LineaOASIS"=>new NextGenSoftware.OASIS.API.Providers.LineaOASIS.LineaOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "ScrollOASIS"=>new NextGenSoftware.OASIS.API.Providers.ScrollOASIS.ScrollOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "zkSyncOASIS"=>new NextGenSoftware.OASIS.API.Providers.zkSyncOASIS.zkSyncOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "AbstractOASIS"=>new NextGenSoftware.OASIS.API.Providers.AbstractOASIS.AbstractOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "BerachainOASIS"=>new NextGenSoftware.OASIS.API.Providers.BerachainOASIS.BerachainOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "FantomOASIS"=>new NextGenSoftware.OASIS.API.Providers.FantomOASIS.FantomOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "MonadOASIS"=>new NextGenSoftware.OASIS.API.Providers.MonadOASIS.MonadOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "RootstockOASIS"=>new NextGenSoftware.OASIS.API.Providers.RootstockOASIS.RootstockOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "SeiOASIS"=>new NextGenSoftware.OASIS.API.Providers.SeiOASIS.SeiOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "FhenixOASIS"=>new NextGenSoftware.OASIS.API.Providers.FhenixOASIS.FhenixOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "BasechainOASIS"=>new NextGenSoftware.OASIS.API.Providers.BasechainOASIS.BasechainOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "RoninOASIS"=>new NextGenSoftware.OASIS.API.Providers.RoninOASIS.RoninOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "ImmutableZkEVMOASIS"=>new NextGenSoftware.OASIS.API.Providers.ImmutableZkEVMOASIS.ImmutableZkEVMOASIS(endpoint.AbsoluteUri,key,contract,chain),
                "AnkrOASIS"=>new NextGenSoftware.OASIS.API.Providers.AnkrOASIS.AnkrOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "QuickNodeOASIS"=>new NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS.QuickNodeOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "InfuraOASIS"=>new NextGenSoftware.OASIS.API.Providers.InfuraOASIS.InfuraOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "ConnextOASIS"=>new NextGenSoftware.OASIS.API.Providers.ConnextOASIS.ConnextOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "ZkSyncSSOOASIS"=>new NextGenSoftware.OASIS.API.Providers.ZkSyncSSOOASIS.ZkSyncSSOOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "StoryProtocolOASIS"=>new NextGenSoftware.OASIS.API.Providers.StoryProtocolOASIS.StoryProtocolOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "LitProtocolOASIS"=>new NextGenSoftware.OASIS.API.Providers.LitProtocolOASIS.LitProtocolOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "BittensorOASIS"=>new NextGenSoftware.OASIS.API.Providers.BittensorOASIS.BittensorOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "EASOASIS"=>new NextGenSoftware.OASIS.API.Providers.EASOASIS.EASOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "ChainLinkOASIS"=>new NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS.ChainLinkOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "OrionProtocolOASIS"=>new NextGenSoftware.OASIS.API.Providers.OrionProtocolOASIS.OrionProtocolOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "XMTPOASIS"=>new NextGenSoftware.OASIS.API.Providers.XMTPOASIS.XMTPOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "PolygonIDOASIS"=>new NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS.PolygonIDOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "BiconomyOASIS"=>new NextGenSoftware.OASIS.API.Providers.BiconomyOASIS.BiconomyOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "PimlicoOASIS"=>new NextGenSoftware.OASIS.API.Providers.PimlicoOASIS.PimlicoOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "ZeroDevOASIS"=>new NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS.ZeroDevOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "GelatoNetworkOASIS"=>new NextGenSoftware.OASIS.API.Providers.GelatoNetworkOASIS.GelatoNetworkOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "RitualOASIS"=>new NextGenSoftware.OASIS.API.Providers.RitualOASIS.RitualOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "ChainlinkFunctionsOASIS"=>new NextGenSoftware.OASIS.API.Providers.ChainlinkFunctionsOASIS.ChainlinkFunctionsOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                "EigenLayerOASIS"=>new NextGenSoftware.OASIS.API.Providers.EigenLayerOASIS.EigenLayerOASIS().ConfigureEvm(endpoint.AbsoluteUri,key,contract,chain),
                _=>(IOASISStorageProvider?)null
            } ?? (name=="EthereumOASIS"
                ? EthereumProviderFactory.CreateForMode(new EthereumOASISProviderSettings{ConnectionString=endpoint.AbsoluteUri,ChainPrivateKey=key,ContractAddress=contract,ChainId=checked((long)chain)},HyperDriveModes.V2,null!)
                : name=="ArbitrumOASIS"
                ? EvmProviderFactory.CreateArbitrum(new ArbitrumOASISProviderSettings{ConnectionString=endpoint.AbsoluteUri,ChainPrivateKey=key,ContractAddress=contract,ChainId=checked((long)chain)},HyperDriveModes.V2,null!)
                : EvmProviderFactory.CreatePolygon(new PolygonOASISProviderSettings{ConnectionString=endpoint.AbsoluteUri,ChainPrivateKey=key,ContractAddress=contract,ChainId=checked((long)chain)},null!));
        }
        catch(Exception failure)
        {
            await Checkpoint(new CoreStorageConformance.Report{Provider=name,Mode="native",Synchronous=sync,CurrentCase="configuration",FailureType=failure.GetType().FullName!});
            Assert.Fail("Local EVM configuration blocked this binding; no native storage operation was dispatched. See the matrix report.");return;
        }
        // A provider that delegates to the shared EVM client must still report its own activation state.
        var activation=await provider.ActivateProviderAsync();
        Assert.IsFalse(activation.IsError,activation.Message);
        Assert.IsTrue(provider.IsProviderActivated,name+" did not report itself activated.");
        Assert.IsFalse((await provider.DeActivateProviderAsync()).IsError);
        Assert.IsFalse(provider.IsProviderActivated,name+" did not report itself deactivated.");
        var result=await CoreStorageConformance.RunAsync(provider,name,"native",sync,Checkpoint);
        Assert.IsTrue(result.Succeeded,result.CurrentCase+": "+result.FailureType);
        if (EvmHeldOperationsConformance.Providers.Contains(name)) await EvmHeldOperationsConformance.RunAsync(provider, name, sync);
        // These providers reach CQL only through ConfigureEvm, so the same local chain verifies it.
        if (!sync && provider is NextGenSoftware.OASIS.API.Providers.AnkrOASIS.AnkrOASIS ankr)
            await NativeStorageCqlConformance.RunAsync(ankr, Console.Out, CancellationToken.None);
        if (!sync && provider is NextGenSoftware.OASIS.API.Providers.QuickNodeOASIS.QuickNodeOASIS quickNode)
            await NativeStorageCqlConformance.RunAsync(quickNode, Console.Out, CancellationToken.None);
        if (!sync && provider is NextGenSoftware.OASIS.API.Providers.InfuraOASIS.InfuraOASIS infura)
            await NativeStorageCqlConformance.RunAsync(infura, Console.Out, CancellationToken.None);
        if (!sync && provider is NextGenSoftware.OASIS.API.Providers.ZeroDevOASIS.ZeroDevOASIS zeroDev)
            await NativeStorageCqlConformance.RunAsync(zeroDev, Console.Out, CancellationToken.None);
        if (!sync && provider is NextGenSoftware.OASIS.API.Providers.XMTPOASIS.XMTPOASIS xmtp)
            await NativeStorageCqlConformance.RunAsync(xmtp, Console.Out, CancellationToken.None);
        if (!sync && name == "Web3CoreOASIS" && provider is NextGenSoftware.OASIS.API.Providers.Web3CoreOASIS.Web3CoreOASISBaseProvider web3)
            await NativeStorageCqlConformance.RunAsync(web3, Console.Out, CancellationToken.None);
        if (!sync && name == "BasechainOASIS" && provider is NextGenSoftware.OASIS.API.Providers.BasechainOASIS.BasechainOASIS basechain)
            await NativeStorageCqlConformance.RunAsync(basechain, Console.Out, CancellationToken.None);
        var hyperDrive = await NextGenSoftware.OASIS.Providers.TestSupport.HyperDriveFeatureConformance.RunAsync(provider, provider.ProviderType.Value, "native");
        if (!hyperDrive.Succeeded && System.Environment.GetEnvironmentVariable("OASIS_HYPERDRIVE_STRICT") == "1") throw new System.InvalidOperationException($"HyperDrive features: {hyperDrive.CurrentCase}: {hyperDrive.FailureType} {hyperDrive.FailureContract}; {hyperDrive.Passed.Count} checks passed.");
    }
}
