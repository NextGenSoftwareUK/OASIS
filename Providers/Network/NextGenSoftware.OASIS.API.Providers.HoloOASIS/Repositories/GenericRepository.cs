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

                if (hcObjectType != HcObjectTypeEnum.Holon)
                    throw new InvalidOperationException("Avatars and avatar details are saved by SealedAccountRepository.");
                if (Core.Security.SharedStoreSealer.MustSeal((IHolon)holon))
                    throw new InvalidOperationException("A holon that is not public is saved by SealedHolonRepository.");

                CanonicalHoloOasis.BeforeWrite?.Invoke(holon.Id, false);

                //If it is configured to not use Reflection then we would do it like this passing in our own params object.
                // An avatar detail is always mapped by the ORM: its many nested fields have no hand-written payload, so this is
                // what makes it save the same with the setting on or off.
                if (!UseReflection && hcObjectType != HcObjectTypeEnum.AvatarDetail)
                {
                    switch (hcObjectType)
                    {
                        case HcObjectTypeEnum.Avatar:
                            // The explicit avatar payload already owns these fields.
                            response = await hcObject.SaveAsync(DataHelper.ConvertAvatarToParamsObject((IAvatar)holon),
                                addAuditInfoToParams: false, addVersionToParams: false, addUniqueGuidIdToParams: false,
                                addIsActiveFlagToParams: false);
                            break;

                        case HcObjectTypeEnum.Holon:
                            response = await hcObject.SaveAsync(DataHelper.ConvertHolonToParamsObject((IHolon)holon, customDataKeyValuePairs));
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

                if (hcObjectType != HcObjectTypeEnum.Holon)
                    throw new InvalidOperationException("Avatars and avatar details are saved by SealedAccountRepository.");
                if (Core.Security.SharedStoreSealer.MustSeal((IHolon)holon))
                    throw new InvalidOperationException("A holon that is not public is saved by SealedHolonRepository.");

                CanonicalHoloOasis.BeforeWrite?.Invoke(holon.Id, false);

                //If it is configured to not use Reflection then we would do it like this passing in our own params object.
                // An avatar detail is always mapped by the ORM: its many nested fields have no hand-written payload, so this is
                // what makes it save the same with the setting on or off.
                if (!UseReflection && hcObjectType != HcObjectTypeEnum.AvatarDetail)
                {
                    switch (hcObjectType)
                    {
                        case HcObjectTypeEnum.Avatar:
                            response = hcObject.Save(DataHelper.ConvertAvatarToParamsObject((IAvatar)holon),
                                addAuditInfoToParams: false, addVersionToParams: false, addUniqueGuidIdToParams: false,
                                addIsActiveFlagToParams: false);
                            break;

                        case HcObjectTypeEnum.Holon:
                            response = hcObject.Save(DataHelper.ConvertHolonToParamsObject((IHolon)holon, customDataKeyValuePairs));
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
