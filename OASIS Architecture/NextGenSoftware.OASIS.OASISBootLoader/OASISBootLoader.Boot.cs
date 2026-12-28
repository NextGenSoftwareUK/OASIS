//using NextGenSoftware.OASIS.API.Providers.TONOASIS; // Not referenced in Core Only solution
//using NextGenSoftware.OASIS.API.Providers.ZkSyncOASIS;
//using NextGenSoftware.OASIS.API.Providers.LineaOASIS;
//using NextGenSoftware.OASIS.API.Providers.ScrollOASIS;
//using NextGenSoftware.OASIS.API.Providers.XRPLOASIS;
using NextGenSoftware.CLI.Engine;
using NextGenSoftware.Logging;
using NextGenSoftware.Logging.NLogger;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.DNA;
using NextGenSoftware.OASIS.API.Providers.ActivityPubOASIS;
using NextGenSoftware.OASIS.API.Providers.AptosOASIS;
using NextGenSoftware.OASIS.API.Providers.ArbitrumOASIS;
using NextGenSoftware.OASIS.API.Providers.AvalancheOASIS;
using NextGenSoftware.OASIS.API.Providers.AzureCosmosDBOASIS;
using NextGenSoftware.OASIS.API.Providers.BaseOASIS;
using NextGenSoftware.OASIS.API.Providers.BitcoinOASIS;
using NextGenSoftware.OASIS.API.Providers.BNBChainOASIS;
using NextGenSoftware.OASIS.API.Providers.CardanoOASIS;
using NextGenSoftware.OASIS.API.Providers.ChainLinkOASIS;
using NextGenSoftware.OASIS.API.Providers.CosmosBlockChainOASIS;
using NextGenSoftware.OASIS.API.Providers.EOSIOOASIS;
using NextGenSoftware.OASIS.API.Providers.EthereumOASIS;
using NextGenSoftware.OASIS.API.Providers.FantomOASIS;
using NextGenSoftware.OASIS.API.Providers.GoogleCloudOASIS;
using NextGenSoftware.OASIS.API.Providers.HashgraphOASIS;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS;
using NextGenSoftware.OASIS.API.Providers.IPFSOASIS;
using NextGenSoftware.OASIS.API.Providers.LocalFileOASIS;
using NextGenSoftware.OASIS.API.Providers.MongoDBOASIS;
using NextGenSoftware.OASIS.API.Providers.Neo4jOASIS;
using NextGenSoftware.OASIS.API.Providers.OptimismOASIS;
using NextGenSoftware.OASIS.API.Providers.PinataOASIS;
using NextGenSoftware.OASIS.API.Providers.PolygonOASIS;
using NextGenSoftware.OASIS.API.Providers.RootstockOASIS;
using NextGenSoftware.OASIS.API.Providers.SEEDSOASIS;
using NextGenSoftware.OASIS.API.Providers.SOLANAOASIS;
using NextGenSoftware.OASIS.API.Providers.SQLLiteDBOASIS;
using NextGenSoftware.OASIS.API.Providers.SuiOASIS;
using NextGenSoftware.OASIS.API.Providers.TelosOASIS;
using NextGenSoftware.OASIS.API.Providers.ThreeFoldOASIS;
using NextGenSoftware.OASIS.API.Providers.NEAROASIS;
using NextGenSoftware.OASIS.API.Providers.TRONOASIS; // TODO: Fix TRONOASIS build errors
using NextGenSoftware.OASIS.Common;
using NextGenSoftware.Utilities;
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Numerics;
using System.Threading.Tasks;
//using NextGenSoftware.OASIS.API.Providers.ElrondOASIS;
//using NextGenSoftware.OASIS.API.Providers.PolkaDotOASIS;

namespace NextGenSoftware.OASIS.OASISBootLoader
{
    public static partial class OASISBootLoader
    {

        public static OASISResult<bool> BootOASIS(string OASISDNAFileName, bool activateDefaultStorageProvider = true)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            OASISResult<OASISDNA> loadResult = LoadOASISDNA(OASISDNAFileName);

