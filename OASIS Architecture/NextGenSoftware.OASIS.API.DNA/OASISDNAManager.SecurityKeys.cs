using System;
using System.IO;
using System.Security.Cryptography;
using System.Text.RegularExpressions;
using System.Threading.Tasks;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.DNA
{
    /// <summary>
    /// The secrets a DNA may be missing on a new install. Each is generated once, saved in the DNA file under a lock that
    /// other processes honour, and only then used. None is ever logged or returned in a message.
    /// </summary>
    public static partial class OASISDNAManager
    {
        /// <summary>Set by the hosted containers: their DNA file is rebuilt from it on every deploy.</summary>
        public const string OASISDNAJsonEnvironmentVariable = "OASIS_DNA_JSON";

        public const string SecurityKeyNotSetErrorCode = "DNA_SECURITY_KEY_NOT_SET";

        /// <summary>Makes sure the DNA has the JWT signing key. Safe to call on every boot.</summary>
        public static OASISResult<bool> EnsureSecuritySecretKeyPersisted(string preferredSavePath = null)
            => EnsureSecuritySecretKeyPersistedAsync(preferredSavePath).GetAwaiter().GetResult();

        public static Task<OASISResult<bool>> EnsureSecuritySecretKeyPersistedAsync(string preferredSavePath = null)
            => EnsureSecurityKeyAsync("SecretKey", s => s.SecretKey, (s, v) => s.SecretKey = v, preferredSavePath ?? OASISDNAPath);

        /// <summary>Makes sure the DNA has the key that fixes the ids of server-made records (see SecuritySettings.RecordIdKey).</summary>
        public static Task<OASISResult<bool>> EnsureRecordIdKeyPersistedAsync(string preferredSavePath = null)
            => EnsureSecurityKeyAsync("RecordIdKey", s => s.RecordIdKey, (s, v) => s.RecordIdKey = v, preferredSavePath ?? OASISDNAPath);

        /// <summary>As <see cref="EnsureSecuritySecretKeyPersisted"/>, loading the DNA first when nothing has yet.</summary>
        public static OASISResult<bool> EnsureJwtSecretKeyReadyForAvatarAuth()
            => EnsureJwtSecretKeyReadyForAvatarAuthAsync().GetAwaiter().GetResult();

        public static async Task<OASISResult<bool>> EnsureJwtSecretKeyReadyForAvatarAuthAsync()
        {
            string path = ResolveOasisDnaPhysicalPath();
            if (OASISDNA == null)
            {
                OASISResult<OASISDNA> loaded = await LoadDNAAsync(path);
                if (loaded == null || loaded.IsError || loaded.Result == null)
                {
                    var failed = new OASISResult<bool>();
                    OASISErrorHandling.HandleError(ref failed, $"The OASIS DNA could not be loaded from {path}. {loaded?.Message}");
                    return failed;
                }
            }
            return await EnsureSecuritySecretKeyPersistedAsync(path);
        }

        private static async Task<OASISResult<bool>> EnsureSecurityKeyAsync(string name, Func<SecuritySettings, string> get,
            Action<SecuritySettings, string> set, string dnaPath)
        {
            var result = new OASISResult<bool>();
            string setting = "OASIS.Security." + name;
            string path = null;
            try
            {
                // Read once: another caller may load a DNA while this one waits or runs.
                var dna = OASISDNA;
                if (dna == null)
                {
                    OASISErrorHandling.HandleError(ref result, $"{setting} could not be checked: the OASIS DNA is not loaded.");
                    return result;
                }
                if (dna.OASIS == null) dna.OASIS = new OASIS();
                if (dna.OASIS.Security == null) dna.OASIS.Security = new SecuritySettings();
                var security = dna.OASIS.Security;
                if (!string.IsNullOrWhiteSpace(get(security)))
                {
                    result.Result = true;
                    return result;
                }

                if (!string.IsNullOrEmpty(Environment.GetEnvironmentVariable(OASISDNAJsonEnvironmentVariable)))
                    return NotSet(result, $"{setting} is not set. This server's DNA comes from {OASISDNAJsonEnvironmentVariable}, so a generated value would be lost at the next deploy: add it there.");

                path = string.IsNullOrWhiteSpace(dnaPath) ? null : ResolveEffectiveOASISDNAPath(dnaPath);
                if (path == null || !File.Exists(path))
                    return NotSet(result, $"{setting} is not set and there is no OASIS DNA file to save a new one in ({path ?? "no path"}). Set it in the DNA.");

                using (await LockDnaFileAsync(path))
                {
                    string content = File.ReadAllText(path);
                    string saved = (string)JObject.Parse(content).SelectToken("OASIS.Security." + name);
                    if (string.IsNullOrWhiteSpace(saved))
                    {
                        var bytes = new byte[32];
                        using (var random = RandomNumberGenerator.Create()) random.GetBytes(bytes);
                        saved = Convert.ToBase64String(bytes);
                        ReplaceFile(path, WithSecurityValue(content, name, saved));
                        result.Message = $"Generated {setting} and saved it in {path}.";
                    }
                    set(security, saved);
                }
                result.Result = true;
            }
            catch (Exception ex)
            {
                OASISErrorHandling.HandleError(ref result, $"{setting} is not set and a new one could not be saved in {path ?? dnaPath}. {ex.Message}{NotWritableHint(ex, path ?? dnaPath)}");
                result.ErrorCode = SecurityKeyNotSetErrorCode;
            }
            return result;

            static OASISResult<bool> NotSet(OASISResult<bool> target, string message)
            {
                OASISErrorHandling.HandleError(ref target, message);
                target.ErrorCode = SecurityKeyNotSetErrorCode;
                return target;
            }
        }

        /// <summary>Held while a secret is read and written, so two processes starting together end up with the same one.</summary>
        private static async Task<FileStream> LockDnaFileAsync(string path)
        {
            var until = DateTime.UtcNow.AddSeconds(30);
            while (true)
            {
                try { return new FileStream(path + ".lock", FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None); }
                catch (IOException) when (DateTime.UtcNow < until) { await Task.Delay(50); }
            }
        }

        /// <summary>The DNA text with one OASIS.Security value set, keeping the file's comments and layout when it can.</summary>
        private static string WithSecurityValue(string content, string name, string value)
        {
            var expected = JObject.Parse(content);
            if (!(expected["OASIS"] is JObject oasis))
                throw new InvalidDataException("The OASIS DNA file has no OASIS object.");
            if (!(oasis["Security"] is JObject security))
                oasis["Security"] = security = new JObject();
            security[name] = value;

            var section = Regex.Match(content, "\"Security\"\\s*:\\s*\\{");
            if (section.Success)
            {
                int start = section.Index + section.Length;
                var property = new Regex("\"" + name + "\"\\s*:\\s*(?:\"(?:\\\\.|[^\"\\\\])*\"|null)");
                string entry = "\"" + name + "\": " + JsonConvert.ToString(value);
                var found = property.Match(content, start);
                string edited = found.Success
                    ? content.Substring(0, found.Index) + entry + content.Substring(found.Index + found.Length)
                    : content.Insert(start, Environment.NewLine + "      " + entry + ",");
                // Kept only when it changed that one value and nothing else.
                if (JToken.DeepEquals(JObject.Parse(edited), expected)) return edited;
            }
            return expected.ToString(Formatting.Indented);
        }

        private static void ReplaceFile(string path, string content)
        {
            var temporary = path + "." + Guid.NewGuid().ToString("N") + ".tmp";
            try
            {
                File.WriteAllText(temporary, content, new System.Text.UTF8Encoding(false));
                File.Replace(temporary, path, null);
            }
            finally
            {
                File.Delete(temporary);
            }
        }
    }
}
