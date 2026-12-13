using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.EOSIOOASIS.Infrastructure.Repository
{
    public interface IEosTransferRepository
    {
        /// <summary>Transfers signed by <paramref name="fromPrivateKey"/> with <paramref name="fromAccountName"/> as the actor.
        /// A transfer without the sender's own key is refused; the server account never signs.</summary>
        Task<OASISResult<ITransactionResponse>> TransferEosToken(string fromAccountName, string fromPrivateKey, string toAccountName, decimal amount);
        Task<OASISResult<ITransactionResponse>> TransferEosNft(string fromAccountName, string fromPrivateKey, string toAccountName, decimal amount, string nftSymbol);
    }
}