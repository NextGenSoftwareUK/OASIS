namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Avatar
{
    /// <summary>Body of POST api/avatar/authenticate-token. The token travels in the body, never in the URL.</summary>
    public class AuthenticateTokenRequest
    {
        public string JWTToken { get; set; }
    }
}
