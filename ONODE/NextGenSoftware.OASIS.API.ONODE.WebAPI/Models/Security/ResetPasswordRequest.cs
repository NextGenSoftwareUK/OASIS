using System.ComponentModel.DataAnnotations;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Security
{
    public class ResetPasswordRequest
    {
        [Required]
        public string Token { get; set; }

        /// <summary>Not used: the token is the proof of ownership. Kept so existing callers that send it still work.</summary>
        public string OldPassword { get; set; }

        [Required]
        [MinLength(6)]
        public string NewPassword { get; set; }

        [Required]
        [Compare("NewPassword")]
        public string ConfirmNewPassword { get; set; }
    }
}