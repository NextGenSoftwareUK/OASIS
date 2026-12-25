using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>
    /// The rule for a REST operation that can move funds or destroy tokens with this node's own key: Wizard avatars
    /// only. Minting, which costs a fee and moves nothing of ours, uses <see cref="NftMintAttribute"/>. The generated
    /// GraphQL and gRPC operations run the REST route, so they follow it too; hand-written GraphQL fields and gRPC
    /// methods are Wizard-only unless <see cref="ApiSurfaceAuthorization"/> lists them.
    /// </summary>
    public sealed class ServerPaidChainWriteAttribute : global::AuthorizeAttribute
    {
        /// <summary>What a signed-in caller without a Wizard account is told.</summary>
        public string Refusal { get; set; } = "This operation needs a Wizard account.";

        public ServerPaidChainWriteAttribute() : base(AvatarType.Wizard) { }

        protected override string ForbiddenMessage(string requiredTypes, AvatarType callerType) => Refusal;
    }
}
