using System;
using System.Collections.Generic;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using Newtonsoft.Json;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Helpers
{
    /// <summary>The Idempotency-Key of a reward request, so that a resend after a lost reply is applied once.</summary>
    public static class RewardOperation
    {
        private const string XpLedgerKey = "XP.OperationLedger.v1";
        private const int XpLedgerSize = 200;

        /// <summary>The operation id of the key, or <see cref="Guid.Empty"/> when the request has none.</summary>
        public static Guid Id(string idempotencyKey) =>
            string.IsNullOrWhiteSpace(idempotencyKey) ? Guid.Empty
            : Guid.TryParse(idempotencyKey, out var id) ? id
            : new Guid(SHA256.HashData(Encoding.UTF8.GetBytes(idempotencyKey)).AsSpan(0, 16));

        /// <summary>
        /// Adds the XP to the detail and records the operation beside it, to be saved together. False when this operation
        /// was already applied, so nothing changed.
        /// </summary>
        public static bool AddXp(IAvatarDetail detail, int amount, Guid operationId)
        {
            detail.MetaData ??= new Dictionary<string, object>();
            var applied = detail.MetaData.TryGetValue(XpLedgerKey, out var stored) && stored != null
                ? JsonConvert.DeserializeObject<List<Guid>>(stored.ToString()) ?? new List<Guid>()
                : new List<Guid>();

            if (operationId != Guid.Empty)
            {
                if (applied.Contains(operationId))
                    return false;
                applied.Add(operationId);
                detail.MetaData[XpLedgerKey] = JsonConvert.SerializeObject(applied.Skip(Math.Max(0, applied.Count - XpLedgerSize)));
            }

            detail.XP = Math.Max(0, detail.XP + amount);
            return true;
        }
    }
}
