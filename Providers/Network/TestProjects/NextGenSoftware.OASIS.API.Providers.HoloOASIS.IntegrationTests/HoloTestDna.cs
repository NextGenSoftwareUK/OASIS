using System.Security.Cryptography;
using NextGenSoftware.OASIS.API.DNA;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.IntegrationTests;

/// <summary>Settings for providers in these tests, with one data encryption key made for the test run.</summary>
internal static class HoloTestDna
{
    private static readonly string Key = Convert.ToBase64String(RandomNumberGenerator.GetBytes(32));

    internal static OASISDNA Create() => new()
    {
        OASIS = new() { Security = new() { HolonDataEncryption = new() { Rijndael256Key = Key } } }
    };
}
