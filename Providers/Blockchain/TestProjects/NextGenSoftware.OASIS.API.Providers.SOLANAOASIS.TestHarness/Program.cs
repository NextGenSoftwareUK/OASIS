using NextGenSoftware.OASIS.API.Core.Holons;
namespace NextGenSoftware.OASIS.API.Providers.SOLANAOASIS.TestHarness;

internal static class TestData
{
    public const string HostUri = "https://api.devnet.solana.com";

    // The devnet wallet comes from the environment, the same variables the local round-trip path and the
    // provider test-harness workflow use: SOLANA_PRIVATE_KEY (base58 64-byte secret key) and SOLANA_PUBLIC_KEY
    // (base58). No key is kept in source.
    public static PublicKey PublicKey => new(RequiredEnvironmentValue("SOLANA_PUBLIC_KEY"));
    public static PrivateKey PrivateKey => new(RequiredEnvironmentValue("SOLANA_PRIVATE_KEY"));

    private static string RequiredEnvironmentValue(string name)
    {
        string value = Environment.GetEnvironmentVariable(name);
        if (string.IsNullOrWhiteSpace(value))
            throw new InvalidOperationException($"Set {name} to the devnet test wallet before running the Solana test harness.");
        return value;
    }
}

internal static class Program
{
    private static void WriteWithTime(ConsoleColor color, string message)
    {
        Console.ForegroundColor = color;
        Console.Write($"[{DateTime.Now:HH:mm:ss}] ");
        Console.ResetColor();
        Console.WriteLine(message);
    }

    private static void WriteSuccess(string message) => WriteWithTime(ConsoleColor.Green, message);
    private static void WriteError(string message) => WriteWithTime(ConsoleColor.Red, message);
    private static void WriteInfo(string message) => WriteWithTime(ConsoleColor.Cyan, message);

    private static void WriteColored(string label, string value, ConsoleColor color)
    {
        Console.ForegroundColor = color;
        Console.Write($"[{DateTime.Now:HH:mm:ss}] {label}: ");
        Console.ResetColor();
        Console.WriteLine(string.IsNullOrWhiteSpace(value) ? "<empty>" : value);
    }


    private static async Task Run_LoadNftAsync()
    {
        const string address = "46SPSK3KbLUVmwPbqbx1PiC6hpqSpBqe5GUeUzsfmZVN";

        SolanaOASIS solanaOasis = new(TestData.HostUri, TestData.PrivateKey.Key, TestData.PublicKey.Key);
        WriteInfo("Activating Solana provider...");
        await solanaOasis.ActivateProviderAsync();

        WriteInfo($"Loading NFT metadata for address: {address} ...");
        OASISResult<IWeb3NFT> response = await solanaOasis.LoadOnChainNFTDataAsync(address);

        if (response.IsError)
        {
            WriteError($"Error loading NFT: {response.Message}");
            return;
        }

        IWeb3NFT result = response.Result;

        WriteColored("Title", result.Title, ConsoleColor.Green);
        WriteColored("Symbol", result.Symbol, ConsoleColor.Cyan);
        WriteColored("SellerFeeBasisPoints", result.SellerFeeBasisPoints.ToString(), ConsoleColor.Magenta);
        WriteColored("URL", result.JSONMetaDataURL, ConsoleColor.Blue);
        WriteColored("OnChainProvider", result.OnChainProvider?.Value.ToString(), ConsoleColor.DarkGreen);
        WriteColored("OffChainProvider", result.OffChainProvider?.Value.ToString(), ConsoleColor.DarkYellow);

        WriteSuccess("LoadNftAsync completed successfully.");
        WriteInfo("Deactivating Solana provider...");
        await solanaOasis.DeActivateProviderAsync();
    }

    private static async Task Run_SaveAndLoadAvatar()
    {
        SolanaOASIS solanaOasis = new(TestData.HostUri, TestData.PrivateKey.Key, TestData.PublicKey.Key);
        WriteInfo("Activating Solana provider...");
        await solanaOasis.ActivateProviderAsync();

        WriteInfo("Saving Avatar...");
        var saveAvatarResult = await solanaOasis.SaveAvatarAsync(new Avatar()
        {
            Username = "@bob",
            Password = "P@ssw0rd!",
            Email = "bob@mail.ru",
            Id = Guid.NewGuid(),
            AvatarId = Guid.NewGuid()
        });

        if (saveAvatarResult.IsError)
        {
            WriteError($"SaveAvatarAsync Error: {saveAvatarResult.Message}");
            return;
        }

        WriteSuccess("Avatar saved successfully.");
        await Task.Delay(5000);

        WriteInfo("Loading Avatar by provider key...");
        var transactionHashProviderKey = saveAvatarResult.Result.ProviderUniqueStorageKey[ProviderType.SolanaOASIS];
        var loadAvatarResult = await solanaOasis.LoadAvatarByProviderKeyAsync(transactionHashProviderKey);

        if (loadAvatarResult.IsError)
        {
            WriteError($"LoadAvatarByProviderKeyAsync Error: {loadAvatarResult.Message}");
            return;
        }

        WriteSuccess($"Avatar Username: {loadAvatarResult.Result.Username}");
        WriteSuccess($"Avatar Email: {loadAvatarResult.Result.Email}");
        WriteSuccess($"Avatar Id: {loadAvatarResult.Result.Id}");
        WriteSuccess($"Avatar AvatarId: {loadAvatarResult.Result.AvatarId}");

        WriteInfo("Deactivating Solana provider...");
        await solanaOasis.DeActivateProviderAsync();
    }

