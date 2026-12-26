using HotChocolate.Types;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Security.Mfa;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL.Types
{
    public class AvatarType : ObjectType<IAvatar>
    {
        protected override void Configure(IObjectTypeDescriptor<IAvatar> descriptor)
        {
            descriptor.Name("Avatar");
            // The schema is the fields below and nothing else: IAvatar also carries credentials, holon internals and
            // provider keys, which implicit binding would add as fields whenever the interface grows.
            descriptor.BindFieldsExplicitly();

            descriptor.Field(a => a.AvatarId).Name("id");
            descriptor.Field(a => a.Username).Name("username");
            descriptor.Field(a => a.Email).Name("email");
            descriptor.Field(a => a.FirstName).Name("firstName");
            descriptor.Field(a => a.LastName).Name("lastName");
            descriptor.Field(a => a.FullName).Name("fullName");
            descriptor.Field(a => a.Title).Name("title");
            descriptor.Field(a => a.IsVerified).Name("isVerified");
            descriptor.Field(a => a.IsBeamedIn).Name("isBeamedIn");
            descriptor.Field(a => a.DID).Name("did");
            descriptor.Field(a => a.DIDPublicKey).Name("didPublicKey");
            descriptor.Field(a => a.FullNameWithTitle).Name("fullNameWithTitle");
            descriptor.Field(a => a.Description).Name("description");
            descriptor.Field(a => a.AcceptTerms).Name("acceptTerms");
            descriptor.Field(a => a.Verified).Name("verified");
            descriptor.Field(a => a.LastBeamedIn).Name("lastBeamedIn");
            descriptor.Field(a => a.LastBeamedOut).Name("lastBeamedOut");
            descriptor.Field(a => a.IsActive).Name("isActive");
            descriptor.Field(a => a.CreatedDate).Name("createdDate");
            descriptor.Field(a => a.ModifiedDate).Name("modifiedDate");
            descriptor.Field(a => a.ProviderUsername).Name("providerUsername");
            descriptor.Field(a => a.BiometricEnrolled).Name("biometricEnrolled");
            descriptor.Field(a => a.HerzId).Name("herzId");
            descriptor.Field(a => a.HerzCountryCode).Name("herzCountryCode");
            descriptor.Field(a => a.HerzSequentialNumber).Name("herzSequentialNumber");
            descriptor.Field(a => a.HerzClearanceLevel).Name("herzClearanceLevel");
            descriptor.Field(a => a.HerzVoucherId).Name("herzVoucherId");
            descriptor.Field(a => a.HerzVouchesRemaining).Name("herzVouchesRemaining");
            descriptor.Field(a => a.HerzIdAssignedDate).Name("herzIdAssignedDate");
            descriptor.Field(a => a.HerzQeaProfile).Name("herzQeaProfile");

            // A pending second sign-in step (authenticate on an avatar with MFA): send mfaChallengeToken to authenticateMfa.
            descriptor.Field("mfaRequired").Type<NonNullType<BooleanType>>()
                .Resolve(ctx => AvatarSecondFactor.IsChallenge(ctx.Parent<IAvatar>()));
            descriptor.Field("mfaChallengeToken").Type<StringType>()
                .Resolve(ctx => AvatarSecondFactor.IsChallenge(ctx.Parent<IAvatar>())
                    && ctx.Parent<IAvatar>().MetaData.TryGetValue(AvatarSecondFactor.ChallengeKey, out var token) ? token?.ToString() : null);

            descriptor.Field("avatarType")
                .Resolve(ctx => ctx.Parent<IAvatar>().AvatarType?.Value.ToString());

            // The response contract (AvatarJsonContracts) as for REST: no password hash, reset token or stored refresh
            // credentials (they are not fields at all); wallets without their keys; the JWT and refresh token only on the
            // response of the sign-in that issued them; and the verification token only on the register reply that kept it
            // for the caller (the register mutation keeps it for a Wizard caller only).
            descriptor.Field(a => a.VerificationToken).Resolve(ctx => AvatarJsonContracts.IssuedVerificationToken(ctx.Parent<IAvatar>()));
            descriptor.Field(a => a.JwtToken).Resolve(ctx => AvatarJsonContracts.IssuedJwtToken(ctx.Parent<IAvatar>()));
            descriptor.Field(a => a.RefreshToken).Resolve(ctx => AvatarJsonContracts.IssuedRefreshToken(ctx.Parent<IAvatar>()));
            descriptor.Field(a => a.ProviderWallets).Resolve(ctx => AvatarJsonContracts.WalletsWithoutKeys(ctx.Parent<IAvatar>()));
        }
    }
}
