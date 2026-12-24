using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Providers.TestSupport;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.ElrondOASIS.UnitTests
{
    /// <summary>OASIS signs no MultiversX transfer, so nothing that moves EGLD, tokens or NFTs may report success or reach the gateway.</summary>
    public class ElrondTransferTests
    {
        private const string Reply = "{\"txHash\":\"tx-1\",\"nonce\":0,\"data\":{\"txHash\":\"tx-1\",\"balance\":\"9000000000000000000\"}}";

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task TokenAndBridgeTransfersAreRefused(bool activated)
        {
            using var gateway = new RecordingEndpoint(Reply);
            IOASISBlockchainStorageProvider provider = new ElrondOASIS(gateway.Url, "testnet", "T") { IsProviderActivated = activated };
            var outcomes = await UnsupportedTransferChecks.TokenCalls(provider);
            outcomes.AddRange(await UnsupportedTransferChecks.BridgeCalls(provider));
            Assert.Equal("", UnsupportedTransferChecks.Problems("ElrondOASIS", outcomes, gateway.Requests.Count));
        }

        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task NftTransfersAreRefused(bool activated)
        {
            using var gateway = new RecordingEndpoint(Reply);
            var provider = new ElrondOASIS(gateway.Url, "testnet", "T") { IsProviderActivated = activated };
            Assert.Equal("", UnsupportedTransferChecks.Problems("ElrondOASIS", await UnsupportedTransferChecks.NftCalls(provider), gateway.Requests.Count));
        }

        [Fact]
        public async Task PaymentsAreRefusedHoweverThePeopleAreNamed()
        {
            using var gateway = new RecordingEndpoint(Reply);
            var provider = new ElrondOASIS(gateway.Url, "testnet", "T") { IsProviderActivated = true };
            Guid from = Guid.NewGuid(), to = Guid.NewGuid();
            Assert.Equal("", UnsupportedTransferChecks.Problems("ElrondOASIS",
            [
                UnsupportedTransferChecks.Read("by address", await provider.SendTransactionAsync("sender", "receiver", 1m, "memo")),
                UnsupportedTransferChecks.Read("by address (sync)", provider.SendTransaction("sender", "receiver", 1m, "memo")),
                UnsupportedTransferChecks.Read("by id", await provider.SendTransactionByIdAsync(from, to, 1m)),
                UnsupportedTransferChecks.Read("by id with a token", await provider.SendTransactionByIdAsync(from, to, 1m, "TOKEN")),
                UnsupportedTransferChecks.Read("by username", await provider.SendTransactionByUsernameAsync("from", "to", 1m)),
                UnsupportedTransferChecks.Read("by username with a token", await provider.SendTransactionByUsernameAsync("from", "to", 1m, "TOKEN")),
                UnsupportedTransferChecks.Read("by email", await provider.SendTransactionByEmailAsync("from@example.com", "to@example.com", 1m)),
                UnsupportedTransferChecks.Read("by email with a token", await provider.SendTransactionByEmailAsync("from@example.com", "to@example.com", 1m, "TOKEN")),
                UnsupportedTransferChecks.Read("by default wallet", await provider.SendTransactionByDefaultWalletAsync(from, to, 1m))
            ], gateway.Requests.Count));
        }

        [Theory]
        [InlineData("success", BridgeTransactionStatus.Completed)]
        [InlineData("pending", BridgeTransactionStatus.Pending)]
        [InlineData("fail", BridgeTransactionStatus.Failed)]
        public async Task TheStatusIsTheOutcomeOnEveryShard(string outcome, BridgeTransactionStatus expected)
        {
            // The plain route says "success" once the sender's shard has handled the transaction, whatever happens on the receiver's.
            using var gateway = new RecordingEndpoint((path, _) => path.EndsWith("/process-status", StringComparison.Ordinal)
                ? $"{{\"data\":{{\"reason\":\"\",\"status\":\"{outcome}\"}},\"error\":\"\",\"code\":\"successful\"}}"
                : "{\"data\":{\"transaction\":{\"status\":\"success\"}},\"error\":\"\",\"code\":\"successful\"}");
            var status = await new ElrondOASIS(gateway.Url, "testnet", "T") { IsProviderActivated = true }.GetTransactionStatusAsync("abc123");
            Assert.False(status.IsError, status.Message);
            Assert.Equal(expected, status.Result);
        }

        [Theory]
        [InlineData("{\"data\":{\"reason\":\"\",\"status\":\"unknown\"},\"error\":\"\",\"code\":\"successful\"}", true)]
        [InlineData("{\"data\":null,\"error\":\"internal error\",\"code\":\"internal_issue\"}", true)]
        [InlineData("{\"data\":null,\"error\":\"transaction not found\",\"code\":\"internal_issue\"}", false)]
        public async Task AnUnclearAnswerIsNeverACompletedTransaction(string answer, bool isError)
        {
            using var gateway = new RecordingEndpoint(answer);
            var status = await new ElrondOASIS(gateway.Url, "testnet", "T") { IsProviderActivated = true }.GetTransactionStatusAsync("abc123");
            Assert.Equal(isError, status.IsError);
            Assert.Equal(BridgeTransactionStatus.NotFound, status.Result);
        }
    }
}