    private static async Task Run_MintNFTAsync()
    {
        SolanaOASIS solanaOasis = new(TestData.HostUri, TestData.PrivateKey.Key, TestData.PublicKey.Key);

        WriteInfo("Activating Solana provider...");
        await solanaOasis.ActivateProviderAsync();

        MintWeb3NFTRequest mintNftRequest = new MintWeb3NFTRequest()
        {
            JSONMetaDataURL = "https://example.com/metadata.json-#1",
            Title = "Test data for LoadNft #1",
            Symbol = "LOADNFT!#1",
        };

        WriteInfo($"Minting NFT: {mintNftRequest.Title}...");
        OASISResult<IWeb3NFTTransactionResponse> mintNftResult = await solanaOasis.MintNFTAsync(mintNftRequest);
        if (mintNftResult.IsError)
        {
            WriteError($"MintNFTAsync Error: {mintNftResult.Message}");
            return;
        }

        WriteSuccess($"Result:{mintNftResult.Result.TransactionResult}");
        WriteSuccess("MintNFTAsync completed successfully.");
        WriteInfo("Deactivating Solana provider...");
        await solanaOasis.DeActivateProviderAsync();
    }

    /// <summary>
    /// Sends an NFT from one wallet to another on the Solana network.
    ///
    /// Input (NFTWalletTransactionRequest):
    /// - FromWalletAddress: public key of the sender's wallet. This wallet must own the NFT being sent and must match the active Oasis account signing the transaction.
    /// - ToWalletAddress: public key of the recipient's wallet.
    /// - TokenAddress: the token (mint) address of the NFT to be transferred.
    /// - Amount: number of NFTs to transfer (usually 1 for unique tokens).
    ///
    /// The method checks if the recipient’s associated token account exists and creates it if necessary.
    /// It handles transaction errors and returns clear error messages when something goes wrong.
    ///
    /// See the example usage in Run_SendNFTAsync where FromWalletAddress matches the Oasis account.
    /// </summary>
    private static async Task Run_SendNFTAsync()
    {
        SolanaOASIS solanaOasis = new(TestData.HostUri, TestData.PrivateKey.Key, TestData.PublicKey.Key);

        WriteInfo("Activating Solana provider...");
        await solanaOasis.ActivateProviderAsync();


        // Before using, update with new data!
        SendWeb3NFTRequest request = new SendWeb3NFTRequest()
        {
            FromWalletAddress = TestData.PublicKey.Key,
            TokenAddress = "13V6P1dJ3femi13d3gTEot6G6VpR9VHPS6SY8GzvDZPL",
            Amount = 1,
            ToWalletAddress = "FXD4ebDGGDG3L345MD2DYRQ4rxhuswJFZ1o3EASsQxhS"
        };

        OASISResult<IWeb3NFTTransactionResponse> response = await solanaOasis.SendNFTAsync(request);

        if (response.IsError)
        {
            WriteError($"SendNFTAsync Error: {response.Message}");
            return;
        }

        WriteSuccess($"Result:{response.Result.TransactionResult}");
        WriteSuccess("SendNFTAsync completed successfully.");
        WriteInfo("Deactivating Solana provider...");
        await solanaOasis.DeActivateProviderAsync();
    }

    // The NFT bridge routes cannot sign or address a transfer yet, so they must refuse before any chain call.
    private static async Task Run_NftBridgeRefusalAsync()
    {
        var provider = new SolanaOASIS(TestData.HostUri, "", "");
        var result = await provider.DepositNFTAsync("mint", "1", "recipient");
        if (!result.IsError || result.ErrorCode != "SOLANA_NFT_BRIDGE_UNSUPPORTED")
            throw new InvalidOperationException("The Solana NFT bridge deposit did not refuse.");
        WriteSuccess(result.Message);
    }

    private static async Task Main()
    {
        await Run_NftBridgeRefusalAsync();

        var localRpc = Environment.GetEnvironmentVariable("OASIS_LOCAL_SOLANA_RPC");
        if (!string.IsNullOrWhiteSpace(localRpc))
        {
            await global::NextGenSoftware.OASIS.Providers.TestHarnessSupport.LocalChainRoundTrip.RoundTripAsync(
                    new SolanaOASIS(localRpc, Environment.GetEnvironmentVariable("SOLANA_PRIVATE_KEY"),
                        Environment.GetEnvironmentVariable("SOLANA_PUBLIC_KEY")));
            return;
        }

        WriteInfo("=== Starting SolanaOASIS Test Harness ===");


        await Run_MintNFTAsync();
        //await Run_LoadNftAsync();
        //await Run_SendNFTAsync();

        // await Run_SaveAndLoadAvatar();

        WriteInfo("=== Test Harness finished ===");
    }
}