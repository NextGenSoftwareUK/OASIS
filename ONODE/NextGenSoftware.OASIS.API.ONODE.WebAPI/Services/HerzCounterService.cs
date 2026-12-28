using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Services
{
    /// <summary>Global sequential counter for HerzID member numbers.</summary>
    public interface IHerzCounterService
    {
        /// <summary>Returns the next member number, unique across every ONODE instance. Throws when storage cannot issue one.</summary>
        Task<int> NextValueAsync();
    }

    /// <summary>
    /// One counter holon, incremented through <see cref="HolonManager.UpdateRecordAsync{T}"/>. On a provider with
    /// revision-checked writes two instances can never issue the same number; on one without, numbers are unique within an
    /// instance only. When the counter cannot be written, no number is issued.
    /// </summary>
    public sealed class DistributedHerzCounterService : IHerzCounterService
    {
        /// <summary>The identity the counter record is written as. It belongs to the system, not to the registering avatar.</summary>
        private static readonly Guid CounterWriterId = new Guid("00000000-0000-0000-0000-4845525A0001");

        /// <summary>The counter record's id. Only the host that holds the key can work it out.</summary>
        public static Guid GetCounterHolonId(string recordIdKey) => SystemRecordIds.Derive(recordIdKey, "herz-counter", "1");
        public const string CounterMetaKey = "HerzSequentialCounter";

        private readonly Func<HolonManager> _holons;

        public DistributedHerzCounterService() => _holons = () => HolonManager.Instance;

        public DistributedHerzCounterService(HolonManager holons)
        {
            if (holons == null) throw new ArgumentNullException(nameof(holons));
            _holons = () => holons;
        }

        public async Task<int> NextValueAsync()
        {
            var holons = _holons();
            var recordIdKey = holons.OASISDNA?.OASIS?.Security?.RecordIdKey;
            if (string.IsNullOrWhiteSpace(recordIdKey))
                throw new InvalidOperationException($"No HerzID member number could be issued ({SystemRecordIds.KeyMissingCode}): {SystemRecordIds.KeyMissingMessage}");
            var counterId = GetCounterHolonId(recordIdKey);
            var issued = await holons.UpdateRecordAsync<int>(counterId, CounterWriterId, CounterWriterId, stored => Increment(counterId, stored));
            if (issued.IsError)
                throw new InvalidOperationException($"No HerzID member number could be issued: {issued.Message}", issued.Exception);
            return issued.Result;
        }

        private static OASISResult<SystemRecordDecision<int>> Increment(Guid counterId, IHolon stored)
        {
            var current = 0;
            // No ordinary save may carry the counter key, so a record without it was planted by someone and is replaced.
            // Ours with a damaged number is refused, so numbers never restart.
            object value = null;
            var ours = stored?.MetaData != null && stored.MetaData.TryGetValue(CounterMetaKey, out value);
            if (ours && !int.TryParse(value?.ToString(), out current))
                return new OASISResult<SystemRecordDecision<int>>
                {
                    IsError = true,
                    Message = $"The HerzID counter record {counterId} does not hold a number."
                };

            var next = checked(current + 1);
            var record = ours ? stored : new Holon
            {
                Id = counterId,
                Name = "HerzID Sequential Counter",
                HolonType = HolonType.Holon,
                CreatedByAvatarId = CounterWriterId,
                MetaData = new Dictionary<string, object>()
            };
            record.MetaData[CounterMetaKey] = next.ToString();
            return new OASISResult<SystemRecordDecision<int>>(SystemRecordDecision<int>.Write(record, next));
        }
    }
}
