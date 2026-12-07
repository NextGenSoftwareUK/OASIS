using System;
using NextGenSoftware.OASIS.API.Providers.LivepeerOASIS;

var provider = new LivepeerOASIS();
var activation = await provider.ActivateProviderAsync();
Console.WriteLine(activation.IsError ? $"FAIL activate: {activation.Message}" : "PASS activate against Arbitrum One");
var load = await provider.LoadHolonAsync("asset");
Console.WriteLine(load.IsError && load.Message.Contains("retired") ? "PASS store operations report Studio is retired" : "FAIL expected the retired error");
return activation.IsError || !load.IsError ? 1 : 0;
