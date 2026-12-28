using System;
using System.Reflection;
using System.Threading.Tasks;
using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Requests;
using NextGenSoftware.OASIS.API.Core.Interfaces.NFT.Responses;
using NextGenSoftware.OASIS.API.Core.Objects.NFT;
using NextGenSoftware.OASIS.API.Core.Objects.NFT.Requests;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>
/// 10 NFTs asked for, the first is minted and its delivery fails, so the other 9 are given back. A repeat of the request
/// has to hold those 9 again under the limit. Uses the manager's hold and provider call with the real month record.
/// </summary>
public class NFTMintRetryCountTests
{
    private sealed class MonthAllowance(int limit) : IMintAllowance
    {
        public readonly MintAllowanceMonth Month = new();
        private static readonly DateTime Now = new(2026, 12, 25, 0, 0, 0, DateTimeKind.Utc);

        public Task<OASISResult<MintReserveOutcome>> ReserveAsync(Guid avatarId, MintMeter meter, int count, string idempotencyKey,
            string requestFingerprint, bool retrySafe = false)
        {
            (bool IsError, string ErrorCode, string Message) held;
            if (Month.Repeat(idempotencyKey, requestFingerprint) != null)
            {
                OASISResult<bool> resumed = Month.Resume(idempotencyKey, requestFingerprint, limit, Now);
                held = (resumed.IsError, resumed.ErrorCode, resumed.Message);
            }
            else
            {
                OASISResult<string> reserved = Month.Reserve(idempotencyKey, requestFingerprint, count, limit, Now);
                held = (reserved.IsError, reserved.ErrorCode, reserved.Message);
            }
            return Task.FromResult(held.IsError
                ? new OASISResult<MintReserveOutcome> { IsError = true, ErrorCode = held.ErrorCode, Message = held.Message }
                : new OASISResult<MintReserveOutcome>(new MintReserveOutcome(
                    new MintReservation(avatarId, meter, "2026-12", idempotencyKey, Month.Find(idempotencyKey).Open), null)));
        }

        public Task<OASISResult<bool>> SettleAsync(MintReservation reservation, int minted, int provenFailed, string completedResult)
            => Task.FromResult(new OASISResult<bool>(Month.Settle(reservation.OperationKey, minted, provenFailed, completedResult, Now)));

        public Task<OASISResult<MintAllowanceView>> GetAsync(Guid avatarId, MintMeter meter) => throw new NotSupportedException();
    }

    private static async Task MintOne(NFTManager.MintHold hold)
    {
        var request = new MintWeb3NFTRequest();
        var provider = new Mock<IOASISNFTProvider>(MockBehavior.Strict);
        provider.Setup(x => x.MintNFTAsync(request)).ReturnsAsync(new OASISResult<IWeb3NFTTransactionResponse>());
        hold.Track();
        await (Task<OASISResult<IWeb3NFTTransactionResponse>>)typeof(NFTManager)
            .GetMethod("MintSingleNFTAsync", BindingFlags.Static | BindingFlags.NonPublic)!
            .Invoke(null, new object[] { provider.Object, request })!;
    }

    [Theory]
    [InlineData(0, true)]
    [InlineData(9, false)]
    public async Task ARepeatAfterAFailedDeliveryStaysWithinTheLimit(int mintedElsewhere, bool allowed)
    {
        var allowance = new MonthAllowance(limit: 10);
        var avatar = Guid.NewGuid();
        Task<OASISResult<NFTManager.MintHold>> Open(string key, int count)
            => NFTManager.MintHold.OpenAsync(allowance, avatar, new[] { (MintMeter.Normal, count) }, key, "print-" + key, true);

        var first = (await Open("ten", 10)).Result;
        await MintOne(first);
        await first.SettleAsync();
        allowance.Month.Used.Should().Be(1);

        if (mintedElsewhere > 0)
        {
            var other = (await Open("other", mintedElsewhere)).Result;
            for (int i = 0; i < mintedElsewhere; i++)
                await MintOne(other);
            await other.SettleAsync();
        }

        var repeat = await Open("ten", 10);
        repeat.IsError.Should().Be(!allowed);
        if (allowed)
        {
            // The repeat runs all 10 again: the journal replays the first, and the count does not include it twice.
            for (int i = 0; i < 10; i++)
                await MintOne(repeat.Result);
            await repeat.Result.SettleAsync();
        }

        allowance.Month.Used.Should().Be(10);
        allowance.Month.Reserved.Should().Be(0);
    }
}
