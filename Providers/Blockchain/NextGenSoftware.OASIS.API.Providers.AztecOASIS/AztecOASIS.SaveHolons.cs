using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.OASIS.API.Core.Interfaces.Avatar;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Utilities;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects;
using NextGenSoftware.OASIS.API.Core.Objects.Avatar;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Providers.AztecOASIS.Infrastructure.Services.Aztec;
using NextGenSoftware.OASIS.API.Providers.AztecOASIS.Models;
using Nethereum.Signer;
using Nethereum.Hex.HexConvertors.Extensions;
using System.Linq;

namespace NextGenSoftware.OASIS.API.Providers.AztecOASIS
{
    public partial class AztecOASIS
    {
        // A token transfer on Aztec is a transaction signed by the owner's account contract. OASIS holds no Aztec account key, so every
        // operation that would move tokens refuses. Creating a private note alone moves nothing.
        internal const string UnsupportedReason = "OASIS cannot sign for an Aztec account yet.";

        private static OASISResult<T> Unsupported<T>(string operation) => UnsupportedProviderOperation.Refuse<T>(nameof(AztecOASIS), operation, UnsupportedReason);

        private static OASISResult<BridgeTransactionResponse> UnsupportedBridge(string operation) => UnsupportedProviderOperation.RefuseBridge(nameof(AztecOASIS), operation, UnsupportedReason);

        public OASISResult<ITransactionResponse> SendToken(ISendWeb3TokenRequest request) => Unsupported<ITransactionResponse>("send a token");

        public Task<OASISResult<ITransactionResponse>> SendTokenAsync(ISendWeb3TokenRequest request) => Task.FromResult(SendToken(request));

        public OASISResult<ITransactionResponse> MintToken(IMintWeb3TokenRequest request) => Unsupported<ITransactionResponse>("mint a token");

        public Task<OASISResult<ITransactionResponse>> MintTokenAsync(IMintWeb3TokenRequest request) => Task.FromResult(MintToken(request));
    }
}
