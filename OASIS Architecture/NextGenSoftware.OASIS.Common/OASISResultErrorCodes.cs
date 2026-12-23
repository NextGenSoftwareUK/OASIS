namespace NextGenSoftware.OASIS.Common;

public static class OASISResultErrorCodes
{
    // Authoritative absence after a successful store read, not an I/O failure.
    public const string RecordNotFound = "OASIS_RECORD_NOT_FOUND";
    public const string AmbiguousIdentity = "OASIS_IDENTITY_AMBIGUOUS";
        public const string AvatarSaveUnavailable = "AVATAR_SAVE_UNAVAILABLE";
        // The account was changed by another request after the caller loaded it, so the store refused the save. Never fail over; load it again and retry.
        public const string AvatarSaveConflict = "AVATAR_SAVE_CONFLICT";
        public const string AvatarSaveConflictMessage = "The account was changed by another request. Load it again and retry.";
}
