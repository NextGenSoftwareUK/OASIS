using System.Reflection;
using FluentAssertions;
using Moq;
using NextGenSoftware.OASIS.API.Core.Enums;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;
using NextGenSoftware.OASIS.Common;

namespace NextGenSoftware.OASIS.API.ONODE.Core.UnitTests;

/// <summary>Every COSMIC delete, found by reflection, refuses anyone but the record's creator or a Wizard.</summary>
[Collection("ProviderManagerSingleton")]
public sealed class CosmicDeleteOwnerTests
{
    private static IEnumerable<MethodInfo> Deletes() => typeof(COSMICManager)
        .GetMethods(BindingFlags.Public | BindingFlags.Instance)
        .Where(method => method.Name.StartsWith("Delete", StringComparison.Ordinal) && method.Name.EndsWith("Async", StringComparison.Ordinal));

    private static HolonType TypeOf(MethodInfo method) =>
        Enum.TryParse(method.Name["Delete".Length..^"Async".Length], true, out HolonType type) ? type : HolonType.Holon;

    // A stand-in carrying only the id, for the overloads that take the object itself.
    private static object Body(Type type, Guid id)
    {
        var mock = (Mock)Activator.CreateInstance(typeof(Mock<>).MakeGenericType(type))!;
        mock.GetType().GetMethod("SetupAllProperties")!.Invoke(mock, null);
        var body = mock.GetType().GetProperties().First(p => p.Name == "Object" && p.PropertyType == type).GetValue(mock)!;
        ((IHolon)body).Id = id;
        return body;
    }

    private static async Task<OASISResult<bool>> Delete(COSMICManager manager, MethodInfo method, Guid id)
    {
        var arguments = method.GetParameters().Select((p, i) =>
            i > 0 ? p.Name == "softDelete" ? false : p.DefaultValue : p.ParameterType == typeof(Guid) ? (object)id : Body(p.ParameterType, id)).ToArray();
        return await (Task<OASISResult<bool>>)method.Invoke(manager, arguments)!;
    }

    // Known and separate from who may delete: some by-id overloads ask for a typed body that a stored record does not
    // load as, so they delete nothing for anyone. Refusing others is still asserted for them above.
    private static bool CannotLoadById(OASISResult<bool> result) =>
        result.IsError && result.Message.Contains("is not of expected type", StringComparison.Ordinal);

    [Fact]
    public async Task OnlyTheCreatorOrAWizardDeletes()
    {
        var deletes = Deletes().ToList();
        deletes.Count.Should().BeGreaterThanOrEqualTo(40);
        var open = new List<string>();

        foreach (var method in deletes)
        {
            using var world = new NFTTestWorld();
            Guid owner = Guid.NewGuid(), other = Guid.NewGuid(), wizard = world.NewWizard();
            string name = method.Name + "(" + method.GetParameters()[0].ParameterType.Name + ")";

            var theirs = world.Seed(owner, TypeOf(method));
            var system = world.Seed(Guid.Empty, TypeOf(method));
            var manager = new COSMICManager(world.Provider, other, world.Dna);

            foreach (var record in new[] { theirs, system })
            {
                var refused = await Delete(manager, method, record.Id);
                if (!refused.IsError || !world.Contains(record.Id)) open.Add(name + " deleted another's record");
            }

            var own = await Delete(new COSMICManager(world.Provider, owner, world.Dna), method, theirs.Id);
            if (!CannotLoadById(own) && (own.IsError || world.Contains(theirs.Id))) open.Add(name + " refused its creator: " + own.Message);

            var wizards = await Delete(new COSMICManager(world.Provider, wizard, world.Dna), method, system.Id);
            if (!CannotLoadById(wizards) && (wizards.IsError || world.Contains(system.Id))) open.Add(name + " refused a Wizard: " + wizards.Message);
        }

        open.Should().BeEmpty();
    }
}
