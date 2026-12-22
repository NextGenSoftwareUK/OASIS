using System;
using System.Collections.Generic;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>
    /// What a client may set when it grants an item to its own inventory (POST avatar/inventory and the hosted-sync
    /// InventoryItem command): plain fields only. NFT links, a value and a rarity are never taken from the client; NFT-backed
    /// items come through the GeoNFT collection command, which loads the NFT on the server.
    /// </summary>
    public static class InventoryClientGrantPolicy
    {
        public const string ErrorCode = "INVENTORY_CLIENT_FIELD_REFUSED";
        public const string ValueProperty = "OurWorld.Value";
        public const int MaxQuantity = 1000;

        /// <summary>Returns null when the grant is plain, otherwise the message naming the refused field.</summary>
        public static string Check(Guid nftId, Guid geoNftId, string rarity, decimal value, int quantity,
            IEnumerable<string> propertyKeys = null)
        {
            if (nftId != Guid.Empty) return Refused("NftId");
            if (geoNftId != Guid.Empty) return Refused("GeoNftId");
            if (!string.IsNullOrWhiteSpace(rarity)) return Refused("Rarity");
            if (value != 0m) return Refused("Value");
            if (propertyKeys != null)
                foreach (string key in propertyKeys)
                    if (string.Equals(key, ValueProperty, StringComparison.OrdinalIgnoreCase)) return Refused("Value");
            if (quantity < 0 || quantity > MaxQuantity)
                return $"{ErrorCode}: Quantity must be between 0 and {MaxQuantity}.";
            return null;
        }

        private static string Refused(string field)
            => $"{ErrorCode}: {field} cannot be set by the client; NFT-backed items are granted through the GeoNFT collection command.";
    }
}
