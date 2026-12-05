using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using Microsoft.VisualStudio.TestTools.UnitTesting;

namespace NextGenSoftware.OASIS.API.Providers.PolygonIDOASIS.IntegrationTests;

/// <summary>
/// Cross-implementation check: key pairs from PolygonIDOASIS.GenerateKeyPairAsync must give the same public key in
/// circomlibjs (the iden3 reference used by Polygon ID wallets and circuits). Needs Node and `npm ci` in
/// OASIS_CIRCOMLIB_CHECK_DIR (CI job provider-polygonid-tests does both).
/// </summary>
[TestClass]
public class GenerateKeyPairCircomlibTests
{
    [TestMethod]
    public void GeneratedKeysMatchCircomlibjs()
    {
        string dir = Environment.GetEnvironmentVariable("OASIS_CIRCOMLIB_CHECK_DIR");
        if (string.IsNullOrEmpty(dir)) { Assert.Inconclusive("Set OASIS_CIRCOMLIB_CHECK_DIR to circomlib-check with node_modules installed."); return; }

        var provider = new PolygonIDOASIS();
        var pairs = new Dictionary<string, string>();
        for (int i = 0; i < 8; i++)
        {
            var r = provider.GenerateKeyPairAsync().Result;
            Assert.IsFalse(r.IsError, r.Message);
            pairs[r.Result.PrivateKey] = r.Result.PublicKey;
        }

        var psi = new ProcessStartInfo("node", Path.Combine(dir, "prv2pub.mjs")) { WorkingDirectory = dir, RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true };
        using var p = Process.Start(psi);
        p.StandardInput.Write(string.Join("\n", pairs.Keys)); p.StandardInput.Close();
        string output = p.StandardOutput.ReadToEnd(); string err = p.StandardError.ReadToEnd();
        p.WaitForExit();
        Assert.AreEqual(0, p.ExitCode, err);

        var lines = output.Split('\n', StringSplitOptions.RemoveEmptyEntries).Select(l => l.Trim().Split(' ')).ToList();
        Assert.AreEqual(pairs.Count, lines.Count, output);
        foreach (var l in lines) Assert.AreEqual(l[1], pairs[l[0]], $"Public key mismatch for {l[0]}");
    }
}
