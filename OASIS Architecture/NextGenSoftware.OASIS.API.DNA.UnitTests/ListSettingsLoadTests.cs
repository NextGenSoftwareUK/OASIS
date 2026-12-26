using System;
using System.Collections.Generic;
using System.Linq;
using Newtonsoft.Json;
using Newtonsoft.Json.Linq;
using NextGenSoftware.OASIS.API.DNA;
using Xunit;

namespace NextGenSoftware.OASIS.API.DNA.UnitTests;

public class ListSettingsLoadTests
{
    /// <summary>
    /// Newtonsoft appends to a list that a class initialises. Every non-empty default list must be replaced by the file's
    /// list, or a configured list is duplicated on load and grows each time the DNA is saved.
    /// </summary>
    [Fact]
    public void SavingAndReloadingTheDefaultsLeavesEveryListUnchanged()
    {
        var saved = JsonConvert.SerializeObject(new OASISDNA
        {
            OASIS = new NextGenSoftware.OASIS.API.DNA.OASIS
            {
                UsageVisibility = new UsageVisibilitySettings(),
                Web6 = new Web6Settings(),
                ONET = new ONETConfig()
            }
        });
        var reloaded = JsonConvert.SerializeObject(JsonConvert.DeserializeObject<OASISDNA>(saved));
        // The message carries both documents so a failure names the setting that changed.
        Assert.True(JToken.DeepEquals(JToken.Parse(saved), JToken.Parse(reloaded)), $"saved:    {saved}{Environment.NewLine}reloaded: {reloaded}");
    }

    [Fact]
    public void AConfiguredPushHostListReplacesTheDefault()
    {
        var dna = JsonConvert.DeserializeObject<OASISDNA>("{\"OASIS\":{\"MessagingPush\":{\"AllowedEndpointHostSuffixes\":[\"push.example.org\"]}}}");
        Assert.Equal(new[] { "push.example.org" }, dna.OASIS.MessagingPush.AllowedEndpointHostSuffixes);
    }

    [Fact]
    public void AConfiguredListReplacesTheDefault()
    {
        var dna = JsonConvert.DeserializeObject<OASISDNA>("{\"OASIS\":{\"UsageVisibility\":{\"DefaultWarningPercents\":[90]}}}");
        Assert.Equal(new[] { 90 }, dna.OASIS.UsageVisibility.DefaultWarningPercents);
    }

    [Fact]
    public void AConfiguredPushHostListReplacesTheDefaultHosts()
    {
        var dna = JsonConvert.DeserializeObject<OASISDNA>("{\"OASIS\":{\"MessagingPush\":{\"AllowedEndpointHostSuffixes\":[\"push.example.org\"]}}}");
        Assert.Equal(new[] { "push.example.org" }, dna.OASIS.MessagingPush.AllowedEndpointHostSuffixes);
    }
}
