using System.ComponentModel.DataAnnotations;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Security
{
    public class ForgotPasswordRequest
    {
        [Required]
        [EmailAddress]
        public string Email { get; set; }

        /// <summary>
        /// Optional. The reset page the emailed link points to (with ?token= appended) instead of the default OASIS portal
        /// page. It must be one of the pages in the OASIS DNA Email.PasswordResetReturnHosts list: the exact https URL, with
        /// no query or fragment. Any other address is refused.
        /// </summary>
        public string ReturnUrl { get; set; }
    }
}