            if (loadResult != null && loadResult.Result != null && !loadResult.IsError)
                result = BootOASIS(OASISDNA, activateDefaultStorageProvider);
            else
                OASISErrorHandling.HandleError(ref result, $"Error Occured In OASISBootLoader.BootOASIS Loading The OASISDNA.json File. Reason: {loadResult.Message}");

            return result;
        }

        public static async Task<OASISResult<bool>> BootOASISAsync(string OASISDNAFileName, bool activateDefaultStorageProvider = true)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            OASISResult<OASISDNA> loadResult = await LoadOASISDNAAsync(OASISDNAFileName);

            if (loadResult != null && loadResult.Result != null && !loadResult.IsError)
                result = await BootOASISAsync(OASISDNA, activateDefaultStorageProvider);
            else
                OASISErrorHandling.HandleError(ref result, $"Error Occured In OASISBootLoader.BootOASISAsync Loading The OASISDNA.json File. Reason: {loadResult.Message}");

            return result;
        }

        public static OASISResult<bool> BootOASIS(OASISDNA OASISDNA, bool activateDefaultStorageProvider = true)
        {
            return BootOASISAsync(OASISDNA, activateDefaultStorageProvider).Result;
        }

        /// <summary>
        /// Looks the OASIS system account up by its email and says whether it is the real one: a System avatar named
        /// "OASIS SYSTEM" with the username "root". Several matches are refused by the load. It never creates an account and
        /// never writes the DNA.
        /// </summary>
        public static async Task<(OASISResult<IAvatar> Loaded, bool IsSystemAccount)> FindSystemAccountAsync()
        {
            OASISResult<IAvatar> loaded = await AvatarManager.Instance.LoadAvatarByEmailAsync(SYSTEM_EMAIL);
            IAvatar avatar = loaded?.Result;
            bool isSystemAccount = avatar != null && !loaded.IsError && avatar.AvatarType.Value == AvatarType.System
                && avatar.Name == "OASIS SYSTEM" && avatar.Username == "root";

            return (loaded, isSystemAccount);
        }

        /// <summary>Explicit paid-admission host startup: passive Warm registration only. System-account
        /// provisioning and all provider activation belong to separately authorized operations, not boot.</summary>
        // Deliberately no system account lookup here: a host booted this way makes no storage call at boot, and code that needs
        // the id looks it up and keeps it itself. Do not add the lookup or fill in OASISSystemAccountId.
        public static async Task<OASISResult<bool>> BootOASISForAdmittedStorageAsync(string dnaPath)
        {
            if (IsOASISBooted || IsOASISBooting || ProviderManager.Instance.GetAllRegisteredProviders().Exists(provider => provider.IsProviderActivated))
                return new OASISResult<bool> { IsError = true, Result = false, Message = "Admitted storage requires a fresh passive host boot; existing activation cannot be reclassified as admitted." };
            var loaded = LoadOASISDNA(dnaPath);
            if (loaded.IsError || loaded.Result == null)
                return new OASISResult<bool> { IsError = true, Result = false, Message = loaded.Message };
            return await BootOASISForAdmittedStorageAsync(loaded.Result);
        }

        public static async Task<OASISResult<bool>> BootOASISForAdmittedStorageAsync(OASISDNA dna)
        {
            if (IsOASISBooted || IsOASISBooting || ProviderManager.Instance.GetAllRegisteredProviders().Exists(provider => provider.IsProviderActivated))
                return new OASISResult<bool> { IsError = true, Result = false, Message = "Admitted storage requires a fresh passive host boot; existing activation cannot be reclassified as admitted." };
            if (dna?.OASIS?.HyperDriveMode != HyperDriveModes.V2
                || dna.OASIS?.StorageProviders?.OASISProviderBootType != nameof(OASISProviderBootType.Warm))
                return new OASISResult<bool> { IsError = true, Result = false, Message = "Admitted storage boot requires HyperDrive V2 and explicit Warm passive registration; Hot/Cold boot is not permitted." };
            if (string.IsNullOrWhiteSpace(dna.OASIS.Security?.SecretKey))
                return new OASISResult<bool> { IsError = true, Result = false, Message = "Admitted storage boot requires preconfigured JWT signing material; provisioning is not a passive boot operation." };
            return await BootOASISAsync(dna, false, registrationOnly: true);
        }

        public static Task<OASISResult<bool>> BootOASISAsync(OASISDNA OASISDNA, bool activateDefaultStorageProvider = true)
            => BootOASISAsync(OASISDNA, activateDefaultStorageProvider, registrationOnly: false);

        private static OASISResult<bool> ValidateAdmittedRegistrations()
        {
            var manager = ProviderManager.Instance;
            // Match the same six lists used by RegisterProvidersInAllLists. Registration errors
            // must not be hidden merely because RegisterProvider returned a non-null result wrapper.
            var requested = new[] { manager.GetProviderAutoFailOverList(), manager.GetProviderAutoFailOverListForAvatarLogin(),
                manager.GetProviderAutoFailOverListForCheckIfEmailAlreadyInUse(), manager.GetProviderAutoFailOverListForCheckIfUsernameAlreadyInUse(),
                manager.GetProviderAutoLoadBalanceList(), manager.GetProvidersThatAreAutoReplicating() }
                .SelectMany(list => list).Select(type => type.Value).Distinct().ToArray();
            if (requested.Length == 0)
                return new OASISResult<bool> { IsError = true, Result = false, Message = "Admitted boot requires explicit passive provider registrations." };
            var registered = manager.GetAllRegisteredProviders();
            foreach (var type in requested)
            {
                var matches = registered.Where(provider => provider.ProviderType?.Value == type).ToArray();
                if (matches.Length != 1 || matches[0] is not IOASISStorageProvider || matches[0].IsProviderActivated)
                    return new OASISResult<bool> { IsError = true, Result = false, Message = $"Admitted passive registration is missing, ambiguous, invalid or activated for {type}." };
            }
            return new OASISResult<bool>(true);
        }

        private static async Task<OASISResult<bool>> BootOASISAsync(OASISDNA OASISDNA, bool activateDefaultStorageProvider, bool registrationOnly)
        {
            OASISResult<bool> result = new OASISResult<bool>(false);
            object OASISProviderBootTypeObject = null;
            string errorMessage = "Error Occured In OASISBootLoader.BootOASISAsync. Reason: ";

            try
            {
                if (!IsOASISBooting)
                {
                    IsOASISBooting = true;

                    if (OASISDNA == null)
                    {
                        OASISErrorHandling.HandleError(ref result, $"{errorMessage}OASISDNA is null! Please make sure you pass in a valid OASISDNA and make sure the OASISDNA.json file exists in the path specefied.");
                        return result;
                    }

                    OASISDNAManager.OASISDNA = OASISDNA;
                    ProviderManager.Instance.OASISDNA = OASISDNA;

                    var idleSleep = OASISDNA.OASIS?.ONODE?.HostProfile?.IdleSleep;
                    if (idleSleep != null)
                        NextGenSoftware.OASIS.API.Core.Services.Hosting.IdleSleep.Configure(idleSleep.Enabled, idleSleep.IdleMinutes);

                    OASISResult<bool> secretKeyResult = await OASISDNAManager.EnsureSecuritySecretKeyPersistedAsync();
                    if (secretKeyResult.IsError)
                    {
                        OASISErrorHandling.HandleError(ref result, $"{errorMessage}{secretKeyResult.Message}");
                        IsOASISBooting = false;
                        return result;
                    }

                    if (secretKeyResult.IsWarning && !string.IsNullOrEmpty(secretKeyResult.Message))
                        OASISErrorHandling.HandleWarning(ref result, secretKeyResult.Message);

                    LoggingManager.CurrentLoggingFramework = (LoggingFramework)Enum.Parse(typeof(LoggingFramework), OASISDNA.OASIS.Logging.LoggingFramework);

                    switch (LoggingManager.CurrentLoggingFramework)
                    {
                        case LoggingFramework.Default:
                            LoggingManager.Init(OASISDNA.OASIS.Logging.LogToConsole, OASISDNA.OASIS.Logging.LogToFile, OASISDNA.OASIS.Logging.LogPath, OASISDNA.OASIS.Logging.LogFileName, OASISDNA.OASIS.Logging.MaxLogFileSize, OASISDNA.OASIS.Logging.FileLoggingMode, OASISDNA.OASIS.Logging.ConsoleLoggingMode, null, OASISDNA.OASIS.Logging.InsertExtraNewLineAfterLogMessage, OASISDNA.OASIS.Logging.IndentLogMessagesBy, OASISDNA.OASIS.Logging.ShowColouredLogs, OASISDNA.OASIS.Logging.DebugColour, OASISDNA.OASIS.Logging.InfoColour, OASISDNA.OASIS.Logging.WarningColour, OASISDNA.OASIS.Logging.ErrorColour);
                            break;

                        case LoggingFramework.NLog:
                            LoggingManager.Init(new NLogProvider(), OASISDNA.OASIS.Logging.AlsoUseDefaultLogProvider);
                            break;
                    }

                    //LoggingManager.Log($"DONE", LogType.Info, false, false, false, 0);
                    //LoggingManager.Log($"INIT LOGGING... DONE", LogType.Info);

                    LoggingManager.Log($"BOOTING OASIS...", LogType.Info, true);

                    OASISErrorHandling.LogAllErrors = OASISDNA.OASIS.ErrorHandling.LogAllErrors;
                    OASISErrorHandling.LogAllWarnings = OASISDNA.OASIS.ErrorHandling.LogAllWarnings;
                    OASISErrorHandling.ShowStackTrace = OASISDNA.OASIS.ErrorHandling.ShowStackTrace;
                    OASISErrorHandling.ThrowExceptionsOnErrors = OASISDNA.OASIS.ErrorHandling.ThrowExceptionsOnErrors;
                    OASISErrorHandling.ThrowExceptionsOnWarnings = OASISDNA.OASIS.ErrorHandling.ThrowExceptionsOnWarnings;
                    OASISErrorHandling.WarningHandlingBehaviour = OASISDNA.OASIS.ErrorHandling.WarningHandlingBehaviour;
                    OASISErrorHandling.ErrorHandlingBehaviour = OASISDNA.OASIS.ErrorHandling.ErrorHandlingBehaviour;

                    ProviderManager.Instance.IsAutoFailOverEnabled = OASISDNA.OASIS.StorageProviders.AutoFailOverEnabled;
                    ProviderManager.Instance.IsAutoFailOverLocalProvidersEnabled = OASISDNA.OASIS.StorageProviders.AutoFailOverLocalProvidersEnabled;
                    //ProviderManager.Instance.IsAutoFailOverEnabledForAvatarLogin = OASISDNA.OASIS.StorageProviders.AutoFailOverEnabledForAvatarLogin;
                    //ProviderManager.Instance.IsAutoFailOverEnabledForCheckIfEmailAlreadyInUse = OASISDNA.OASIS.StorageProviders.AutoFailOverEnabledForCheckIfEmailAlreadyInUse;
                    //ProviderManager.Instance.IsAutoFailOverEnabledForCheckIfUsernameAlreadyInUse = OASISDNA.OASIS.StorageProviders.AutoFailOverEnabledForCheckIfUsernameAlreadyInUse;
                    ProviderManager.Instance.IsAutoLoadBalanceEnabled = OASISDNA.OASIS.StorageProviders.AutoLoadBalanceEnabled;
                    ProviderManager.Instance.IsAutoReplicationEnabled = OASISDNA.OASIS.StorageProviders.AutoReplicationEnabled;
                    ProviderManager.Instance.MarkLegacyStorageProviderConfigurationApplied();

                    LoggingManager.Log($"FIRING UP THE OASIS HYPERDRIVE...", LogType.Info, true);
                    //LoggingManager.Log($"LOADING PROVIDER LISTS...", LogType.Info, true, false, false, 1, true);
                    LoggingManager.BeginLogAction($"LOADING PROVIDER LISTS...", LogType.Info);
                    OASISResult<bool> loadProviderListsResult = LoadProviderLists();

                    if (loadProviderListsResult != null && !loadProviderListsResult.IsError && !loadProviderListsResult.IsWarning)
                        //LoggingManager.Log($"DONE", LogType.Info, false, false, false, 0);
                        LoggingManager.EndLogAction($"DONE", LogType.Info);
                    else
                    {
                        if (loadProviderListsResult.IsWarning)
                        {
                            //LoggingManager.Log($"DONE BUT WARNING(S) OCCURED: {loadProviderListsResult.Message}", LogType.Info, false, false, false, 0);
                            OASISErrorHandling.HandleWarning(ref result, $"{errorMessage}Warning Occured In OASISBootLoader.LoadProviderLists. Reason: {loadProviderListsResult.Message}");
                        }
                        if (loadProviderListsResult.IsError)
                        {
                            //LoggingManager.Log($"DONE BUT ERROR(S) OCCURED: {loadProviderListsResult.Message}", LogType.Info, false, false, false, 0);
                            OASISErrorHandling.HandleError(ref result, $"{errorMessage}Error Occured In OASISBootLoader.LoadProviderLists. Reason: {loadProviderListsResult.Message}");
                        }
                    }

                    if (OASISDNA.OASIS.HyperDriveMode == HyperDriveModes.V2)
                    {
                        OASISResult<bool> runtimePolicyResult = ProviderManager.Instance.ApplyHyperDriveConfiguration(
                            OASISDNA.OASIS.OASISHyperDriveConfig);
                        if (runtimePolicyResult.IsError)
                        {
                            OASISErrorHandling.HandleError(ref result,
                                $"{errorMessage}HyperDrive V2 runtime policy is invalid. {runtimePolicyResult.Message}");
                            IsOASISBooting = false;
                            return result;
                        }
                    }

                    if (Enum.TryParse(typeof(OASISProviderBootType), OASISDNA.OASIS.StorageProviders.OASISProviderBootType,
                        out OASISProviderBootTypeObject))
                    {
                        ProviderManager.Instance.OASISProviderBootType = (OASISProviderBootType)OASISProviderBootTypeObject;

                        if (ProviderManager.Instance.OASISProviderBootType == OASISProviderBootType.Warm ||
                            ProviderManager.Instance.OASISProviderBootType == OASISProviderBootType.Hot)
                        {
                            //LoggingManager.Log($"REGISTERING PROVIDERS...", LogType.Info, true, false, false, 1, true);
                            LoggingManager.BeginLogAction($"REGISTERING PROVIDERS...", LogType.Info);
                            result = RegisterProvidersInAllLists();
                            if (registrationOnly && result.Result && !result.IsError)
                                result = ValidateAdmittedRegistrations();
                            if (!registrationOnly)
                                RegisterOChainAnchorProviders(OASISDNA);
                            LoggingManager.EndLogAction($"DONE", LogType.Info);
                            //LoggingManager.Log($"DONE", LogType.Info, false, false, false, 0);

                            if (activateDefaultStorageProvider)
                            {
                                LoggingManager.Log($"ACTIVATING DEFAULT PROVIDER...", LogType.Info, true);
                                OASISResult<IOASISStorageProvider> activateResult = await GetAndActivateDefaultStorageProviderAsync();

                                if (activateResult != null && activateResult.IsError)
                                    OASISErrorHandling.HandleWarning(ref result, $"Error Occured In OASISBootLoader.BootOASISAsync. Reason: GetAndActivateDefaultStorageProviderAsync returned the following error: {activateResult.Message}");
                                //else
                                //LoggingManager.Log($"DONE", LogType.Info, false, false, false, 0);
                                //LoggingManager.Log($"ACTIVATING DEFAULT PROVIDER... DONE", LogType.Info);
                            }
                        }
                        else
                        {
                            IsOASISBooted = true;
                            result.Result = true;
                            result.Message = "OASIS Booted but OASISProviderBootType is set to Cold so no providers have been registered or activated.";
                        }
                    }
                    else
                    {
                        result.IsError = true;
                        result.Message = string.Concat("OASISProviderBootType '", OASISDNA.OASIS.StorageProviders.OASISProviderBootType, "' defined in OASISDNA is invalid. Valid values are: ", EnumHelper.GetEnumValues(typeof(OASISProviderBootType), EnumHelperListType.ItemsSeperatedByComma));
                    }

                    if (result.Result && !result.IsError)
                    {
                        if (!registrationOnly)
                        {
                        List<EnumValue<ProviderType>> currentProviderFailOverList = ProviderManager.Instance.GetProviderAutoFailOverList();
                        ProviderManager.Instance.SetAndReplaceAutoFailOverListForProviders(ProviderManager.Instance.GetProviderAutoFailOverListForCheckIfOASISSystemAccountExists());

                        LoggingManager.BeginLogAction($"Looking For OASIS System Account For Email {SYSTEM_EMAIL}...", LogType.Info);
                        // The system account is found by its email. A configured id is only ever a copy of an earlier lookup, so one
                        // that no longer matches a record (it was deleted or never existed) is dropped rather than trusted.
                        OASISDNA.OASIS.OASISSystemAccountId = null;
                        var (oasisSystemAccountResult, isSystemAccount) = await FindSystemAccountAsync();
                        ProviderManager.Instance.SetAndReplaceAutoFailOverListForProviders(currentProviderFailOverList);

                        //if (!string.IsNullOrEmpty(OASISDNA.OASIS.OASISSystemAccountId))
                        if (oasisSystemAccountResult != null && oasisSystemAccountResult.Result != null && !oasisSystemAccountResult.IsError)
                        {
                            LoggingManager.EndLogAction($"DONE", LogType.Info);
                            LoggingManager.Log($"OASIS System Account Found: Id: {oasisSystemAccountResult.Result.Id}, Name: {oasisSystemAccountResult.Result.Name}, Email: {oasisSystemAccountResult.Result.Email}, Username: {oasisSystemAccountResult.Result.Username}, Type: {oasisSystemAccountResult.Result.AvatarType.Name}.", LogType.Info);

                            if (!isSystemAccount)
                                LoggingManager.Log($"OASIS System Account Invalid! Please change the SmtpUser to a different email in the Email section in the OASISDNA and then boot the OASIS again so a new OASIS System Account can be generated using the new email.", LogType.Error);
                            else
                            {
                                //Make sure the OASISDNA is updated with the right id.
                                OASISDNA.OASIS.OASISSystemAccountId = oasisSystemAccountResult.Result.Id.ToString();
                                await OASISDNAManager.SaveDNAAsync(OASISDNAPath, OASISDNA);
                            }
                        }
                        else if (oasisSystemAccountResult?.ErrorCode == OASISResultErrorCodes.AmbiguousIdentity)
                        {
                            LoggingManager.EndLogAction($"DONE", LogType.Info);
                            // Several records already match: registering again would only add another duplicate on every boot.
                            LoggingManager.Log($"Several OASIS System Accounts match {SYSTEM_EMAIL}. Remove the duplicates so exactly one remains; no new account was generated.", LogType.Warning);
                        }
                        else
                        {
                            LoggingManager.EndLogAction($"DONE", LogType.Info);
                            LoggingManager.BeginLogAction($"OASIS System Account Not Found So Generating For Email {SYSTEM_EMAIL} Now...", LogType.Info);

                            //TODO: Need to make this more secure in future to prevent others creating similar accounts (but none will ever have AvatarType of System, this is the only place that can be created but we need to make sure a normal user accout is not hacked or changed to a system one. But currently it cannot do any harm because this system account is currently not used for anything, it simply creates the default OASIS Omniverse when STAR CLI first boots up on a running ONODE (before a avatar is created or logged in).
                            CLIEngine.SupressConsoleLogging = true;
                            //OASISResult<IAvatar> avatarResult = await AvatarManager.Instance.RegisterAsync("", "OASIS", "SYSTEM", OASISDNA.OASIS.Email.SmtpUser, "", "root", AvatarType.System, OASISType.OASISBootLoader);
                            OASISResult<IAvatar> avatarResult = await AvatarManager.Instance.RegisterSystemAccountAsync(SYSTEM_EMAIL, OASISType.OASISBootLoader);
                            CLIEngine.SupressConsoleLogging = false;

                            if (avatarResult != null && !avatarResult.IsError)
                            {
                                OASISDNA.OASIS.OASISSystemAccountId = avatarResult.Result.Id.ToString();
                                await OASISDNAManager.SaveDNAAsync(OASISDNAPath, OASISDNA);

                                LoggingManager.EndLogAction($"DONE", LogType.Info);
                                LoggingManager.Log($"OASIS System Account Generated: Id: {avatarResult.Result.Id}, Name: {avatarResult.Result.Name}, Email: {avatarResult.Result.Email}, Username: {avatarResult.Result.Username}, Type: {avatarResult.Result.AvatarType.Name}.", LogType.Info);
                            }
                            else
                                OASISErrorHandling.HandleError(ref result, $"Error Occured In OASISBootLoader.BootOASISAsync Calling AvatarManager.Instance.RegisterSystemAccountAsync Attempting To Create The OASISSystem Account. Reason: {avatarResult.Message}");
                        }

                        }
                        IsOASISBooted = true;
                        LoggingManager.Log($"OASIS HYPERDRIVE ONLINE.", LogType.Info);
                        LoggingManager.Log($"OASIS BOOTED.", LogType.Info);

                        //if (!string.IsNullOrEmpty(result.Message))
                        //    LoggingManager.Log($"{result.Message}", LogType.Info);

                        LoggingManager.Log($"OASIS RUNTIME VERSION: v{OASISRuntimeVersion}.", LogType.Info);
                        LoggingManager.Log($"OASIS API VERSION:     v{OASISAPIVersion}.", LogType.Info);
                        LoggingManager.Log($"COSMIC ORM VERSION:    v{COSMICVersion}.", LogType.Info);
                        LoggingManager.Log($"STAR RUNTIME VERSION:  v{STARRuntimeVersion}.", LogType.Info);
                        LoggingManager.Log($"STAR ODK VERSION:      v{STARODKVersion}.", LogType.Info);
                        LoggingManager.Log($"STARNET VERSION:       v{STARNETVersion}.", LogType.Info);
                        LoggingManager.Log($"STAR API VERSION:      v{STARAPIVersion}.", LogType.Info);
                        LoggingManager.Log($"WEB6 API VERSION:      v{WEB6APIVersion}.", LogType.Info);
                        LoggingManager.Log($"WEB7 API VERSION:      v{WEB7APIVersion}.", LogType.Info);
                        LoggingManager.Log($"WEB8 API VERSION:      v{WEB8APIVersion}.", LogType.Info);
                        LoggingManager.Log($"WEB9 API VERSION:      v{WEB9APIVersion}.", LogType.Info);
                        LoggingManager.Log($"WEB10 API VERSION:     v{WEB10APIVersion}.", LogType.Info);
                        LoggingManager.Log($".NET VERSION:          v{DotNetVersion}.", LogType.Info);
                        //LoggingManager.Log($"OASIS RUNTIME VERSION (LIVE): {OASISDNA.OASIS.CurrentLiveVersion}.", LogType.Info);
                        //LoggingManager.Log($"OASIS RUNTIME VERSION (STAGING): {OASISDNA.OASIS.CurrentStagingVersion}.", LogType.Info);

                        if (!registrationOnly)
                        {
                        OASISResult<bool> jwtReady = await OASISDNAManager.EnsureJwtSecretKeyReadyForAvatarAuthAsync();
                        if (jwtReady.IsWarning && !string.IsNullOrEmpty(jwtReady.Message))
                            LoggingManager.Log(jwtReady.Message, LogType.Warning);
                        if (jwtReady.IsError)
                            OASISErrorHandling.HandleWarning(ref result, jwtReady.Message ?? "EnsureJwtSecretKeyReadyForAvatarAuth failed.");
                        }
                    }

                    IsOASISBooting = false;
                }
                else
                {
                    result.Result = false;
                    result.Message = "Already Initializing...";
                }
            }
            catch (Exception e)
            {
                OASISErrorHandling.HandleError(ref result, $"Unknown Error Occured In OASISBootLoader In Method BootOASISAsync. Reason: {e.ToString()}. Stack Trace2: {e.StackTrace}");
            }

            return result;
        }

        public static OASISResult<bool> BootOASIS(bool activateDefaultStorageProvider = true)
        {
            return BootOASIS(OASISDNAPath, activateDefaultStorageProvider);
        }

        public static async Task<OASISResult<bool>> BootOASISASync(bool activateDefaultStorageProvider = true)
        {
            return await BootOASISAsync(OASISDNAPath, activateDefaultStorageProvider);
        }

        public static OASISResult<bool> ShutdownOASIS()
        {
            OASISResult<bool> result = new OASISResult<bool>(true);
            LoggingManager.Log($"SHUTTING DOWN THE OASIS... PLEASE STAND BY.", LogType.Info, true);

            foreach (IOASISStorageProvider provider in ProviderManager.Instance.GetStorageProviders())
            {
                try
                {
                    OASISResult<bool> providerResult = provider.DeActivateProvider();

                    if (providerResult != null && providerResult.IsError)
                        result.InnerMessages.Add($"Error Occured In Provider {provider.ProviderName} Calling DeActivateProvider. Reason: {providerResult.Message}");
                }
                catch (Exception e)
                {
                    OASISErrorHandling.HandleWarning(ref result, $"Error Occured In OASISBootLoader In Method ShutdownOASIS Calling DeActivateProvider On Provider {provider.ProviderName}. Reason: {e}", true);
                }
            }

            string message = "";

            if (result.WarningCount > 0)
                message = $"{result.WarningCount} Providers Failed To ShutDown. Details: {OASISResultHelper.BuildInnerMessageError(result.InnerMessages)}.\n\nCheck The Logs For More Detailed Info...";

            LoggingManager.Log($"OASIS SHUTDOWN. {message}", LogType.Info);
            return result;
        }

        public static async Task<OASISResult<bool>> ShutdownOASISAsync()
        {
            OASISResult<bool> result = new OASISResult<bool>(true);
            LoggingManager.Log($"SHUTTING DOWN THE OASIS... PLEASE STAND BY.", LogType.Info, true);

            foreach (IOASISStorageProvider provider in ProviderManager.Instance.GetStorageProviders())
            {
                try
                {
                    OASISResult<bool> providerResult = await provider.DeActivateProviderAsync();

                    if (providerResult != null && providerResult.IsError)
                        result.InnerMessages.Add($"Error Occured In Provider {provider.ProviderName} Calling DeActivateProviderAsync. Reason: {providerResult.Message}");
                }
                catch (Exception e)
                {
                    OASISErrorHandling.HandleWarning(ref result, $"Error Occured In OASISBootLoader In Method ShutdownOASIS Calling DeActivateProviderAsync On Provider {provider.ProviderName}. Reason: {e}", true);
                }
            }

            string message = "";

            if (result.WarningCount > 0)
                message = $"{result.WarningCount} Providers Failed To ShutDown. Details: {OASISResultHelper.BuildInnerMessageError(result.InnerMessages)}.\n\nCheck The Logs For More Detailed Info...";

            LoggingManager.Log($"OASIS SHUTDOWN. {message}", LogType.Info);
            return result;
        }

    }
}
