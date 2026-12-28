using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.Core.Configuration;
using NextGenSoftware.Utilities;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.DNA
{
    public static class OASISDNAManager
    {
        private static string SYSTEMOASISDNAPath = "OASIS_DNA_SYSTEM.json";
        public static string OASISDNAPath = "OASIS_DNA.json";
        public static OASISDNA OASISDNA { get; set; }

        /// <summary>Full path to OASIS_DNA.json after the last successful <see cref="LoadDNA(string)"/> (for single-file apps where CWD/BaseDirectory differ from the publish folder).</summary>
        public static string LastResolvedOASISDnaPhysicalPath { get; private set; }

        /// <summary>The environment variable that names the OASIS DNA file to load and save (see Docs/Devs/OASIS_DNA_Reference.md).</summary>
        public const string OASISDNAPathEnvironmentVariable = "OASIS_DNA_PATH";

        /// <summary>
        /// The full path of an OASIS DNA file: a rooted path as given, a relative path under the app root. The same file
        /// is read and written whether or not its folder is writable. An app installed in a read-only folder (for example
        /// the STAR CLI under /usr/local/lib or Program Files) points <see cref="OASISDNAPathEnvironmentVariable"/> at a
        /// writable copy; a save to a read-only file fails with an error that says so.
        /// </summary>
        public static string ResolveEffectiveOASISDNAPath(string requestedPath)
        {
            if (string.IsNullOrWhiteSpace(requestedPath)) return requestedPath;
            string appRoot = AppPathHelper.ResolveAppRootDirectory();
            return Path.IsPathRooted(requestedPath)
                ? Path.GetFullPath(requestedPath)
                : Path.GetFullPath(Path.Combine(appRoot, requestedPath.Replace('\\', Path.DirectorySeparatorChar)));
        }

        private static string NotWritableHint(Exception ex, string path) =>
            ex is UnauthorizedAccessException || ex is IOException
                ? $" The OASIS DNA file {path} could not be written. If the app is installed in a read-only folder, set {OASISDNAPathEnvironmentVariable} to a writable copy of the file."
                : string.Empty;

#if !NETSTANDARD2_1
        private static OASISResult<OASISDNA> GetSystemOASISDNA()
        {
            OASISResult<OASISDNA> result = new OASISResult<OASISDNA>();
            result.Result = JsonConvert.DeserializeObject<OASISDNA>(FileEncryption.DecryptFile(SYSTEMOASISDNAPath, DNALoader.DNALoader.GetSystemOASISDNAKey(), DNALoader.DNALoader.GetSystemOASISDNAIV()));
            return result;
        }
#endif

        public static OASISResult<OASISDNA> LoadDNA()
        {
            return LoadDNA(OASISDNAPath);
        }

        public static async Task<OASISResult<OASISDNA>> LoadDNAAsync()
        {
            return await LoadDNAAsync(OASISDNAPath);
        }

        public static OASISResult<OASISDNA> LoadDNA(string OASISDNAPath)
        {
            OASISResult<OASISDNA> result = new OASISResult<OASISDNA>();
            string errorMessage = "Error occured in OASISDNAManager.LoadDNA. Reason: ";

            try
            {
                if (string.IsNullOrEmpty(OASISDNAPath))
                    OASISErrorHandling.HandleError(ref result, $"{errorMessage}OASISDNAPath cannot be null.");
                else
                {
                    string effectivePath = ResolveEffectiveOASISDNAPath(OASISDNAPath);
                    if (!File.Exists(effectivePath))
                        OASISErrorHandling.HandleError(ref result, $"{errorMessage}The OASISDNAPath ({OASISDNAPath}) is not valid. Please make sure the OASISDNAPath is valid and that it points to the OASISDNA.json file.");
                    else
                    {
                        OASISDNAManager.OASISDNAPath = effectivePath;

                        using (StreamReader r = new StreamReader(effectivePath))
                        {
                            string json = r.ReadToEnd();
                            OASISDNA = JsonConvert.DeserializeObject<OASISDNA>(json);
                            string upgraded = KeepStoresOfUnnamedMode(json, OASISDNA);

                            if (!TryValidateRuntimeConfiguration(OASISDNA, out string hyperDriveError))
                            {
                                OASISDNA = null;
                                OASISErrorHandling.HandleError(ref result, $"{errorMessage}{hyperDriveError}");
                                return result;
                            }

                        //OASISResult<OASISDNA> OASISDNAResult = GetSystemOASISDNA();

                        //if (OASISDNAResult != null && OASISDNAResult.Result != null && !OASISDNAResult.IsError)
                        //{
                        //    if (string.IsNullOrEmpty(OASISDNA.OASIS.Email.EmailFrom))
                        //        OASISDNA.OASIS.Email.EmailFrom = OASISDNAResult.Result.OASIS.Email.EmailFrom;

                        //    if (OASISDNA.OASIS.Email.SmtpPort == 0)
                        //        OASISDNA.OASIS.Email.SmtpPort = OASISDNAResult.Result.OASIS.Email.SmtpPort;

                        //    if (string.IsNullOrEmpty(OASISDNA.OASIS.Email.SmtpPass))
                        //        OASISDNA.OASIS.Email.SmtpPass = OASISDNAResult.Result.OASIS.Email.SmtpPass;

                        //    if (string.IsNullOrEmpty(OASISDNA.OASIS.Email.SmtpHost))
                        //        OASISDNA.OASIS.Email.SmtpHost = OASISDNAResult.Result.OASIS.Email.SmtpHost;

                        //    if (string.IsNullOrEmpty(OASISDNA.OASIS.Email.SmtpUser))
                        //        OASISDNA.OASIS.Email.SmtpHost = OASISDNAResult.Result.OASIS.Email.SmtpUser;

                        //    if (string.IsNullOrEmpty(OASISDNA.OASIS.Email.OASISWebSiteURL))
                        //        OASISDNA.OASIS.Email.OASISWebSiteURL = OASISDNAResult.Result.OASIS.Email.OASISWebSiteURL;

                        //    //TODO: Finish implementing for the rest of the properties! :)

                        //    //if (string.IsNullOrEmpty(OASISDNA.OASIS.Provider))
                        //    //    OASISDNA.OASIS.Provider = OASISDNAResult.Result.OASIS.Provider;
                        //    //if (string.IsNullOrEmpty(OASISDNA.OASIS.DefaultStorageProvider))
                        //    //    OASISDNA.OASIS.DefaultStorageProvider = OASISDNAResult.Result.OASIS.DefaultStorageProvider;
                        //    //if (string.IsNullOrEmpty(OASISDNA.OASIS.FallbackStorageProvider))
                        //    //    OASISDNA.OASIS.FallbackStorageProvider = OASISDNAResult.Result.OASIS.FallbackStorageProvider;
                        //    //if (string.IsNullOrEmpty(OASISDNA.OASIS.AvailableProviders))
                        //    //    OASISDNA.OASIS.AvailableProviders = OASISDNAResult.Result.OASIS.AvailableProviders;
                        //}

                        //if (string.IsNullOrEmpty(OASISDNA.OASIS.Email.EmailFrom))
                        //    OASISDNA.OASIS.Email.EmailFrom = GetSystemOASISDNA().Result.OASIS.Email.EmailFrom;

                        //if (OASISDNA.OASIS.Email.SmtpPort == 0)
                        //    OASISDNA.OASIS.Email.SmtpPort = GetSystemOASISDNA().Result.OASIS.Email.SmtpPort;

                        //if (string.IsNullOrEmpty(OASISDNA.OASIS.Email.SmtpPass))
                        //    OASISDNA.OASIS.Email.SmtpPass = GetSystemOASISDNA().Result.OASIS.Email.SmtpPass;

                            result.Result = OASISDNA;
                            if (upgraded != null)
                                OASISErrorHandling.HandleWarning(ref result, upgraded);
                            RecordLastResolvedOasisDnaPath(effectivePath);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"{errorMessage}{ex.Message}");
            }

            return result;
        }

        private static void RecordLastResolvedOasisDnaPath(string pathUsedForOpen)
        {
            try
            {
                if (string.IsNullOrEmpty(pathUsedForOpen))
                    return;
                LastResolvedOASISDnaPhysicalPath = Path.GetFullPath(
                    Path.IsPathRooted(pathUsedForOpen)
                        ? pathUsedForOpen
                        : Path.Combine(Environment.CurrentDirectory, pathUsedForOpen.Replace('\\', Path.DirectorySeparatorChar)));
            }
            catch
            {
                // non-fatal
            }
        }

        public static async Task<OASISResult<OASISDNA>> LoadDNAAsync(string OASISDNAPath)
        {
            OASISResult<OASISDNA> result = new OASISResult<OASISDNA>();
            string errorMessage = "Error occured in OASISDNAManager.LoadDNA. Reason: ";

            try
            {
                if (string.IsNullOrEmpty(OASISDNAPath))
                    OASISErrorHandling.HandleError(ref result, $"{errorMessage}OASISDNAPath cannot be null.");
                else
                {
                    string effectivePath = ResolveEffectiveOASISDNAPath(OASISDNAPath);
                    if (!File.Exists(effectivePath))
                        OASISErrorHandling.HandleError(ref result, $"{errorMessage}The OASISDNAPath ({OASISDNAPath}) is not valid. Please make sure the OASISDNAPath is valid and that it points to the OASISDNA.json file.");
                    else
                    {
                        OASISDNAManager.OASISDNAPath = effectivePath;

                        using (StreamReader r = new StreamReader(effectivePath))
                        {
                            string json = await r.ReadToEndAsync();
                            OASISDNA = JsonConvert.DeserializeObject<OASISDNA>(json);
                            string upgraded = KeepStoresOfUnnamedMode(json, OASISDNA);
                            if (!TryValidateRuntimeConfiguration(OASISDNA, out string hyperDriveError))
                            {
                                OASISDNA = null;
                                OASISErrorHandling.HandleError(ref result, $"Error occured in OASISDNAManager.LoadDNA. Reason: {hyperDriveError}");
                                return result;
                            }
                            result.Result = OASISDNA;
                            if (upgraded != null)
                                OASISErrorHandling.HandleWarning(ref result, upgraded);
                            RecordLastResolvedOasisDnaPath(effectivePath);
                        }
                    }
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error occured in OASISDNAManager.LoadDNA. Reason: {ex.Message}");
            }

            return result;
        }

        /// <summary>A DNA file from before <c>HyperDriveMode</c> existed (or with it empty) ran on the lists under
        /// <c>StorageProviders</c>. Each V2 list it does not set takes the old list and its switch, so an upgraded
        /// install keeps the same main store and data. Returns what was carried over, or null.</summary>
        private static readonly string[] SignInStores = { "MongoDBOASIS", "LocalFileOASIS", "SQLLiteDBOASIS" };

        private static string KeepStoresOfUnnamedMode(string json, OASISDNA dna)
        {
            if (dna?.OASIS?.StorageProviders == null)
                return null;

            var oasis = JObject.Parse(json).GetValue("OASIS", StringComparison.OrdinalIgnoreCase) as JObject;
            if (oasis == null || !string.IsNullOrWhiteSpace((string)oasis.GetValue("HyperDriveMode", StringComparison.OrdinalIgnoreCase)))
                return null;

            var written = oasis.GetValue("OASISHyperDriveConfig", StringComparison.OrdinalIgnoreCase) as JObject;
            bool Missing(string list) =>
                !(written?.GetValue(list, StringComparison.OrdinalIgnoreCase) is JArray entries) || entries.Count == 0;
            static List<string> Split(string list) => (list ?? string.Empty)
                .Split(new[] { ',' }, StringSplitOptions.RemoveEmptyEntries)
                .Select(x => x.Trim()).Where(x => x.Length > 0).ToList();

            var old = dna.OASIS.StorageProviders;
            var config = dna.OASIS.OASISHyperDriveConfig ??= new OASISHyperDriveConfig();
            dna.OASIS.HyperDriveMode = HyperDriveModes.V2;
            // Such a file never chose a plan, and V2 applies the plan's store limits, so it gets none.
            if (string.Equals(dna.OASIS.SubscriptionConfig?.PlanType, "Free", StringComparison.OrdinalIgnoreCase))
                dna.OASIS.SubscriptionConfig.PlanType = null;
            string mainStore = null;

            var failover = Split(old.AutoFailOverProviders);
            if (failover.Count > 0 && Missing(nameof(config.AutoFailoverProviders)))
            {
                config.AutoFailoverProviders = failover;
                config.AutoFailoverEnabled = old.AutoFailOverEnabled;
                mainStore = failover[0];
            }

            var loadBalance = Split(old.AutoLoadBalanceProviders);
            if (loadBalance.Count > 0 && Missing(nameof(config.LoadBalancingProviders)))
            {
                config.LoadBalancingProviders = loadBalance;
                config.AutoLoadBalancingEnabled = old.AutoLoadBalanceEnabled;
            }

            var replication = Split(old.AutoReplicationProviders);
            if (replication.Count > 0 && Missing(nameof(config.AutoReplicationProviders)))
            {
                config.AutoReplicationProviders = replication;
                config.AutoReplicationEnabled = old.AutoReplicationEnabled;
            }

            // Under HyperDrive V2 a sign-in session is only written to a store named for avatar sign-in. Name the
            // database stores the install can be writing to, and keep what the file already names. Other stores in the
            // failover list are not places to keep accounts, so they are never added.
            if (config.AutoFailoverProviders?.Count > 0)
                old.AutoFailOverProvidersForAvatarLogin = string.Join(", ", config.AutoFailoverProviders
                    .Where((store, index) => SignInStores.Contains(store, StringComparer.OrdinalIgnoreCase)
                        || (index == 0 && string.Equals(store, "Neo4jOASIS", StringComparison.OrdinalIgnoreCase)))
                    .Union(Split(old.AutoFailOverProvidersForAvatarLogin), StringComparer.OrdinalIgnoreCase));

            return mainStore == null
                ? null
                : $"The OASIS DNA file names no HyperDriveMode, so it now runs {HyperDriveModes.V2} with its existing provider lists. Main store: {mainStore}.";
        }

        private static bool TryValidateRuntimeConfiguration(OASISDNA dna, out string error)
        {
            error = null;
            if (dna?.OASIS == null)
            {
                error = "The required OASIS configuration object is missing.";
                return false;
            }

            if (string.IsNullOrWhiteSpace(dna.OASIS.HyperDriveMode))
                dna.OASIS.HyperDriveMode = HyperDriveModes.V2;

            if (dna.OASIS.HyperDriveMode != HyperDriveModes.Legacy &&
                dna.OASIS.HyperDriveMode != HyperDriveModes.V2)
            {
                error = $"Unsupported HyperDriveMode '{dna.OASIS.HyperDriveMode}'. Valid values are '{HyperDriveModes.Legacy}' and '{HyperDriveModes.V2}'.";
                return false;
            }

            var onet = dna.OASIS.ONET;
            if (onet != null)
            {
                onet.CapabilityRegistryNodeIds = (onet.CapabilityRegistryNodeIds ?? new List<string>())
                    .Where(x => !string.IsNullOrWhiteSpace(x)).Select(x => x.Trim())
                    .Distinct(StringComparer.Ordinal).ToList();
                if (!string.IsNullOrWhiteSpace(onet.NodeId) &&
                    onet.CapabilityRegistryNodeIds.Contains(onet.NodeId.Trim(), StringComparer.Ordinal))
                {
                    error = "ONET CapabilityRegistryNodeIds contains this node's own NodeId; only authenticated peer registry ids are allowed.";
                    return false;
                }
                if (onet.CapabilityRegistryQuorum < 1 ||
                    (onet.CapabilityRegistryNodeIds.Count > 0 &&
                     onet.CapabilityRegistryQuorum > onet.CapabilityRegistryNodeIds.Count))
                {
                    error = "ONET CapabilityRegistryQuorum must be at least one and cannot exceed CapabilityRegistryNodeIds count.";
                    return false;
                }
                if (onet.CapabilityRegistryReconciliationSeconds < 5)
                {
                    error = "ONET CapabilityRegistryReconciliationSeconds must be at least 5.";
                    return false;
                }
            }

            return true;
        }

        /// <summary>
        /// If <see cref="SecuritySettings.SecretKey"/> is missing, generates one from two GUIDs (JWT signing)
        /// and persists to the OASIS DNA JSON file when it exists on disk. Safe to call every boot.
        /// </summary>
        public static OASISResult<bool> EnsureSecuritySecretKeyPersisted(string preferredSavePath = null)
        {
            return EnsureSecuritySecretKeyPersistedAsync(preferredSavePath).GetAwaiter().GetResult();
        }

        public static async Task<OASISResult<bool>> EnsureSecuritySecretKeyPersistedAsync(string preferredSavePath = null)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            const string errorMessage = "OASISDNAManager.EnsureSecuritySecretKeyPersistedAsync. Reason: ";

            try
            {
                if (OASISDNA == null)
                {
                    OASISErrorHandling.HandleError(ref result, $"{errorMessage}OASISDNA is not loaded.");
                    return result;
                }

                if (OASISDNA.OASIS == null)
                    OASISDNA.OASIS = new OASIS();
                if (OASISDNA.OASIS.Security == null)
                    OASISDNA.OASIS.Security = new SecuritySettings();

                if (!string.IsNullOrWhiteSpace(OASISDNA.OASIS.Security.SecretKey))
                {
                    result.Result = true;
                    return result;
                }

                OASISDNA.OASIS.Security.SecretKey = string.Concat(Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"));

                string savePath = preferredSavePath ?? OASISDNAPath;
                if (string.IsNullOrWhiteSpace(savePath))
                {
                    result.Result = true;
                    result.Message = "OASIS Security.SecretKey generated for this session only (no DNA path).";
                    return result;
                }

                if (!Path.IsPathRooted(savePath))
                    savePath = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, savePath.Replace('\\', Path.DirectorySeparatorChar)));

                if (!File.Exists(savePath))
                {
                    result.Result = true;
                    result.IsWarning = true;
                    result.Message = "OASIS Security.SecretKey generated in memory; DNA file not found to persist — add SecretKey to OASIS_DNA.json or place the file at the expected path.";
                    return result;
                }

                OASISDNAManager.OASISDNAPath = preferredSavePath ?? OASISDNAPath;

                // Update only SecretKey in the file so comments and formatting in OASIS_DNA.json are preserved.
                OASISResult<bool> patchResult = await TryUpdateSecretKeyInFileAsync(savePath, OASISDNA.OASIS.Security.SecretKey);
                if (patchResult.IsError || !patchResult.Result)
                {
                    result.Result = true;
                    result.IsWarning = true;
                    result.Message = string.IsNullOrEmpty(patchResult.Message)
                        ? "OASIS Security.SecretKey is set for this session but could not be written to the file (SecretKey property not found or invalid format)."
                        : patchResult.Message;
                    return result;
                }

                result.Result = true;
                result.Message = "Generated and saved OASIS Security.SecretKey (fresh install).";
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"{errorMessage}{ex.Message}");
            }

            return result;
        }

        private static string ResolveOasisDnaPhysicalPath()
        {
            // The file this process loaded is the file its secret key is persisted to.
            if (!string.IsNullOrEmpty(LastResolvedOASISDnaPhysicalPath) && File.Exists(LastResolvedOASISDnaPhysicalPath))
                return LastResolvedOASISDnaPhysicalPath;

            // Nothing loaded yet: prefer DNA next to the real executable (publish/linux-x64/DNA/). Single-file extract
            // dirs under /tmp/.net/... are ephemeral, so SecretKey must persist beside star, not in the extract dir.
            string candidate = null;
            try
            {
#if NETSTANDARD2_1
                string proc = System.Diagnostics.Process.GetCurrentProcess().MainModule?.FileName;
#else
                string proc = Environment.ProcessPath;
#endif
                if (!string.IsNullOrEmpty(proc))
                {
                    string starDir = Path.GetDirectoryName(proc);
                    if (!string.IsNullOrEmpty(starDir))
                    {
                        string nextToStar = Path.Combine(starDir, "DNA", "OASIS_DNA.json");
                        if (File.Exists(nextToStar))
                            candidate = Path.GetFullPath(nextToStar);
                    }
                }
            }
            catch { /* non-fatal */ }

            if (string.IsNullOrEmpty(candidate))
            {
                string rel = string.IsNullOrWhiteSpace(OASISDNAPath)
                    ? Path.Combine("DNA", "OASIS_DNA.json")
                    : OASISDNAPath.Replace('\\', Path.DirectorySeparatorChar);
                if (Path.IsPathRooted(rel) && File.Exists(rel))
                    candidate = Path.GetFullPath(rel);
                if (string.IsNullOrEmpty(candidate))
                {
                    string fromCwd = Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, rel));
                    candidate = File.Exists(fromCwd) ? fromCwd : null;
                }
                if (string.IsNullOrEmpty(candidate))
                {
                    string baseDir = AppContext.BaseDirectory.TrimEnd(Path.DirectorySeparatorChar, Path.AltDirectorySeparatorChar);
                    string fromExe = Path.GetFullPath(Path.Combine(baseDir, rel));
                    candidate = File.Exists(fromExe) ? fromExe : Path.GetFullPath(Path.Combine(Environment.CurrentDirectory, rel));
                }
            }

            return candidate;
        }

        private static async Task<OASISResult<bool>> PersistSecretKeyWithJObjectAsync(string oasisdnaPath, string newSecretKey)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            try
            {
                if (string.IsNullOrEmpty(oasisdnaPath) || !File.Exists(oasisdnaPath))
                {
                    OASISErrorHandling.HandleError(ref result, "OASIS DNA file path is missing or file does not exist.");
                    return result;
                }

                string content = await File.ReadAllTextAsync(oasisdnaPath);
                JObject jo = JObject.Parse(content);
                JObject oasis = jo["OASIS"] as JObject;
                if (oasis == null)
                {
                    OASISErrorHandling.HandleError(ref result, "OASIS_DNA.json has no OASIS root object.");
                    return result;
                }

                JObject sec = oasis["Security"] as JObject;
                if (sec == null)
                {
                    sec = new JObject();
                    oasis["Security"] = sec;
                }

                sec["SecretKey"] = newSecretKey;
                await File.WriteAllTextAsync(oasisdnaPath, jo.ToString(Formatting.Indented));
                result.Result = true;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"PersistSecretKeyWithJObjectAsync: {ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// Ensures JWT SecretKey is set on <see cref="OASISDNA"/> and written to disk (regex patch or JObject fallback).
        /// Reloads from disk if the static DNA instance is null. Call before beam-in / JWT issuance.
        /// </summary>
        public static OASISResult<bool> EnsureJwtSecretKeyReadyForAvatarAuth()
        {
            return EnsureJwtSecretKeyReadyForAvatarAuthAsync().GetAwaiter().GetResult();
        }

        public static async Task<OASISResult<bool>> EnsureJwtSecretKeyReadyForAvatarAuthAsync()
        {
            OASISResult<bool> result = new OASISResult<bool>();
            const string err = "OASISDNAManager.EnsureJwtSecretKeyReadyForAvatarAuthAsync. Reason: ";
            try
            {
                string path = ResolveOasisDnaPhysicalPath();
                if (!File.Exists(path))
                {
                    OASISErrorHandling.HandleError(ref result, $"{err}OASIS DNA file not found. Tried: {path}");
                    return result;
                }

                if (OASISDNA == null)
                {
                    OASISResult<OASISDNA> loadResult = await LoadDNAAsync(path);
                    if (loadResult == null || loadResult.IsError || loadResult.Result == null)
                    {
                        OASISErrorHandling.HandleError(ref result, $"{err}{loadResult?.Message ?? "LoadDNA failed."}");
                        return result;
                    }
                }

                if (OASISDNA.OASIS == null)
                    OASISDNA.OASIS = new OASIS();
                if (OASISDNA.OASIS.Security == null)
                    OASISDNA.OASIS.Security = new SecuritySettings();

                if (string.IsNullOrWhiteSpace(OASISDNA.OASIS.Security.SecretKey))
                    OASISDNA.OASIS.Security.SecretKey = string.Concat(Guid.NewGuid().ToString("N"), Guid.NewGuid().ToString("N"));

                OASISDNAPath = path;

                OASISResult<bool> patchResult = await TryUpdateSecretKeyInFileAsync(path, OASISDNA.OASIS.Security.SecretKey);
                if (!patchResult.IsError && patchResult.Result)
                {
                    result.Result = true;
                    return result;
                }

                OASISResult<bool> jResult = await PersistSecretKeyWithJObjectAsync(path, OASISDNA.OASIS.Security.SecretKey);
                if (jResult.IsError || !jResult.Result)
                {
                    result.Result = true;
                    result.IsWarning = true;
                    result.Message = (string.IsNullOrEmpty(jResult.Message)
                        ? "SecretKey generated in memory; could not write OASIS_DNA.json (read-only or permission)."
                        : jResult.Message)
                        + $" Sessions will not survive a restart. If the app is installed in a read-only folder, set {OASISDNAPathEnvironmentVariable} to a writable copy of {path}.";
                    return result;
                }

                result.Result = true;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"{err}{ex.Message}");
            }

            return result;
        }

        /// <summary>
        /// Updates only the OASIS.Security.SecretKey value in the JSON file so that comments and formatting are preserved.
        /// Call this when persisting a newly generated SecretKey; do not use full SaveDNA for that case or comments will be lost.
        /// </summary>
        private static async Task<OASISResult<bool>> TryUpdateSecretKeyInFileAsync(string oasisdnaPath, string newSecretKey)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            try
            {
                if (string.IsNullOrEmpty(oasisdnaPath) || !File.Exists(oasisdnaPath))
                {
                    OASISErrorHandling.HandleError(ref result, "OASIS DNA file path is missing or file does not exist.");
                    return result;
                }

                string content = await File.ReadAllTextAsync(oasisdnaPath);

                // Match "SecretKey" : "" or "SecretKey": "value" or "SecretKey" : null (inside OASIS.Security). Replace value only.
                // Escaped new key for JSON: backslash and quote must be escaped.
                string escapedKey = newSecretKey.Replace("\\", "\\\\").Replace("\"", "\\\"");
                string replacement = $"\"SecretKey\": \"{escapedKey}\"";

                const string pattern = @"""SecretKey""\s*:\s*(?:""[^""]*""|null)";
                string newContent = Regex.Replace(content, pattern, replacement);

                if (newContent == content)
                {
                    result.Result = false;
                    result.Message = "SecretKey property not found or already set in OASIS_DNA.json; file unchanged.";
                    return result;
                }

                await File.WriteAllTextAsync(oasisdnaPath, newContent);
                result.Result = true;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"Error updating SecretKey in OASIS DNA file: {ex.Message}");
            }

            return result;
        }

        public static OASISResult<bool> SaveDNA()
        {
            return SaveDNA(OASISDNAPath, OASISDNA);
        }

        private static async Task PersistDnaAsync(string path, OASISDNA dna, bool useAsync)
        {
            var json = JsonConvert.SerializeObject(dna);
            var destination = Path.GetFullPath(path);
            var temporary = destination + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                using (var stream = new FileStream(temporary, FileMode.CreateNew, FileAccess.Write, FileShare.None, 4096, useAsync))
                {
                    using (var writer = new StreamWriter(stream, new System.Text.UTF8Encoding(false), 4096, leaveOpen: true))
                    {
                        if (useAsync)
                        {
                            await writer.WriteAsync(json).ConfigureAwait(false);
                            await writer.FlushAsync().ConfigureAwait(false);
                        }
                        else
                        {
                            writer.Write(json);
                            writer.Flush();
                        }
                    }
                    stream.Flush(flushToDisk: true);
                }

                if (File.Exists(destination))
                    File.Replace(temporary, destination, destinationBackupFileName: null);
                else
                    File.Move(temporary, destination);
            }
            finally
            {
                File.Delete(temporary);
            }
        }

        public static OASISResult<bool> SaveDNA(string OASISDNAPath, OASISDNA OASISDNA)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            string errorMessage = "Error occured in OASISDNAManager.SaveDNA. Reason: ";

            try
            {
                if (string.IsNullOrEmpty(OASISDNAPath))
                    OASISErrorHandling.HandleError(ref result, $"{errorMessage}OASISDNAPath cannot be null.");
                else if (OASISDNA == null)
                    OASISErrorHandling.HandleError(ref result, $"Error occured in OASISDNAManager.SaveDNA. Reason: OASISDNA cannot be null.");
                else
                {
                    string effectivePath = ResolveEffectiveOASISDNAPath(OASISDNAPath);
                    string dir = Path.GetDirectoryName(effectivePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    PersistDnaAsync(effectivePath, OASISDNA, useAsync: false).GetAwaiter().GetResult();
                    OASISDNAManager.OASISDNA = OASISDNA;
                    OASISDNAManager.OASISDNAPath = effectivePath;
                    result.Result = true;
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"{errorMessage}{ex.Message}{NotWritableHint(ex, ResolveEffectiveOASISDNAPath(OASISDNAPath))}");
            }

            return result;
        }

        public static async Task<OASISResult<bool>> SaveDNAAsync()
        {
            return await SaveDNAAsync(OASISDNAPath, OASISDNA);
        }

        public static async Task<OASISResult<bool>> SaveDNAAsync(string OASISDNAPath, OASISDNA OASISDNA)
        {
            OASISResult<bool> result = new OASISResult<bool>();
            string errorMessage = "Error occured in OASISDNAManager.SaveDNA. Reason: ";

            try
            {
                if (string.IsNullOrEmpty(OASISDNAPath))
                    OASISErrorHandling.HandleError(ref result, $"{errorMessage}OASISDNAPath cannot be null.");
                else if (OASISDNA == null)
                    OASISErrorHandling.HandleError(ref result, $"{errorMessage}OASISDNA cannot be null.");
                else
                {
                    string effectivePath = ResolveEffectiveOASISDNAPath(OASISDNAPath);
                    string dir = Path.GetDirectoryName(effectivePath);
                    if (!string.IsNullOrEmpty(dir) && !Directory.Exists(dir))
                        Directory.CreateDirectory(dir);

                    await PersistDnaAsync(effectivePath, OASISDNA, useAsync: true).ConfigureAwait(false);
                    OASISDNAManager.OASISDNA = OASISDNA;
                    OASISDNAManager.OASISDNAPath = effectivePath;
                    result.Result = true;
                }
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"{errorMessage}{ex.Message}{NotWritableHint(ex, ResolveEffectiveOASISDNAPath(OASISDNAPath))}");
            }

            return result;
        }
    }
}
