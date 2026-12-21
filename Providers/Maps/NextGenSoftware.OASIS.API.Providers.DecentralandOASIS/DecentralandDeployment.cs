using System;
using System.Collections.Generic;
using System.Net.Http;
using System.Security.Cryptography;
using System.Text;
using System.Threading.Tasks;
using Nethereum.Signer;
using Newtonsoft.Json.Linq;

namespace NextGenSoftware.OASIS.API.Providers.DecentralandOASIS
{
    /// <summary>Content-addressed id of a Catalyst entity or content file: a CIDv1 (raw codec, sha2-256) in lowercase base32.</summary>
    internal static class DecentralandContentId
    {
        private const string Alphabet = "abcdefghijklmnopqrstuvwxyz234567";

        public static string Compute(byte[] content)
        {
            var digest = SHA256.HashData(content);
            var cid = new byte[4 + digest.Length];
            cid[0] = 0x01; cid[1] = 0x55; cid[2] = 0x12; cid[3] = 0x20;
            Buffer.BlockCopy(digest, 0, cid, 4, digest.Length);
            var sb = new StringBuilder("b");
            int buffer = 0, bits = 0;
            foreach (var b in cid)
            {
                buffer = (buffer << 8) | b; bits += 8;
                while (bits >= 5) { sb.Append(Alphabet[(buffer >> (bits - 5)) & 31]); bits -= 5; }
            }
            if (bits > 0) sb.Append(Alphabet[(buffer << (5 - bits)) & 31]);
            return sb.ToString();
        }
    }

    /// <summary>A Catalyst entity ready to deploy: the entity file, its id and the extra content files it references.</summary>
    internal sealed class DecentralandEntity
    {
        public string Id { get; }
        public byte[] EntityFile { get; }
        public IReadOnlyDictionary<string, byte[]> ContentFiles { get; }

        private DecentralandEntity(string id, byte[] entityFile, IReadOnlyDictionary<string, byte[]> contentFiles) { Id = id; EntityFile = entityFile; ContentFiles = contentFiles; }

        /// <summary>Builds a v3 entity. <paramref name="files"/> maps a content file name to its bytes; each is referenced by its content id.</summary>
        public static DecentralandEntity Build(string type, IEnumerable<string> pointers, JToken metadata, long timestampMs, IDictionary<string, byte[]> files = null)
        {
            var content = new JArray();
            var byHash = new Dictionary<string, byte[]>();
            if (files != null)
                foreach (var f in files) { var hash = DecentralandContentId.Compute(f.Value); content.Add(new JObject { ["file"] = f.Key, ["hash"] = hash }); byHash[hash] = f.Value; }
            var entity = new JObject
            {
                ["version"] = "v3",
                ["type"] = type,
                ["pointers"] = new JArray(pointers),
                ["timestamp"] = timestampMs,
                ["content"] = content,
                ["metadata"] = metadata
            };
            var bytes = Encoding.UTF8.GetBytes(entity.ToString(Newtonsoft.Json.Formatting.None));
            return new DecentralandEntity(DecentralandContentId.Compute(bytes), bytes, byHash);
        }
    }

    /// <summary>Signs Catalyst deployments with a caller-supplied key (the key never leaves this object).</summary>
    internal sealed class DecentralandDeploymentSigner
    {
        private readonly EthECKey _key;
        public string Address { get; }

        public DecentralandDeploymentSigner(string privateKeyHex)
        {
            if (string.IsNullOrWhiteSpace(privateKeyHex)) throw new ArgumentException("A deployment private key is required.", nameof(privateKeyHex));
            _key = new EthECKey(privateKeyHex.Trim());
            Address = _key.GetPublicAddress().ToLowerInvariant();
        }

        /// <summary>The simple signed-entity auth chain: the signer, then the entity id signed with an Ethereum personal message.</summary>
        public JArray AuthChain(string entityId) => new JArray
        {
            new JObject { ["type"] = "SIGNER", ["payload"] = Address, ["signature"] = "" },
            new JObject { ["type"] = "ECDSA_SIGNED_ENTITY", ["payload"] = entityId, ["signature"] = new EthereumMessageSigner().EncodeUTF8AndSign(entityId, _key) }
        };

        /// <summary>The Catalyst deployment request: entity id, auth chain fields, the entity file and its content files, as multipart form data.</summary>
        public MultipartFormDataContent DeploymentForm(DecentralandEntity entity)
        {
            var form = new MultipartFormDataContent { { new StringContent(entity.Id), "entityId" } };
            var chain = AuthChain(entity.Id);
            for (var i = 0; i < chain.Count; i++)
            {
                form.Add(new StringContent((string)chain[i]["type"]), $"authChain[{i}][type]");
                form.Add(new StringContent((string)chain[i]["payload"]), $"authChain[{i}][payload]");
                form.Add(new StringContent((string)chain[i]["signature"] ?? string.Empty), $"authChain[{i}][signature]");
            }
            form.Add(new ByteArrayContent(entity.EntityFile), entity.Id, entity.Id);
            foreach (var file in entity.ContentFiles) form.Add(new ByteArrayContent(file.Value), file.Key, file.Key);
            return form;
        }
    }
}
