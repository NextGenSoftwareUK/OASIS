using System;
using System.Collections.Generic;
using System.Threading;
using System.Threading.Tasks;
using System.Text;
using System.Text.Json;
using System.Linq;
using System.Numerics;
using NextGenSoftware.OASIS.API.Core;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces.STAR;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.GeoSpatialNFT;
using NextGenSoftware.OASIS.API.Core.Interfaces.Search;
using NextGenSoftware.OASIS.API.Core.Objects.Search;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.DTOs;
using NextGenSoftware.OASIS.API.Core.Managers.Bridge.Enums;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using static NextGenSoftware.Utilities.KeyHelper;
using NextGenSoftware.OASIS.API.Core.Objects.Wallets.Response;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using System.Net.Http;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.Core.Objects.Wallet.Responses;
using NextGenSoftware.OASIS.API.Core.Interfaces.Wallet.Response;
using Nethereum.Web3;
using Nethereum.Web3.Accounts;

namespace NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS
{
    public partial class ChainLinkOASIS
    {
        public override OASISResult<IHolon> DeleteHolon(Guid id) => _store != null ? _store.DeleteHolon(id) : NoRecordStore<IHolon>();

        public override async Task<OASISResult<IHolon>> DeleteHolonAsync(string providerKey) { if (_store != null) return await _store.DeleteHolonAsync(providerKey); await Task.CompletedTask; return NoRecordStore<IHolon>(); }

        public override OASISResult<IHolon> DeleteHolon(string providerKey) => _store != null ? _store.DeleteHolon(providerKey) : NoRecordStore<IHolon>();

        public override async Task<OASISResult<ISearchResults>> SearchAsync(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0) { if (_store != null) return await _store.SearchAsync(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version); await Task.CompletedTask; return NoRecordStore<ISearchResults>(); }

        public override OASISResult<ISearchResults> Search(ISearchParams searchParams, bool loadChildren = true, bool recursive = true, int maxChildDepth = 0, bool continueOnError = true, int version = 0) => _store != null ? _store.Search(searchParams, loadChildren, recursive, maxChildDepth, continueOnError, version) : NoRecordStore<ISearchResults>();

        public override async Task<OASISResult<bool>> ImportAsync(IEnumerable<IHolon> holons) { if (_store != null) return await _store.ImportAsync(holons); await Task.CompletedTask; return NoRecordStore<bool>(); }

        public override OASISResult<bool> Import(IEnumerable<IHolon> holons) => _store != null ? _store.Import(holons) : NoRecordStore<bool>();

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByIdAsync(Guid avatarId, int version = 0) { if (_store != null) return await _store.ExportAllDataForAvatarByIdAsync(avatarId, version); await Task.CompletedTask; return NoRecordStore<IEnumerable<IHolon>>(); }

        public override OASISResult<IEnumerable<IHolon>> ExportAllDataForAvatarById(Guid avatarId, int version = 0) => _store != null ? _store.ExportAllDataForAvatarById(avatarId, version) : NoRecordStore<IEnumerable<IHolon>>();

        public override async Task<OASISResult<IEnumerable<IHolon>>> ExportAllDataForAvatarByUsernameAsync(string avatarUsername, int version = 0) { if (_store != null) return await _store.ExportAllDataForAvatarByUsernameAsync(avatarUsername, version); await Task.CompletedTask; return NoRecordStore<IEnumerable<IHolon>>(); }

    }
}
