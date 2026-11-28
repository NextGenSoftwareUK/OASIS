using Microsoft.VisualStudio.TestTools.UnitTesting;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Queries;
namespace NextGenSoftware.OASIS.API.Providers.Neo4jOASIS.IntegrationTests;
public sealed partial class CqlV1Web4NativeTests
{
    public class FragmentBaseRecord:Holon {public int Rating {get;set;}}
    public sealed class FragmentCatRecord:FragmentBaseRecord {public int Lives {get;set;}}
    public sealed class FragmentDogRecord:FragmentBaseRecord {public string Breed {get;set;}="";}
    private static CosmicModelBuilder TypeFragmentBuilder()
    {
        var builder=new CosmicModelBuilder();
        builder.Entity<FragmentBaseRecord>().Property(row=>row.Rating).HasMetadataKey("base_rating");
        builder.Entity<FragmentBaseRecord>().HasDiscriminator("fragment_kind")
            .HasValue<FragmentCatRecord>("cat").HasValue<FragmentDogRecord>("dog").UseTablePerType();
        builder.Entity<FragmentCatRecord>().Property(row=>row.Lives).HasMetadataKey("remaining_lives");
        builder.Entity<FragmentDogRecord>().Property(row=>row.Breed).HasMetadataKey("dog_breed");
        return builder;
    }
    [TestMethod]
    public void TypeFragmentModelCapturesAliasesInheritanceAndNativeRefusal()
    {
        var builder=TypeFragmentBuilder();var built=builder.Build();Assert.IsFalse(built.IsError,built.Message+built.Exception);
        var model=built.Result;Assert.IsTrue(model.UsesTypeFragments);
        var identityKey="11111111111111111111111111111111";
        Assert.AreEqual(Guid.Parse("12345678-9abc-def0-1234-56789abcdef0"),CosmicTypeFragmentIdentity.Create(Guid.Parse("01234567-89ab-cdef-0123-456789abcdef"),identityKey));
        Assert.AreEqual(Guid.Parse("11111111-1111-1111-1111-111111111111"),CosmicTypeFragmentIdentity.Create(Guid.Parse("ffffffff-ffff-ffff-ffff-ffffffffffff"),identityKey));
        Assert.ThrowsException<ArgumentException>(()=>CosmicTypeFragmentIdentity.Create(Guid.Empty,identityKey));
        var cat=model.TypeFragments(typeof(FragmentCatRecord)).Single();var dog=model.TypeFragments(typeof(FragmentDogRecord)).Single();
        Assert.AreNotEqual(cat.Name,dog.Name);CollectionAssert.AreEqual(new[]{nameof(FragmentCatRecord.Lives)},cat.Properties.Select(property=>property.Name).ToArray());
        Assert.AreEqual(cat.PartId(Guid.Parse("01234567-0123-0123-0123-0123456789ab")),model.SplitParts(typeof(FragmentCatRecord)).Single().PartId(Guid.Parse("01234567-0123-0123-0123-0123456789ab")));
        var root=CosmicQuery<FragmentCatRecord>.Create().WithModel(model);Assert.IsFalse(root.IsError,root.Message);
        var filtered=root.Result.Where(row=>row.Lives>0);Assert.IsFalse(filtered.IsError,filtered.Message);
        var ordered=filtered.Result.OrderBy(row=>row.Lives);Assert.IsFalse(ordered.IsError,ordered.Message);
        Assert.AreEqual("remaining_lives",ordered.Result.Orderings.Single().Path.Fragment.MetadataKey);
        var common=root.Result.OrderBy(row=>row.Rating);Assert.IsFalse(common.IsError,common.Message);
        Assert.IsNull(common.Result.Orderings.Single().Path.Fragment);Assert.AreEqual("base_rating",common.Result.Orderings.Single().Path.Segments.Single());
        var capabilities=new CosmicQueryCapabilities(CosmicQueryFeatures.And|CosmicQueryFeatures.Metadata|CosmicQueryFeatures.Ordering,
            new[]{typeof(int),typeof(string)},Enum.GetValues<CosmicQueryComparisonOperator>());
        Assert.IsTrue(capabilities.Admit(ordered.Result).IsError,"A model definition must not enroll an ordinary provider.");
        var copied=model.WithoutQueryFilters();Assert.IsTrue(copied.UsesTypeFragments);Assert.AreSame(cat,copied.TypeFragments(typeof(FragmentCatRecord)).Single());
        builder.Entity<FragmentCatRecord>().Property(row=>row.Lives).HasMetadataKey("changed_later");
        var unchanged=CosmicQuery<FragmentCatRecord>.Create().WithModel(model).Result.OrderBy(row=>row.Lives);
        Assert.AreEqual("remaining_lives",unchanged.Result.Orderings.Single().Path.Fragment.MetadataKey);
        Assert.ThrowsException<NotSupportedException>(()=>((IList<System.Reflection.PropertyInfo>)cat.Properties).Clear());
    }
    [TestMethod]
    public void TypeFragmentModelRejectsDuplicateOwnershipAndDiscriminatorAliases()
    {
        var overlap=TypeFragmentBuilder();overlap.Entity<FragmentCatRecord>().SplitInto("manual",row=>row.Lives);
        Assert.IsTrue(overlap.Build().IsError,"One slot cannot be owned by a type segment and an explicit split part.");
        var collision=TypeFragmentBuilder();collision.Entity<FragmentCatRecord>().Property(row=>row.Lives).HasMetadataKey("fragment_kind");
        Assert.IsTrue(collision.Build().IsError,"A fragment alias cannot replace hierarchy identity metadata.");
    }
}
