using System.ComponentModel.DataAnnotations;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Models.Security
{
    /// <summary>Starts an email change for the signed-in avatar.</summary>
    public class ChangeEmailRequest
    {
        /// <summary>The avatar's current password.</summary>
        [Required]
        public string CurrentPassword { get; set; }

        /// <summary>The new address; it receives a one-time confirmation code.</summary>
        [Required]
        [EmailAddress]
        public string NewEmail { get; set; }
    }

    /// <summary>Confirms a pending email change with the code mailed to the new address.</summary>
    public class ConfirmEmailChangeRequest
    {
        [Required]
        public string Code { get; set; }
    }

    /// <summary>Changes the signed-in avatar's password.</summary>
    public class ChangePasswordRequest
    {
        [Required]
        public string CurrentPassword { get; set; }

        [Required]
        [MinLength(6)]
        public string NewPassword { get; set; }
    }
}
