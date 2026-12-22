using System;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests
{
    public class ExternalAccountLinkTests
    {
        [Fact] public void Claim_id_is_deterministic_per_account() => Assert.Equal(AvatarManager.ExternalAccountClaimId("google", "123"), AvatarManager.ExternalAccountClaimId("GOOGLE", "123"));
        [Fact] public void Claim_id_differs_by_subject_and_provider()
        {
            var a = AvatarManager.ExternalAccountClaimId("google", "123");
            Assert.NotEqual(a, AvatarManager.ExternalAccountClaimId("google", "124"));
            Assert.NotEqual(a, AvatarManager.ExternalAccountClaimId("github", "123"));
        }
        [Fact] public void Claim_id_is_never_empty() => Assert.NotEqual(Guid.Empty, AvatarManager.ExternalAccountClaimId("x", "1"));
        [Fact] public void Meta_key_is_prefixed_and_lower_case() => Assert.Equal("external.google", AvatarManager.ExternalAccountMetaKey("Google"));
        [Theory] [InlineData("")] [InlineData(" ")] [InlineData("a.b")] [InlineData("a b")] [InlineData("this-provider-name-is-way-too-long-to-be-valid")]
        public void Bad_provider_names_are_refused(string p) => Assert.Throws<ArgumentException>(() => AvatarManager.ExternalAccountMetaKey(p));
        [Fact] public void Claim_needs_a_subject() => Assert.Throws<ArgumentException>(() => AvatarManager.ExternalAccountClaimId("google", ""));
        [Fact] public void Claim_expires_quickly() => Assert.True(AvatarManager.ExternalAccountClaimLifetime <= TimeSpan.FromMinutes(2));
    }
}
