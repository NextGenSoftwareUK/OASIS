namespace NextGenSoftware.OASIS.Common;

public static class OASISResultErrorCodes
{
    // Authoritative absence after a successful store read, not an I/O failure.
    public const string RecordNotFound = "OASIS_RECORD_NOT_FOUND";
    public const string AmbiguousIdentity = "OASIS_IDENTITY_AMBIGUOUS";
    // The store refused an avatar write because another avatar holds the username or email. Never fail over.
    public const string AvatarNameTaken = "AVATAR_NAME_TAKEN";
        public const string AvatarNameStoreMisconfigured = "AVATAR_NAME_STORE_MISCONFIGURED";
        public const string AvatarSaveUnavailable = "AVATAR_SAVE_UNAVAILABLE";
        // The account was changed by another request after the caller loaded it, so the store refused the save. Never fail over; load it again and retry.
        public const string AvatarSaveConflict = "AVATAR_SAVE_CONFLICT";
        public const string AvatarSaveConflictMessage = "The account was changed by another request. Load it again and retry.";
}
