using System;
using System.Collections.Generic;
using System.Text;
using System.Text.Json;
using System.Threading.Tasks;
using FluentAssertions;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Founders;
using NextGenSoftware.OASIS.API.ONODE.WebAPI.Services.Subscription;
using NextGenSoftware.OASIS.Common;
using Solnet.Wallet;
using Xunit;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.UnitTests.Subscription;

public class FounderHoldingsTests
{
    private sealed class MemoryRecords : IFounderRecords
    {
        private readonly Dictionary<string, string> stored = new();

        public Task<OASISResult<TResult>> UpdateAsync<TRecord, TResult>(string kind, string key,
            Func<TRecord, (TRecord Save, OASISResult<TResult> Answer)> decide) where TRecord : class
        {
            lock (stored)
            {
                stored.TryGetValue(kind + key, out var json);
                var (save, answer) = decide(json == null ? null : JsonSerializer.Deserialize<TRecord>(json));
                if (save != null && !answer.IsError)
                    stored[kind + key] = JsonSerializer.Serialize(save);
                return Task.FromResult(answer);
            }
        }
    }

    private sealed class Chain : INftOwners
    {
        public string Owner;
        public bool Down;
        public Task<string> OwnerOfAsync(string mintAddress) => Down ? throw new InvalidOperationException("down") : Task.FromResult(Owner);
    }

    private readonly Chain chain = new();
    private DateTime now = new(2026, 12, 10, 0, 0, 0, DateTimeKind.Utc);
    private readonly FounderHoldings holdings;
    private readonly string mint = new Account().PublicKey.Key;

    public FounderHoldingsTests() => holdings = new FounderHoldings(new MemoryRecords(), chain, () => now);

    private async Task<Account> Prove(Guid avatar)
    {
        var wallet = new Account();
        var challenge = await holdings.ChallengeAsync(avatar);
        var signature = Convert.ToBase64String(wallet.Sign(Encoding.UTF8.GetBytes(challenge.Result)));
        (await holdings.ProveWalletAsync(avatar, wallet.PublicKey.Key, signature)).IsError.Should().BeFalse();
        (await holdings.ProveWalletAsync(avatar, wallet.PublicKey.Key, signature)).IsError.Should().BeTrue("a challenge works once");
        return wallet;
    }

    [Fact]
    public async Task ATierCannotBeSoldPastItsSupplyAndAResentSaleTakesNoPlace()
    {
        for (int i = 0; i < 20; i++)
            (await holdings.RecordSaleAsync($"order-{i}", i == 0 ? mint : new Account().PublicKey.Key, FounderTier.Genesis, "mainnet")).IsError.Should().BeFalse();

        (await holdings.RecordSaleAsync("order-0", mint, FounderTier.Genesis, "mainnet")).IsError.Should().BeFalse();
        (await holdings.RecordSaleAsync("order-20", new Account().PublicKey.Key, FounderTier.Genesis, "mainnet")).ErrorCode.Should().Be(FounderHoldings.SaleRefusedCode);
        (await holdings.RecordSaleAsync("order-21", new Account().PublicKey.Key, FounderTier.Genesis, "devnet")).IsError.Should().BeFalse();
    }

    [Fact]
    public async Task ATypedAddressOrAnotherWalletsSignatureProvesNothing()
    {
        var avatar = Guid.NewGuid();
        var challenge = await holdings.ChallengeAsync(avatar);
        var signature = Convert.ToBase64String(new Account().Sign(Encoding.UTF8.GetBytes(challenge.Result)));
        (await holdings.ProveWalletAsync(avatar, new Account().PublicKey.Key, signature)).IsError.Should().BeTrue();
    }

    [Fact]
    public async Task OnlySoldNftsOwnedNowByAProvenWalletCount()
    {
        var avatar = Guid.NewGuid();
        var wallet = await Prove(avatar);
        chain.Owner = wallet.PublicKey.Key;
        (await holdings.ClaimAsync(avatar, mint)).IsError.Should().BeTrue("the shop did not sell it");

        (await holdings.RecordSaleAsync("order-1", mint, FounderTier.Genesis, "mainnet")).Result.Should().BeTrue();
        (await holdings.RecordSaleAsync("order-1", mint, FounderTier.Genesis, "mainnet")).IsError.Should().BeFalse();
        (await holdings.RecordSaleAsync("order-2", mint, FounderTier.Genesis, "mainnet")).ErrorCode.Should().Be(FounderHoldings.SaleRefusedCode);
        (await holdings.ClaimAsync(avatar, mint)).Result.Should().Be(FounderTier.Genesis);
        (await holdings.TierAsync(avatar)).Result.Should().Be(FounderTier.Genesis);

        chain.Owner = new Account().PublicKey.Key;
        (await holdings.TierAsync(avatar)).Result.Should().BeNull("a sold NFT stops counting");

        chain.Down = true;
        (await holdings.TierAsync(avatar)).Message.Should().Be(FounderHoldings.CannotCheckMessage);
    }

    [Fact]
    public async Task ATransferredNftCountsForItsNewHolderFromTheNextMonthIfAlreadyUsed()
    {
        var first = Guid.NewGuid();
        var second = Guid.NewGuid();
        await holdings.RecordSaleAsync("order-1", mint, FounderTier.CoreBuilder, "mainnet");
        chain.Owner = (await Prove(first)).PublicKey.Key;
        await holdings.ClaimAsync(first, mint);
        (await holdings.TierAsync(first)).Result.Should().Be(FounderTier.CoreBuilder);

        chain.Owner = (await Prove(second)).PublicKey.Key;
        (await holdings.ClaimAsync(second, mint)).IsError.Should().BeFalse();
        (await holdings.TierAsync(second)).Result.Should().BeNull();
        (await holdings.TierAsync(first)).Result.Should().BeNull();

        now = now.AddMonths(1);
        (await holdings.TierAsync(second)).Result.Should().Be(FounderTier.CoreBuilder);
    }
}
