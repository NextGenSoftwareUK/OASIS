using System.Collections.Generic;
using System.ComponentModel.DataAnnotations;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Social
{
    /// <summary>Body of POST api/social/register-social-provider. The access token is accepted only here, never in the URL.</summary>
    public class RegisterSocialProviderRequest
    {
        /// <summary>Name of the social provider (Facebook, Twitter, Instagram, LinkedIn, Mastodon and so on).</summary>
        [Required, StringLength(100, MinimumLength = 1)]
        public string ProviderName { get; set; }

        /// <summary>Access token for the provider. Kept by the server and never returned by the API.</summary>
        [Required, StringLength(8192, MinimumLength = 1)]
        public string AccessToken { get; set; }

        /// <summary>Additional provider settings.</summary>
        public Dictionary<string, object> Settings { get; set; }
    }
}
