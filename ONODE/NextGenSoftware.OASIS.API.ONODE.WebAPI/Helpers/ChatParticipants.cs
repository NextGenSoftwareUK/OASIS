using System;
using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>A new chat session always includes the authenticated caller, who is its first participant (the creation write is attributed to them).</summary>
    public static class ChatParticipants
    {
        public const string NotAParticipantMessage = "The authenticated avatar must be a participant in the new chat session.";

        public static bool TryPutCallerFirst(List<Guid> participantIds, Guid caller)
        {
            if (participantIds == null || !participantIds.Contains(caller)) return false;
            participantIds.RemoveAll(id => id == caller);
            participantIds.Insert(0, caller);
            return true;
        }
    }
}
