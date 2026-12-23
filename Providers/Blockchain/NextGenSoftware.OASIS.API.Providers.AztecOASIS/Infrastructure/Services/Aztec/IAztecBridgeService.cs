using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Providers.AztecOASIS.Models;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.AztecOASIS.Infrastructure.Services.Aztec
{
    public interface IAztecBridgeService
    {
        Task<AztecTransaction> WithdrawToZcashAsync(PrivateNote note, AztecProof proof, string destinationAddress);
        Task<AztecTransaction> SyncBridgeEventAsync(string eventId);
        /// <summary>Creates an account with the Aztec wallet program.</summary>
        Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync(CancellationToken token = default);
        /// <summary>Restores an account from its secret key.</summary>
        Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase, CancellationToken token = default);
    }
}

