using System;
using System.Collections.Generic;
using System.Linq;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Core.Managers;
using Xunit;

namespace NextGenSoftware.OASIS.API.Core.UnitTests
{
    public class OwnedRecordTypesTests
    {
        public static IEnumerable<object[]> Types() => typeof(OwnedRecordTypes).GetFields()
            .Where(field => field.Name != nameof(OwnedRecordTypes.EntityTypeKey))
            .Select(field => new[] { field.GetRawConstantValue() });

        [Theory]
        [MemberData(nameof(Types))]
        public void EveryDeclaredTypeRefusesAnOrdinarySave(string type)
        {
            var holon = new Holon { Id = Guid.NewGuid() };
            holon.MetaData = new Dictionary<string, object> { [OwnedRecordTypes.EntityTypeKey] = type };

            Assert.Throws<SystemHolonWriteDeniedException>(() => SystemHolonWrites.Demand(holon));
            using (SystemHolonWrites.Enter())
                SystemHolonWrites.Demand(holon);
        }

        [Theory]
        [InlineData(OwnedRecordTypes.NftMintAttempt)]
        [InlineData("founderRecord")]
        public void AnOrdinarySaveCannotCarryAKeyAManagerReadsBy(string key)
        {
            var holon = new Holon { Id = Guid.NewGuid(), MetaData = new Dictionary<string, object> { [key] = "{}" } };
            Assert.Throws<SystemHolonWriteDeniedException>(() => SystemHolonWrites.Demand(holon));
        }
    }
}
