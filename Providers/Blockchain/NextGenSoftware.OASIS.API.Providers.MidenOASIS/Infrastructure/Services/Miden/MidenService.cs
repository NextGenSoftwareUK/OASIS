using System;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Providers.MidenOASIS.Models;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.Providers.MidenOASIS.Infrastructure.Services.Miden
{
    public class MidenService : IMidenService
    {
        private readonly MidenAPIClient _apiClient;
        private const string BRIDGE_PROGRAM_HASH = "bridge_program_hash";

        public MidenService(MidenAPIClient apiClient)
        {
            _apiClient = apiClient;
        }

        public async Task<PrivateNote> CreatePrivateNoteAsync(decimal value, string ownerPublicKey, string assetId = null, string metadata = null)
        {
            var payload = new
            {
                value = value,
                owner = ownerPublicKey,
                assetId = assetId ?? "ZEC", // Default to ZEC for bridge
                metadata = metadata
            };

            var response = await _apiClient.PostAsync<PrivateNote>("/notes", payload);
            if (response.IsError)
            {
                throw new Exception($"Miden note creation failed: {response.Message}");
            }

            response.Result.CreatedAt = DateTime.UtcNow;
            response.Result.Status = "created";
            return response.Result;
        }

        public async Task<STARKProof> GenerateSTARKProofAsync(string programHash, object inputs, object outputs)
        {
            var request = new
            {
                programHash = programHash ?? BRIDGE_PROGRAM_HASH,
                inputs = inputs,
                outputs = outputs
            };

            var response = await _apiClient.PostAsync<STARKProof>("/proofs/stark", request);
            if (response.IsError)
            {
                throw new Exception($"Miden STARK proof generation failed: {response.Message}");
            }

            response.Result.CreatedAt = DateTime.UtcNow;
            response.Result.ProofType = "STARK";
            return response.Result;
        }

        public async Task<bool> VerifySTARKProofAsync(STARKProof proof)
        {
            var payload = new
            {
                proofData = proof.ProofData,
                publicInputs = proof.PublicInputs,
                programHash = proof.ProgramHash
            };

            var response = await _apiClient.PostAsync<dynamic>("/proofs/stark/verify", payload);
            if (response.IsError)
            {
                return false;
            }

            return response.Result?.verified == true;
        }

        public async Task<PrivateNote> NullifyNoteAsync(string noteId, STARKProof proof)
        {
            var payload = new
            {
                noteId = noteId,
                proof = new
                {
                    proofData = proof.ProofData,
                    publicInputs = proof.PublicInputs,
                    programHash = proof.ProgramHash
                }
            };

            var response = await _apiClient.PostAsync<PrivateNote>($"/notes/{noteId}/nullify", payload);
            if (response.IsError)
            {
                throw new Exception($"Miden note nullification failed: {response.Message}");
            }

            response.Result.Status = "nullified";
            response.Result.CreatedAt = DateTime.UtcNow;
            return response.Result;
        }

        public async Task<OASISResult<decimal>> GetAccountBalanceAsync(string accountAddress)
        {
            var result = new OASISResult<decimal>();
            try
            {
                var response = await _apiClient.GetAsync<dynamic>($"/accounts/{accountAddress}/balance");
                if (response.IsError)
                {
                    result.IsError = true;
                    result.Message = response.Message;
                    return result;
                }
                result.Result = (decimal)(response.Result?.balance ?? 0);
                result.IsError = false;
                result.Message = "Balance retrieved successfully";
            }
            catch (Exception ex)
            {
                result.IsError = true;
                result.Message = ex.Message;
                result.Exception = ex;
            }
            return result;
        }

        public async Task<OASISResult<(string PublicKey, string PrivateKey, string SeedPhrase)>> CreateAccountAsync()
        {
            var result = new OASISResult<(string, string, string)>();
            try
            {
                var response = await _apiClient.PostAsync<dynamic>("/accounts", new { });
                if (response.IsError)
                {
                    result.IsError = true;
                    result.Message = response.Message;
                    return result;
                }
                string pub = response.Result?.publicKey?.ToString() ?? string.Empty;
                string priv = response.Result?.privateKey?.ToString() ?? string.Empty;
                string seed = response.Result?.seedPhrase?.ToString() ?? string.Empty;
                result.Result = (pub, priv, seed);
                result.IsError = false;
                result.Message = "Miden account created successfully";
            }
            catch (Exception ex)
            {
                result.IsError = true;
                result.Message = ex.Message;
                result.Exception = ex;
            }
            return result;
        }

        public async Task<OASISResult<(string PublicKey, string PrivateKey)>> RestoreAccountAsync(string seedPhrase)
        {
            var result = new OASISResult<(string, string)>();
            try
            {
                var response = await _apiClient.PostAsync<dynamic>("/accounts/restore", new { seedPhrase });
                if (response.IsError)
                {
                    result.IsError = true;
                    result.Message = response.Message;
                    return result;
                }
                string pub = response.Result?.publicKey?.ToString() ?? string.Empty;
                string priv = response.Result?.privateKey?.ToString() ?? string.Empty;
                result.Result = (pub, priv);
                result.IsError = false;
                result.Message = "Miden account restored successfully";
            }
            catch (Exception ex)
            {
                result.IsError = true;
                result.Message = ex.Message;
                result.Exception = ex;
            }
            return result;
        }

    }
}

