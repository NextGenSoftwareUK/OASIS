using System.Collections;
using System.Reflection;
using Newtonsoft.Json;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Interfaces;
using NextGenSoftware.OASIS.API.Core.Managers;
using NextGenSoftware.OASIS.API.ONODE.Core.Managers;

namespace NextGenSoftware.OASIS.API.ONODE.Core.IntegrationTests;

/// <summary>
/// Every list and dictionary a holon type declares is saved with one entry and loaded back by a real provider, and must
/// come back with the same content. Lists of holons are children, stored as their own records, and are not covered here.
/// </summary>
public sealed class StoredListRoundTripTests
{
    private static readonly Assembly[] Assemblies = { typeof(Holon).Assembly, typeof(OAPPManager).Assembly };

    public static IEnumerable<object[]> HolonTypes() => Assemblies
        .SelectMany(a => a.GetTypes())
        .Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false } && typeof(IHolon).IsAssignableFrom(t)
                    && t.GetConstructor(Type.EmptyTypes) != null && ListProperties(t).Any())
        .OrderBy(t => t.FullName)
        .Select(t => new object[] { t });

    private static IEnumerable<PropertyInfo> ListProperties(Type type) => type
        .GetProperties(BindingFlags.Public | BindingFlags.Instance)
        .Where(p => p.CanRead && p.GetSetMethod() != null && p.GetIndexParameters().Length == 0
                    && p.GetCustomAttribute<JsonIgnoreAttribute>() == null
                    && p.PropertyType != typeof(string) && p.PropertyType != typeof(byte[])
                    && typeof(IEnumerable).IsAssignableFrom(p.PropertyType)
                    && p.PropertyType.IsGenericType
                    && !p.PropertyType.GetGenericArguments().Any(a => typeof(IHolon).IsAssignableFrom(a)));

    [Theory]
    [MemberData(nameof(HolonTypes))]
    public async Task EveryStoredListLoadsAsItWasSaved(Type type)
    {
        using var rig = await LocalFileRig.StartAsync();
        var holon = (IHolon)Activator.CreateInstance(type)!;
        holon.Name = "list round trip";
        var expected = new Dictionary<PropertyInfo, string>();
        foreach (var property in ListProperties(type))
        {
            var value = WithOneEntry(property.PropertyType);
            if (value == null) continue;
            property.SetValue(holon, value);
            expected[property] = JsonConvert.SerializeObject(value);
        }
        if (expected.Count == 0) return;

        var manager = new HolonManager(rig.Store, rig.Dna);
        var loaded = await (Task<IHolon>)typeof(StoredListRoundTripTests)
            .GetMethod(nameof(SaveAndLoadAsync), BindingFlags.NonPublic | BindingFlags.Static)!
            .MakeGenericMethod(type).Invoke(null, new object[] { manager, holon })!;

        var lost = expected.Where(pair => JsonConvert.SerializeObject(pair.Key.GetValue(loaded)) != pair.Value)
            .Select(pair => $"{pair.Key.Name}: saved {pair.Value}, loaded {JsonConvert.SerializeObject(pair.Key.GetValue(loaded))}")
            .ToList();
        Assert.True(lost.Count == 0, type.Name + " did not load what it saved:\n" + string.Join("\n", lost));
    }

    private static async Task<IHolon> SaveAndLoadAsync<T>(HolonManager manager, IHolon holon) where T : IHolon, new()
    {
        var saved = await manager.SaveHolonAsync<T>(holon, Guid.NewGuid(), saveChildren: false);
        Assert.False(saved.IsError, saved.Message);
        var loaded = await manager.LoadHolonAsync<T>(saved.Result.Id);
        Assert.False(loaded.IsError, loaded.Message);
        return loaded.Result;
    }

    private static object? WithOneEntry(Type collectionType)
    {
        var arguments = collectionType.GetGenericArguments();
        if (arguments.Length == 2)
        {
            var dictionaryType = typeof(Dictionary<,>).MakeGenericType(arguments);
            if (!collectionType.IsAssignableFrom(dictionaryType)) return null;
            var key = Sample(arguments[0]);
            var value = Sample(arguments[1]);
            if (key == null || value == null) return null;
            var dictionary = (IDictionary)Activator.CreateInstance(dictionaryType)!;
            dictionary.Add(key, value);
            return dictionary;
        }

        var listType = typeof(List<>).MakeGenericType(arguments[0]);
        var item = Sample(arguments[0]);
        if (!collectionType.IsAssignableFrom(listType) || item == null) return null;
        var list = (IList)Activator.CreateInstance(listType)!;
        list.Add(item);
        return list;
    }

    private static object? Sample(Type type)
    {
        type = Nullable.GetUnderlyingType(type) ?? type;
        if (type == typeof(string) || type == typeof(object)) return "entry";
        if (type == typeof(Guid)) return Guid.Parse("11111111-2222-3333-4444-555555555555");
        if (type == typeof(DateTime)) return new DateTime(2026, 1, 2, 3, 4, 5, DateTimeKind.Utc);
        if (type.IsEnum) return Enum.GetValues(type).GetValue(Enum.GetValues(type).Length - 1);
        if (type.IsPrimitive || type == typeof(decimal)) return Convert.ChangeType(1, type);

        var concrete = type is { IsClass: true, IsAbstract: false } ? type : Assemblies.SelectMany(a => a.GetTypes())
            .Where(t => t is { IsClass: true, IsAbstract: false, IsGenericTypeDefinition: false } && type.IsAssignableFrom(t)
                        && t.GetConstructor(Type.EmptyTypes) != null)
            .OrderBy(t => t.FullName).FirstOrDefault();
        return concrete?.GetConstructor(Type.EmptyTypes) == null ? null : Activator.CreateInstance(concrete);
    }
}
