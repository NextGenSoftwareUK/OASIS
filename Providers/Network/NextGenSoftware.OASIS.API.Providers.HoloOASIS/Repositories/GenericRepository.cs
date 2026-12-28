using System;
using System.Threading.Tasks;
using System.Collections.Generic;
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Holochain.HoloNET.Client;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS.Helpers;
using NextGenSoftware.Holochain.HoloNET.ORM.Interfaces;
using NextGenSoftware.Holochain.HoloNET.Client.Interfaces;
using System.Reflection;
using NextGenSoftware.OASIS.API.Core.Enums;
using CanonicalHoloOasis = NextGenSoftware.OASIS.API.Providers.HoloOASIS.HoloOASIS;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.Repositories
{
    public class GenericRepository
    {
        public IHoloNETClientAppAgent HoloNETClientAppAgent { get; private set; }
        public bool UseReflection { get; private set; }

        public GenericRepository(IHoloNETClientAppAgent HoloNETClientAppAgent, bool useReflection)
        {
            this.HoloNETClientAppAgent = HoloNETClientAppAgent;
            this.UseReflection = useReflection;
        }

        public async Task<OASISResult<T>> LoadAsync<T>(HcObjectTypeEnum hcObjectType, string fieldName, string fieldValue, string zomeLoadFunctionName = "", int version = 0, Dictionary<string, string> customDataKeyValuePairs = null) where T : IHolonBase
        {
            OASISResult<T> result = new OASISResult<T>();

            try
            {
                IHoloNETAuditEntryBase hcObject = null;

                switch (hcObjectType)
                {
                    case HcObjectTypeEnum.Avatar:
                        hcObject = new HcAvatar(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.AvatarDetail:
                        hcObject = new HcAvatarDetail(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.Holon:
                        hcObject = new HcHolon(HoloNETClientAppAgent);
                        break;
                }

                if (hcObject != null)
                {
                    if (!string.IsNullOrEmpty(zomeLoadFunctionName))
                        hcObject.ZomeLoadEntryFunction = zomeLoadFunctionName;

                    if (fieldName == "id" && version == 0 && customDataKeyValuePairs == null)
                        return await LoadNativeRecordAsync(hcObjectType, fieldName, fieldValue, fieldValue, hcObject, result);

                    result = HandleLoadResponse(await hcObject.LoadByCustomFieldAsync(fieldValue, fieldName, customDataKeyValuePairs, UseReflection), hcObjectType, fieldName, fieldValue, hcObject, result, "LoadAsync");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error loading {hcObjectType} with fieldName {fieldName} and fieldValue {fieldValue} in the LoadAsync method in the HoloOASIS Provider. Reason: {ex}.");
            }

            return result;
        }

        public OASISResult<T> Load<T>(HcObjectTypeEnum hcObjectType, string fieldName, string fieldValue, string zomeLoadFunctionName = "", int version = 0, Dictionary<string, string> customDataKeyValuePairs = null) where T : IHolonBase
        {
            if (fieldName == "id" && version == 0 && customDataKeyValuePairs == null)
                return Task.Run(() => LoadAsync<T>(hcObjectType, fieldName, fieldValue, zomeLoadFunctionName))
                    .GetAwaiter().GetResult();

            OASISResult<T> result = new OASISResult<T>();

            try
            {
                IHoloNETAuditEntryBase hcObject = null;

                switch (hcObjectType)
                {
                    case HcObjectTypeEnum.Avatar:
                        hcObject = new HcAvatar(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.AvatarDetail:
                        hcObject = new HcAvatarDetail(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.Holon:
                        hcObject = new HcHolon(HoloNETClientAppAgent);
                        break;
                }

                if (hcObject != null)
                {
                    if (!string.IsNullOrEmpty(zomeLoadFunctionName))
                        hcObject.ZomeLoadEntryFunction = zomeLoadFunctionName;

                    var response = version == 0
                        ? hcObject.LoadByCustomField(fieldValue, fieldName, customDataKeyValuePairs, UseReflection)
                        : hcObject.LoadByCustomField(fieldValue, fieldName, version, customDataKeyValuePairs, UseReflection);
                    result = HandleLoadResponse(response, hcObjectType, fieldName, fieldValue, hcObject, result, "Load");
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error loading {hcObjectType} with fieldName {fieldName} and fieldValue {fieldValue} in the Load method in the HoloOASIS Provider. Reason: {ex}.");
            }

            return result;
        }

        public async Task<OASISResult<IHolon>> LoadHolonByActionHashAsync(string providerKey, int version)
        {
            var result = new OASISResult<IHolon>();
            var hash = HoloNETClientAppAgent.ConvertHoloHashToBytes(providerKey);
            if (hash is not { Length: 39 } || hash[0] != 0x84 || hash[1] != 0x29 || hash[2] != 0x24)
            {
                OASISErrorHandling.HandleError(ref result, "The HoloOASIS holon provider key must be an action hash.");
                return result;
            }

            result = await LoadNativeRecordAsync(HcObjectTypeEnum.Holon, "action hash", providerKey, hash,
                new HcHolon(HoloNETClientAppAgent), result);
            if (result.Result != null && version > 0 && result.Result.Version != version)
                return new OASISResult<IHolon> { IsError = true, ErrorCode = OASISResultErrorCodes.RecordNotFound,
                    Message = "The action hash does not identify the requested holon version." };
            return result;
        }

        private async Task<OASISResult<T>> LoadNativeRecordAsync<T>(HcObjectTypeEnum type, string fieldName, string value, object payload,
            IHoloNETAuditEntryBase entry, OASISResult<T> result) where T : IHolonBase
        {
            var response = await HoloNETClientAppAgent.CallZomeFunctionAsync(entry.ZomeName,
                entry.ZomeLoadEntryFunction, paramsObject: payload,
                entryDataObjectTypeReturnedFromZome: entry.GetType());
            if (response == null || response.IsError)
                return HandleLoadResponse(response, type, fieldName, value, entry, result, nameof(LoadNativeRecordAsync));

            if (response.ZomeReturnValue == null && response.Records.Count == 0)
            {
                OASISErrorHandling.HandleError(ref result, $"Holochain {type} with {fieldName} {value} was not found.");
                result.ErrorCode = OASISResultErrorCodes.RecordNotFound;
                return result;
            }

            if (response.Records.Count != 1 || !(response.Records[0].EntryDataObject is IHoloNETAuditEntryBase loaded) ||
                string.IsNullOrWhiteSpace(response.Records[0].ActionHash))
            {
                OASISErrorHandling.HandleError(ref result, $"Holochain returned an invalid {type} record for {fieldName} {value}.");
                return result;
            }

            loaded.ActionHash = response.Records[0].ActionHash;
            loaded.EntryHash = response.Records[0].EntryHash;
            return HandleLoadResponse(response, type, fieldName, value, loaded, result, nameof(LoadNativeRecordAsync));
        }

        public async Task<OASISResult<T>> SaveAsync<T>(HcObjectTypeEnum hcObjectType, T holon, Dictionary<string, string> customDataKeyValuePairs = null) where T : IHolonBase
        {
            OASISResult<T> result = new OASISResult<T>();

            if (!await CanonicalHoloOasis.SourceChain.WaitAsync(CanonicalHoloOasis.SourceChainWait))
            {
                OASISErrorHandling.HandleError(ref result, CanonicalHoloOasis.SourceChainBusy);
                return result;
            }
            try
            {
                ZomeFunctionCallBackEventArgs response = null;
                IHoloNETAuditEntryBase hcObject = null;

                switch (hcObjectType)
                {
                    case HcObjectTypeEnum.Avatar:
                        hcObject = new HcAvatar(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.AvatarDetail:
                        hcObject = new HcAvatarDetail(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.Holon:
                        hcObject = new HcHolon(HoloNETClientAppAgent);
                        break;
                }

                if (holon.Id == Guid.Empty)
                    holon.Id = Guid.NewGuid();

                CanonicalHoloOasis.BeforeWrite?.Invoke(holon.Id, false);

                //If it is configured to not use Reflection then we would do it like this passing in our own params object.
                if (!UseReflection)
                {
                    switch (hcObjectType)
                    {
                        case HcObjectTypeEnum.Avatar:
                            // The explicit avatar payload already owns these fields.
                            response = await hcObject.SaveAsync(DataHelper.ConvertAvatarToParamsObject((IAvatar)holon),
                                addAuditInfoToParams: false, addVersionToParams: false, addUniqueGuidIdToParams: false,
                                addIsActiveFlagToParams: false);
                            break;

                        case HcObjectTypeEnum.AvatarDetail:
                            // The explicit payload already owns these fields.
                            response = await hcObject.SaveAsync(DataHelper.ConvertAvatarDetailToParamsObject((IAvatarDetail)holon),
                                addAuditInfoToParams: false, addVersionToParams: false, addUniqueGuidIdToParams: false,
                                addIsActiveFlagToParams: false);
                            break;

                        case HcObjectTypeEnum.Holon:
                            // The explicit payload already owns these fields.
                            response = await hcObject.SaveAsync(DataHelper.ConvertHolonToParamsObject((IHolon)holon, customDataKeyValuePairs),
                                addAuditInfoToParams: false, addVersionToParams: false, addUniqueGuidIdToParams: false,
                                addIsActiveFlagToParams: false);
                            break;
                    }
                }
                else
                {
                    switch (hcObjectType)
                    {
                        case HcObjectTypeEnum.Avatar:
                            hcObject = DataHelper.ConvertAvatarToHoloOASISAvatar((IAvatar)holon, (IHcAvatar)hcObject);
                            break;

                        case HcObjectTypeEnum.AvatarDetail:
                            hcObject = DataHelper.ConvertAvatarDetailToHoloOASISAvatarDetail((IAvatarDetail)holon, (IHcAvatarDetail)hcObject);
                            break;

                        case HcObjectTypeEnum.Holon:
                            hcObject = DataHelper.ConvertHolonToHoloOASISHolon((IHolon)holon, (IHcHolon)hcObject);
                            break;
                    }

                    //Otherwise we could just use this dyanmic version (which uses reflection) to dyamically build the params object (but we need to make sure properties have the HolochainFieldName attribute).
                    response = await hcObject.SaveAsync(customDataKeyValuePairs);
                }

                result = HandleSaveResponse(response, hcObjectType, holon, hcObject, result, "SaveAsync");
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"An unknwon error has occured saving {hcObjectType} with id {holon.Id} and name {holon.Name} in the SaveAsync method in HoloOASIS Provider. Reason: {ex}");
            }
            finally
            {
                CanonicalHoloOasis.SourceChain.Release();
            }

            return result;
        }

        public OASISResult<T> Save<T>(HcObjectTypeEnum hcObjectType, T holon, Dictionary<string, string> customDataKeyValuePairs = null) where T : IHolonBase
        {
            OASISResult<T> result = new OASISResult<T>();

            if (!CanonicalHoloOasis.SourceChain.Wait(CanonicalHoloOasis.SourceChainWait))
            {
                OASISErrorHandling.HandleError(ref result, CanonicalHoloOasis.SourceChainBusy);
                return result;
            }
            try
            {
                IHoloNETAuditEntryBase hcObject = null;
                ZomeFunctionCallBackEventArgs response = null;

                switch (hcObjectType)
                {
                    case HcObjectTypeEnum.Avatar:
                        hcObject = new HcAvatar(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.AvatarDetail:
                        hcObject = new HcAvatarDetail(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.Holon:
                        hcObject = new HcHolon(HoloNETClientAppAgent);
                        break;
                }

                if (holon.Id == Guid.Empty)
                    holon.Id = Guid.NewGuid();

                CanonicalHoloOasis.BeforeWrite?.Invoke(holon.Id, false);

                //If it is configured to not use Reflection then we would do it like this passing in our own params object.
                if (!UseReflection)
                {
                    switch (hcObjectType)
                    {
                        case HcObjectTypeEnum.Avatar:
                            response = hcObject.Save(DataHelper.ConvertAvatarToParamsObject((IAvatar)holon),
                                addAuditInfoToParams: false, addVersionToParams: false, addUniqueGuidIdToParams: false,
                                addIsActiveFlagToParams: false);
                            break;

                        case HcObjectTypeEnum.AvatarDetail:
                            // The explicit payload already owns these fields.
                            response = hcObject.Save(DataHelper.ConvertAvatarDetailToParamsObject((IAvatarDetail)holon),
                                addAuditInfoToParams: false, addVersionToParams: false, addUniqueGuidIdToParams: false,
                                addIsActiveFlagToParams: false);
                            break;

                        case HcObjectTypeEnum.Holon:
                            // The explicit payload already owns these fields.
                            response = hcObject.Save(DataHelper.ConvertHolonToParamsObject((IHolon)holon, customDataKeyValuePairs),
                                addAuditInfoToParams: false, addVersionToParams: false, addUniqueGuidIdToParams: false,
                                addIsActiveFlagToParams: false);
                            break;
                    }
                }
                else
                {
                    switch (hcObjectType)
                    {
                        case HcObjectTypeEnum.Avatar:
                            hcObject = DataHelper.ConvertAvatarToHoloOASISAvatar((IAvatar)holon, (IHcAvatar)hcObject);
                            break;

                        case HcObjectTypeEnum.AvatarDetail:
                            hcObject = DataHelper.ConvertAvatarDetailToHoloOASISAvatarDetail((IAvatarDetail)holon, (IHcAvatarDetail)hcObject);
                            break;

                        case HcObjectTypeEnum.Holon:
                            hcObject = DataHelper.ConvertHolonToHoloOASISHolon((IHolon)holon, (IHcHolon)hcObject);
                            break;
                    }

                    //Otherwise we could just use this dyanmic version (which uses reflection) to dyamically build the params object (but we need to make sure properties have the HolochainFieldName attribute).
                    response = hcObject.Save(customDataKeyValuePairs);
                }

                result = HandleSaveResponse(response, hcObjectType, holon, hcObject, result, "Save");
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"An unknwon error has occured saving {hcObjectType} with id {holon.Id} and name {holon.Name} in the Save method in HoloOASIS Provider. Reason: {ex}");
            }
            finally
            {
                CanonicalHoloOasis.SourceChain.Release();
            }

            return result;
        }

        public async Task<OASISResult<IHolon>> DeleteAsync(HcObjectTypeEnum hcObjectType, string fieldName, string fieldValue, string zomeDeleteFunctionName = "", Dictionary<string, string> customDataKeyValuePairs = null)
        {
            OASISResult<IHolon> result = new OASISResult<IHolon>();
            string errorMessage = $"An unknwon error has occured deleting the {hcObjectType} with {fieldName} {fieldValue} in the DeleteAsync method in HoloOASIS Provider. Reason:";

            if (!await CanonicalHoloOasis.SourceChain.WaitAsync(CanonicalHoloOasis.SourceChainWait))
            {
                OASISErrorHandling.HandleError(ref result, CanonicalHoloOasis.SourceChainBusy);
                return result;
            }
            try
            {
                CanonicalHoloOasis.BeforeWrite?.Invoke(fieldName == "id" && Guid.TryParse(fieldValue, out var deletedId) ? deletedId : Guid.Empty, true);
                IHoloNETAuditEntryBase hcObject = null;

                switch (hcObjectType)
                {
                    case HcObjectTypeEnum.Avatar:
                        hcObject = new HcAvatar(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.AvatarDetail:
                        hcObject = new HcAvatarDetail(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.Holon:
                        hcObject = new HcHolon(HoloNETClientAppAgent);
                        break;
                }

                if (!string.IsNullOrEmpty(zomeDeleteFunctionName))
                    hcObject.ZomeDeleteEntryFunction = zomeDeleteFunctionName;

                ZomeFunctionCallBackEventArgs response = await hcObject.DeleteByCustomFieldAsync(fieldValue, fieldName, customDataKeyValuePairs);

                result = HandleDeleteResponse(response, hcObjectType, fieldName, fieldValue, hcObject, result, "DeleteAsync");
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"{errorMessage} {ex}");
            }
            finally
            {
                CanonicalHoloOasis.SourceChain.Release();
            }

            return result;
        }

        public OASISResult<IHolon> Delete(HcObjectTypeEnum hcObjectType, string fieldName, string fieldValue, string zomeDeleteFunctionName = "", Dictionary<string, string> customDataKeyValuePairs = null)
        {
            OASISResult<IHolon> result = new OASISResult<IHolon>();

            if (!CanonicalHoloOasis.SourceChain.Wait(CanonicalHoloOasis.SourceChainWait))
            {
                OASISErrorHandling.HandleError(ref result, CanonicalHoloOasis.SourceChainBusy);
                return result;
            }
            try
            {
                CanonicalHoloOasis.BeforeWrite?.Invoke(fieldName == "id" && Guid.TryParse(fieldValue, out var deletedId) ? deletedId : Guid.Empty, true);
                IHoloNETAuditEntryBase hcObject = null;

                switch (hcObjectType)
                {
                    case HcObjectTypeEnum.Avatar:
                        hcObject = new HcAvatar(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.AvatarDetail:
                        hcObject = new HcAvatarDetail(HoloNETClientAppAgent);
                        break;

                    case HcObjectTypeEnum.Holon:
                        hcObject = new HcHolon(HoloNETClientAppAgent);
                        break;
                }

                if (!string.IsNullOrEmpty(zomeDeleteFunctionName))
                    hcObject.ZomeDeleteEntryFunction = zomeDeleteFunctionName;

                ZomeFunctionCallBackEventArgs response = hcObject.DeleteByCustomField(fieldValue, fieldName, customDataKeyValuePairs);

                result = HandleDeleteResponse(response, hcObjectType, fieldName, fieldValue, hcObject, result, "Delete");
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"An unknwon error has occured deleting the {hcObjectType} with {fieldName} {fieldValue} in the Delete method in HoloOASIS Provider. Reason: {ex}");
            }
            finally
            {
                CanonicalHoloOasis.SourceChain.Release();
            }

            return result;
        }

        private OASISResult<T> HandleLoadResponse<T>(ZomeFunctionCallBackEventArgs response, HcObjectTypeEnum hcObjectType, string fieldName, string fieldValue, IHoloNETAuditEntryBase hcObject, OASISResult<T> result, string methodName) where T : IHolonBase
        {
            if (response != null)
            {
                if (!response.IsError)
                {
                    result = DataHelper.ConvertHCResponseToOASISResult(response, hcObjectType, hcObject, result, UseReflection);
                    if (result.Result != null)
                    {
                        result.IsLoaded = true;
                        result.LoadedCount = 1;
                    }
                }
                else
                    OASISErrorHandling.HandleError(ref result, $"Error loading {hcObjectType} with {fieldName} {fieldValue} in the {methodName} method in the GenericRepository in the HoloOASIS Provider. Reason: {response.Message}");
            }
            else
                OASISErrorHandling.HandleError(ref result, $"Error loading {hcObjectType} with {fieldName} {fieldValue} in the {methodName} method in the GenericRepository in the HoloOASIS Provider. Reason: Unknown.");

            return result;
        }

        private OASISResult<T> HandleSaveResponse<T>(ZomeFunctionCallBackEventArgs response, HcObjectTypeEnum hcObjectType, IHolonBase holon, IHoloNETAuditEntryBase hcObject, OASISResult<T> result, string methodName) where T : IHolonBase
        {
            if (response != null)
            {
                if (!response.IsError)
                {
                    if (string.IsNullOrWhiteSpace(hcObject.ActionHash))
                    {
                        OASISErrorHandling.HandleError(ref result, $"Holochain did not return an action hash for {hcObjectType} {holon.Id} in {methodName}.");
                        return result;
                    }

                    if (holon.ProviderUniqueStorageKey == null)
                        holon.ProviderUniqueStorageKey = new Dictionary<ProviderType, string>();

                    holon.ProviderUniqueStorageKey[ProviderType.HoloOASIS] = hcObject.ActionHash;
                    result.Result = (T)holon;
                    result.IsSaved = true;
                    result.SavedCount = 1;
                }
                else
                    OASISErrorHandling.HandleError(ref result, $"Error saving {hcObjectType} with id {holon.Id} and name {holon.Name} in the {methodName} method in the GenericRepository in the HoloOASIS Provider. Reason: {response.Message}");
            }
            else
                OASISErrorHandling.HandleError(ref result, $"Error saving {hcObjectType} with id {holon.Id} and name {holon.Name} in the {methodName} method in the GenericRepository in the HoloOASIS Provider. Reason: Unknown.");

            return result;
        }

        private OASISResult<T> HandleDeleteResponse<T>(ZomeFunctionCallBackEventArgs response, HcObjectTypeEnum hcObjectType, string fieldName, string fieldValue, IHoloNETAuditEntryBase hcObject, OASISResult<T> result, string methodName) where T : IHolonBase
        {
            if (response != null)
            {
                if (!response.IsError)
                {
                    if (response.Records?.Count != 1 || string.IsNullOrWhiteSpace(response.Records[0].ActionHash))
                    {
                        OASISErrorHandling.HandleError(ref result, $"Holochain did not acknowledge one deleted {hcObjectType} action in {methodName}.");
                        return result;
                    }

                    result.IsDeleted = true;
                    result.DeletedCount = 1;
                }
                else
                    OASISErrorHandling.HandleError(ref result, $"Error deleting {hcObjectType} with {fieldName} {fieldValue} in the {methodName} method in the GenericRepository in the HoloOASIS Provider. Reason: {response.Message}");
            }
            else
                OASISErrorHandling.HandleError(ref result, $"Error deleting {hcObjectType} with {fieldName} {fieldValue} in the {methodName} method in the GenericRepository in the HoloOASIS Provider. Reason: Unknown.");

            return result;
        }
    }
}
