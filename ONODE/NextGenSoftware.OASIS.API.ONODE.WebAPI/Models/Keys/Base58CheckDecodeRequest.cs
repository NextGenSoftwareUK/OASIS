namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Keys
{
    /// <summary>Body of POST api/keys/base58-check-decode. The string, often a WIF private key, travels in the body, never
    /// in the URL, so it stays out of access logs, proxies and browser history.</summary>
    public class Base58CheckDecodeRequest
    {
        /// <summary>The Base58Check string to decode.</summary>
        public string Data { get; set; }
    }
}
