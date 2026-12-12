using System;
using NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS;

namespace NextGenSoftware.OASIS.API.Providers.CloudflareD1OASIS.TestHarness
{
    /// <summary>
    /// Builds the provider under test. Constructor shapes vary across providers, so
    /// this resolves one reflectively and feeds each parameter from an environment
    /// variable named CLOUDFLARED1OASIS_&lt;PARAM&gt;, falling back to a harmless default.
    /// Keeping it in one place means the tests do not need per-provider wiring.
    /// </summary>
    internal static class CloudflareD1OASISTestFactory
    {
        public static CloudflareD1OASIS Create()
        {
            // A local D1 database on Cloudflare's official Miniflare runtime (Scripts/CI/chains/d1.sh), reached through its local explorer API.
            var localExplorer = Environment.GetEnvironmentVariable("CLOUDFLARED1OASIS_LOCALEXPLORER");
            if (!string.IsNullOrWhiteSpace(localExplorer))
                return CloudflareD1OASIS.FromLocalExplorer(new Uri(localExplorer), Environment.GetEnvironmentVariable("CLOUDFLARED1OASIS_DATABASEID")
                    ?? throw new InvalidOperationException("Set CLOUDFLARED1OASIS_DATABASEID with CLOUDFLARED1OASIS_LOCALEXPLORER."));

            var type = typeof(CloudflareD1OASIS);

            foreach (var ctor in SortByFewestParameters(type))
            {
                var ps = ctor.GetParameters();
                var args = new object?[ps.Length];
                var ok = true;

                for (var i = 0; i < ps.Length; i++)
                {
                    var env = Environment.GetEnvironmentVariable(
                        $"CLOUDFLARED1OASIS_{ps[i].Name!.ToUpperInvariant()}");

                    if (env != null) { args[i] = FromEnvironment(env, ps[i].ParameterType); continue; }
                    if (ps[i].HasDefaultValue) { args[i] = ps[i].DefaultValue; continue; }

                    var d = Default(ps[i].ParameterType);
                    if (d == null && ps[i].ParameterType.IsValueType) { ok = false; break; }
                    args[i] = d;
                }

                if (!ok) continue;
                try { return (CloudflareD1OASIS)ctor.Invoke(args); } catch { /* try the next overload */ }
            }

            throw new InvalidOperationException(
                $"Could not construct {typeof(CloudflareD1OASIS).Name} - no usable constructor.");
        }

        // byte[] settings are given as base64 and string[] settings as a comma separated list.
        private static object FromEnvironment(string value, Type t)
        {
            if (t == typeof(byte[])) return Convert.FromBase64String(value);
            if (t == typeof(string[])) return value.Split(',');
            return Convert.ChangeType(value, t);
        }

        private static int Supplied(System.Reflection.ConstructorInfo ctor)
        {
            var count = 0;
            foreach (var p in ctor.GetParameters())
                if (Environment.GetEnvironmentVariable($"CLOUDFLARED1OASIS_{p.Name!.ToUpperInvariant()}") != null) count++;
            return count;
        }

        private static System.Reflection.ConstructorInfo[] SortByFewestParameters(Type t)
        {
            var ctors = t.GetConstructors();
            // A constructor whose settings were supplied comes first; otherwise the one needing least.
            Array.Sort(ctors, (a, b) => Supplied(b) != Supplied(a)
                ? Supplied(b).CompareTo(Supplied(a))
                : a.GetParameters().Length.CompareTo(b.GetParameters().Length));
            return ctors;
        }

        private static object? Default(Type t)
        {
            if (t == typeof(string)) return "test";
            if (t == typeof(bool)) return false;
            if (t == typeof(int) || t == typeof(long)) return 0;
            if (t == typeof(Guid)) return Guid.Empty;
            if (t.IsValueType) return Activator.CreateInstance(t);
            return null;
        }
    }
}
