using NextGenSoftware.OASIS.API.Core.Enums;

namespace NextGenSoftware.OASIS.API.ONODE.WebAPI.Security
{
    /// <summary>
    /// The rule for a REST operation that can send a chain transaction signed and paid for by this node's own key:
    /// Wizard avatars only, as for mint-nft. Put it on every such route. The generated GraphQL and gRPC operations run
    /// the REST route, so they follow it too; hand-written GraphQL fields and gRPC methods are Wizard-only unless
    /// <see cref="ApiSurfaceAuthorization"/> lists them, and these must never be listed.
    /// </summary>
    public sealed class ServerPaidChainWriteAttribute : global::AuthorizeAttribute
    {
        public const string MintingRefusal = "NFT minting requires an active subscription. Please upgrade to a paid plan to use this feature.";

        /// <summary>What a signed-in caller without a Wizard account is told.</summary>
        public string Refusal { get; set; } = MintingRefusal;

        public ServerPaidChainWriteAttribute() : base(AvatarType.Wizard) { }

        protected override string ForbiddenMessage(string requiredTypes, AvatarType callerType) => Refusal;
    }
}
