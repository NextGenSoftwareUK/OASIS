using HotChocolate.Types;
using NextGenSoftware.OASIS.API.Core.Helpers;
using NextGenSoftware.OASIS.API.Core.Interfaces;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.GraphQL.Types
{
    public class AvatarType : ObjectType<IAvatar>
    {
        protected override void Configure(IObjectTypeDescriptor<IAvatar> descriptor)
        {
            descriptor.Name("Avatar");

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

            descriptor.Field("avatarType")
                .Resolve(ctx => ctx.Parent<IAvatar>().AvatarType?.Value.ToString());

            // Implicit binding exposes every IAvatar property, so the response contract (AvatarJsonContracts) is applied
            // here as for REST: no password hash, reset token or stored refresh credentials in the schema; wallets without
            // their keys; the JWT and refresh token only on the response of the sign-in that issued them; and the
            // verification token only on the register reply that kept it for the caller (the register mutation keeps it
            // for a Wizard caller only).
            descriptor.Ignore(a => a.Password);
            descriptor.Ignore(a => a.ResetToken);
            descriptor.Ignore(a => a.RefreshTokens);
            descriptor.Field(a => a.VerificationToken).Resolve(ctx => AvatarJsonContracts.IssuedVerificationToken(ctx.Parent<IAvatar>()));
            descriptor.Field(a => a.JwtToken).Resolve(ctx => AvatarJsonContracts.IssuedJwtToken(ctx.Parent<IAvatar>()));
            descriptor.Field(a => a.RefreshToken).Resolve(ctx => AvatarJsonContracts.IssuedRefreshToken(ctx.Parent<IAvatar>()));
            descriptor.Field(a => a.ProviderWallets).Resolve(ctx => AvatarJsonContracts.WalletsWithoutKeys(ctx.Parent<IAvatar>()));
        }
    }
}
