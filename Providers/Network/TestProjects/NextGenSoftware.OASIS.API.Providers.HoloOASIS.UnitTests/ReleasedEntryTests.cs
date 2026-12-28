using System;
using System.Reflection;
using System.Threading.Tasks;
using NextGenSoftware.Holochain.HoloNET.Client.Interfaces;
using NextGenSoftware.OASIS.API.Core.Holons;
using NextGenSoftware.OASIS.API.Providers.HoloOASIS.Repositories;
using Xunit;

namespace NextGenSoftware.OASIS.API.Providers.HoloOASIS.UnitTests
{
    /// <summary>The shared client must not keep hold of an entry after the save or delete it was made for.</summary>
    public class ReleasedEntryTests
    {
        [Theory]
        [InlineData(true)]
        [InlineData(false)]
        public async Task EverySaveAndDeleteStopsListeningToTheSharedClient(bool useReflection)
        {
            var client = DispatchProxy.Create<IHoloNETClientAppAgent, CountingClient>();
            var counter = (CountingClient)(object)client;
            var repository = new GenericRepository(client, useReflection);

            await Task.Run(async () =>
            {
                var holon = new Holon { Id = Guid.NewGuid(), Name = "Released" };
                await repository.SaveAsync(HcObjectTypeEnum.Holon, holon);
                repository.Save(HcObjectTypeEnum.Holon, holon);
                await repository.DeleteAsync(HcObjectTypeEnum.Holon, "id", holon.Id.ToString());
                repository.Delete(HcObjectTypeEnum.Holon, "id", holon.Id.ToString());
            }).WaitAsync(TimeSpan.FromSeconds(60));

            Assert.True(counter.Added > 0, "No entry subscribed, so this test proves nothing.");
            Assert.Equal(0, counter.Listening);
            Assert.False(counter.ShutDown);
        }

        /// <summary>Counts event handlers, and answers every other call with an empty result, so no conductor is needed.</summary>
        public class CountingClient : DispatchProxy
        {
            public int Added { get; private set; }
            public int Listening { get; private set; }
            public bool ShutDown { get; private set; }

            protected override object Invoke(MethodInfo method, object[] args)
            {
                if (method.Name.StartsWith("add_", StringComparison.Ordinal)) { Added++; Listening++; return null; }
                if (method.Name.StartsWith("remove_", StringComparison.Ordinal)) { Listening--; return null; }
                if (method.Name.StartsWith("ShutdownHoloNET", StringComparison.Ordinal)) ShutDown = true;
                if (method.Name == "get_IsReadyForZomesCalls" || method.Name == "get_IsReadyForZomeCalls") return true;

                Type type = method.ReturnType;
                if (type == typeof(void)) return null;
                if (type == typeof(Task)) return Task.CompletedTask;
                if (type.IsGenericType && type.GetGenericTypeDefinition() == typeof(Task<>))
                {
                    Type result = type.GetGenericArguments()[0];
                    return typeof(Task).GetMethod(nameof(Task.FromResult)).MakeGenericMethod(result)
                        .Invoke(null, new[] { result.IsValueType ? Activator.CreateInstance(result) : null });
                }
                return type.IsValueType ? Activator.CreateInstance(type) : null;
            }
        }
    }
}
