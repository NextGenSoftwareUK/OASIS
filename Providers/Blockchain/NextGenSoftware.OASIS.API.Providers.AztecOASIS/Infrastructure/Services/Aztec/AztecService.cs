using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Providers.AztecOASIS.Models;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.AztecOASIS.Infrastructure.Services.Aztec
{
    public class AztecService : IAztecService
    {
        private readonly AztecAPIClient _apiClient;
        private readonly string _stablecoinContractAddress;

        public AztecService(AztecAPIClient apiClient, string stablecoinContractAddress = "")
        {
            _apiClient = apiClient;
            _stablecoinContractAddress = stablecoinContractAddress ?? "";
        }

        public async Task<PrivateNote> CreatePrivateNoteAsync(decimal value, string ownerPublicKey, string metadata = null)
        {
            var payload = new
            {
                value = value,
                owner = ownerPublicKey,
                metadata = metadata
            };

            var response = await _apiClient.PostAsync<PrivateNote>("/notes", payload);
            if (response.IsError)
            {
                throw new Exception($"Aztec note creation failed: {response.Message}");
            }

            response.Result.CreatedAt = DateTime.UtcNow;
            response.Result.Status = "created";
            return response.Result;
        }

        public async Task<AztecProof> GenerateProofAsync(string proofType, object payload)
        {
            var request = new
            {
                type = proofType,
                payload = payload
            };

            var response = await _apiClient.PostAsync<AztecProof>("/proofs", request);
            if (response.IsError)
            {
                throw new Exception($"Aztec proof generation failed: {response.Message}");
            }

            response.Result.CreatedAt = DateTime.UtcNow;
            return response.Result;
        }

        public async Task<AztecTransaction> SubmitProofAsync(AztecProof proof)
        {
            var payload = new
            {
                type = proof.ProofType,
                data = proof.ProofData,
                publicInputs = proof.PublicInputs
            };

            var response = await _apiClient.PostAsync<AztecTransaction>("/transactions", payload);
            if (response.IsError)
            {
                throw new Exception($"Aztec transaction submission failed: {response.Message}");
            }

            response.Result.CreatedAt = DateTime.UtcNow;
            response.Result.ProofType = proof.ProofType;
            return response.Result;
        }

        public async Task<PrivateNote> NullifyNoteAsync(string noteId, AztecProof proof)
        {
            var payload = new
            {
                noteId = noteId,
                proof = new
                {
                    type = proof.ProofType,
                    data = proof.ProofData,
                    publicInputs = proof.PublicInputs
                }
            };

            var response = await _apiClient.PostAsync<PrivateNote>($"/notes/{noteId}/nullify", payload);
            if (response.IsError)
            {
                throw new Exception($"Aztec note nullification failed: {response.Message}");
            }

            response.Result.Status = "nullified";
            response.Result.CreatedAt = DateTime.UtcNow;
            return response.Result;
        }

    }
}

