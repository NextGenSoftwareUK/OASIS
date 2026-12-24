namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Keys
{
    /// <summary>Body of POST api/keys/get-private-wifi. The private key travels in the body, never in the URL, so it stays
    /// out of access logs, proxies and browser history.</summary>
    public class PrivateWifRequest
    {
        /// <summary>The raw private key bytes (base64 in JSON).</summary>
        public byte[] Source { get; set; }
    }

    /// <summary>Body of POST api/keys/encode-signature.</summary>
    public class EncodeSignatureRequest
    {
        /// <summary>The bytes to encode (base64 in JSON).</summary>
        public byte[] Source { get; set; }
    }

    /// <summary>Body of POST api/keys/decode-private-wif. The private key travels in the body, never in the URL.</summary>
    public class DecodePrivateWifRequest
    {
        /// <summary>The private key in Wallet Import Format.</summary>
        public string Data { get; set; }
    }
}
