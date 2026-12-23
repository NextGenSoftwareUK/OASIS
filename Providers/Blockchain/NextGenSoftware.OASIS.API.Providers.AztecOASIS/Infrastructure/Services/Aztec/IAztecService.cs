using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Providers.AztecOASIS.Models;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.AztecOASIS.Infrastructure.Services.Aztec
{
    public interface IAztecService
    {
        Task<PrivateNote> CreatePrivateNoteAsync(decimal value, string ownerPublicKey, string metadata = null);
        Task<AztecProof> GenerateProofAsync(string proofType, object payload);
        Task<AztecTransaction> SubmitProofAsync(AztecProof proof);
        Task<PrivateNote> NullifyNoteAsync(string noteId, AztecProof proof);
    }
}

