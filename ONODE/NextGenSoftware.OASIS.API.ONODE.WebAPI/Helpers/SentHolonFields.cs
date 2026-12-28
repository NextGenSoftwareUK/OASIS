using System;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>
    /// GraphQL and gRPC send only a few of a holon's fields. An update copies the ones sent onto the stored holon, so the
    /// rest (metadata, provider keys, owner and so on) are kept.
    /// </summary>
    public static class SentHolonFields
    {
        public static IHolon Apply(IHolon stored, string name, string description, string holonType,
            Guid parentHolonId = default, bool activate = false)
        {
            if (!string.IsNullOrEmpty(name)) stored.Name = name;
            if (!string.IsNullOrEmpty(description)) stored.Description = description;
            if (Enum.TryParse<HolonType>(holonType, true, out var type) && Enum.IsDefined(typeof(HolonType), type) &&
                type != HolonType.All && type != HolonType.Default)
                stored.HolonType = type;
            if (parentHolonId != Guid.Empty) stored.ParentHolonId = parentHolonId;
            // gRPC cannot tell "false" from "not sent", so an update never deactivates.
            if (activate) stored.IsActive = true;
            return stored;
        }
    }
}
