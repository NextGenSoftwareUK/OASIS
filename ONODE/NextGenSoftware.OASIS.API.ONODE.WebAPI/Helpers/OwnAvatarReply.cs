using System;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>
    /// The reply of a route that finds an avatar by one of its keys. Only its owner or a Wizard gets it; everyone else gets
    /// the reply a missing avatar gets, so the route says nothing about which keys are registered.
    /// </summary>
    internal static class OwnAvatarReply
    {
        internal const string NotFound = "No avatar of yours was found for that key.";

        internal static OASISResult<IAvatar> For(OASISResult<IAvatar> found, Guid callerId, bool callerIsWizard)
        {
            if (callerIsWizard)
                return found;

            if (found?.Result != null && !found.IsError && callerId != Guid.Empty && found.Result.Id == callerId)
                return found;

            return new OASISResult<IAvatar> { IsError = true, Message = NotFound };
        }
    }
}
