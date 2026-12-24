using System;
using System.Text.Json;
using FluentAssertions;
using NextGenSoftware.OASIS.API.Core.Helpers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests
{
    public class ReplySecretsTests
    {
        private static readonly Guid Owner = Guid.NewGuid();
        private const string Hash = "$2a$11$abcdefghijklmnopqrstuuMhCY8w7ZbQvJ0Xk3m0J1H9oTn5h3ye";

        private static string Avatar() => JsonSerializer.Serialize(new
        {
            Id = Owner,
            Username = "owner",
            Password = "stored-password",
            ResetToken = "stored-token",
            MetaData = new { web6_apikey_x = "stored-saved-key", colour = "blue" },
            ProviderWallets = new[] { new { AvatarId = Owner, PublicKey = "public", PrivateKey = "stored-key", SecretRecoveryPhrase = "stored-words" } }
        });

        [Fact]
        public void AnotherCallerGetsNoSecrets() =>
            ReplySecrets.Clean(Avatar(), Guid.NewGuid(), false).Should()
                .NotContain("stored-").And.Contain("public").And.Contain("blue");

        [Fact]
        public void TheOwnerGetsTheirWalletKeysButNeverThePasswordOrToken() =>
            ReplySecrets.Clean(Avatar(), Owner, true).Should()
                .Contain("stored-key").And.Contain("stored-words")
                .And.NotContain("stored-password").And.NotContain("stored-token").And.NotContain("stored-saved-key");

        [Fact]
        public void JsonHeldInsideAStringIsCleanedToo() =>
            ReplySecrets.Clean(JsonSerializer.Serialize(new { Result = Avatar() }), Guid.NewGuid(), false)
                .Should().NotContain("stored-");

        [Fact]
        public void APasswordHashNeverLeavesUnderAnyName()
        {
            ReplySecrets.Clean(Hash, Owner, true).Should().BeEmpty();
            ReplySecrets.Clean(JsonSerializer.Serialize(new { value = Hash }), Owner, true).Should().NotContain("$2a$");
            ReplySecrets.Clean(JsonSerializer.Serialize(new[] { Hash }), Owner, true).Should().NotContain("$2a$");
        }

        [Fact]
        public void AnUnownedWalletIsKeptOnlyForARequestAboutTheCaller()
        {
            string wallet = JsonSerializer.Serialize(new { AvatarId = Guid.Empty, PublicKey = "public", PrivateKey = "stored-key" });

            ReplySecrets.Clean(wallet, Owner, false).Should().NotContain("stored-key");
            ReplySecrets.Clean(wallet, Owner, true).Should().Contain("stored-key");
        }

        [Fact]
        public void AKeyPairJustGeneratedIsReturned() =>
            ReplySecrets.Clean(JsonSerializer.Serialize(new { PublicKey = "public", PrivateKey = "new-key" }), Owner, false)
                .Should().Contain("new-key");

        [Fact]
        public void TextThatMentionsNothingSecretIsTheSameString()
        {
            const string text = "{ \"a\": 1 }";
            ReplySecrets.Clean(text, Owner, false).Should().BeSameAs(text);
            ReplySecrets.Clean("plain words about a password", Owner, false).Should().Be("plain words about a password");
        }
    }
}
