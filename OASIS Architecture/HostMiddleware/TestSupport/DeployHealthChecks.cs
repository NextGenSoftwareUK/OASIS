#nullable enable
using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;

namespace NextGenSoftware.OASIS.API.HostMiddleware.TestSupport
{
    /// <summary>One health check a deploy file runs against an OASIS host: the file (and compose service), the host and the path.</summary>
    public sealed record DeployHealthProbe(string Source, string Host, string Path);

    /// <summary>
    /// The health checks the repository's deploy configuration runs against each OASIS API host: Railway's healthcheckPath
    /// (railway*.json and railway*.toml), every Dockerfile HEALTHCHECK and the healthchecks of Docker/docker-compose.yml.
    /// Linked into each host's integration tests, which request every probed path through the real pipeline with the API
    /// key gate on and no key. <see cref="UnmappedSources"/> keeps the map complete: a new deploy file must name its host.
    /// </summary>
    public static class DeployHealthChecks
    {
        /// <summary>Every deploy source that probes an OASIS API host, by host ("web4", "star", "web6" ... "web10").</summary>
        private static readonly Dictionary<string, string> HostOfSource = new(StringComparer.Ordinal)
        {
            ["ONODE/NextGenSoftware.OASIS.API.ONODE.WebAPI/railway.json"] = "web4",
            ["Docker/Dockerfile.web4"] = "web4",
            ["Docker/docker-compose.yml#oasis-api"] = "web4",
            ["railway.star-api.toml"] = "star",
            ["railway-deploy/star-api/Dockerfile"] = "star",
            ["Docker/Dockerfile.web5"] = "star",
            ["Docker/docker-compose.yml#star-api"] = "star",
            ["Docker/Dockerfile.web6"] = "web6",
            ["Docker/Dockerfile.web7"] = "web7",
            ["Docker/Dockerfile.web8"] = "web8",
            ["Docker/Dockerfile.web9"] = "web9",
            ["Docker/Dockerfile.web10"] = "web10",
        };

        /// <summary>Deploy sources with a health check that do not run an OASIS API host (web sites and unrelated stacks).</summary>
        private static readonly HashSet<string> OtherServices = new(StringComparer.Ordinal)
        {
            "oasisweb4.com/railway.json",
            "oasisweb4.com/Dockerfile",
            "lumina-j5-bootstrap/bootcode/Dockerfile",
            "Docker/docker-compose.yml#oportal",
            "Docker/docker-compose.yml#oasis-react-ui",
            "Docker/docker-compose.yml#starnet-ui",
        };

        private static readonly string[] SkippedDirectories = { ".git", ".claude", "node_modules", "bin", "obj", "TestResults" };

        private static readonly Regex ProbeUrl = new(@"https?://(?:localhost|127\.0\.0\.1)(?::\d+)?(?<path>/[^\s'""\]\),|]*)", RegexOptions.Compiled);
        private static readonly Regex RailwayJsonPath = new(@"""healthcheckPath""\s*:\s*""(?<path>[^""]+)""", RegexOptions.Compiled);
        private static readonly Regex RailwayTomlPath = new(@"^\s*healthcheckPath\s*=\s*""(?<path>[^""]+)""", RegexOptions.Compiled | RegexOptions.Multiline);
        private static readonly Regex ComposeService = new(@"^  (?<name>[A-Za-z0-9_.-]+):\s*$", RegexOptions.Compiled);

        /// <summary>The OASIS repository root: the nearest folder above the test run that holds "The OASIS.sln".</summary>
        public static string RepositoryRoot()
        {
            for (var directory = new DirectoryInfo(AppContext.BaseDirectory); directory != null; directory = directory.Parent)
                if (File.Exists(Path.Combine(directory.FullName, "The OASIS.sln")))
                    return directory.FullName;

            throw new InvalidOperationException($"No folder above {AppContext.BaseDirectory} holds The OASIS.sln, so the deploy health checks cannot be read.");
        }

        /// <summary>Every health check in the repository's deploy files, mapped or not.</summary>
        public static IReadOnlyList<(string Source, string Path)> AllProbes()
        {
            string root = RepositoryRoot();
            var probes = new List<(string Source, string Path)>();

            foreach (string file in DeployFiles(root))
            {
                string relative = Path.GetRelativePath(root, file).Replace('\\', '/');
                string name = Path.GetFileName(file);
                string text = File.ReadAllText(file);

                if (name.StartsWith("railway", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".json", StringComparison.OrdinalIgnoreCase))
                    probes.AddRange(RailwayJsonPath.Matches(text).Select(m => (relative, m.Groups["path"].Value)));
                else if (name.StartsWith("railway", StringComparison.OrdinalIgnoreCase) && name.EndsWith(".toml", StringComparison.OrdinalIgnoreCase))
                    probes.AddRange(RailwayTomlPath.Matches(text).Select(m => (relative, m.Groups["path"].Value)));
                else if (relative == "Docker/docker-compose.yml")
                    probes.AddRange(ComposeProbes(text).Select(p => ($"{relative}#{p.Service}", p.Path)));
                else
                    probes.AddRange(DockerfileProbes(text).Select(path => (relative, path)));
            }

            return probes;
        }

        /// <summary>The health checks the deploy files run against one host.</summary>
        public static IReadOnlyList<DeployHealthProbe> ForHost(string host)
            => AllProbes()
                .Where(p => HostOfSource.TryGetValue(p.Source, out string? owner) && owner == host)
                .Select(p => new DeployHealthProbe(p.Source, host, p.Path))
                .ToList();

        /// <summary>Health checks in deploy files that the map above does not assign to a host or list as another service.</summary>
        public static IReadOnlyList<string> UnmappedSources()
            => AllProbes().Select(p => p.Source).Distinct()
                .Where(source => !HostOfSource.ContainsKey(source) && !OtherServices.Contains(source))
                .ToList();

        /// <summary>Mapped deploy sources that no longer hold a health check (a renamed or removed file).</summary>
        public static IReadOnlyList<string> MissingSources()
        {
            var found = AllProbes().Select(p => p.Source).ToHashSet(StringComparer.Ordinal);
            return HostOfSource.Keys.Where(source => !found.Contains(source)).ToList();
        }

        private static IEnumerable<string> DeployFiles(string root)
        {
            var pending = new Stack<string>();
            pending.Push(root);

            while (pending.Count > 0)
            {
                string directory = pending.Pop();

                foreach (string child in Directory.EnumerateDirectories(directory))
                    if (!SkippedDirectories.Contains(Path.GetFileName(child), StringComparer.OrdinalIgnoreCase))
                        pending.Push(child);

                foreach (string file in Directory.EnumerateFiles(directory))
                {
                    string name = Path.GetFileName(file);
                    bool railway = name.StartsWith("railway", StringComparison.OrdinalIgnoreCase)
                                   && (name.EndsWith(".json", StringComparison.OrdinalIgnoreCase) || name.EndsWith(".toml", StringComparison.OrdinalIgnoreCase));
                    bool dockerfile = name.StartsWith("Dockerfile", StringComparison.OrdinalIgnoreCase);
                    bool compose = string.Equals(Path.GetRelativePath(root, file).Replace('\\', '/'), "Docker/docker-compose.yml", StringComparison.Ordinal);

                    // railway_release_gate.json is the release script's settings, not a Railway service file.
                    if (railway && name.Contains('_'))
                        continue;

                    if (railway || compose || (dockerfile && File.ReadAllText(file).Contains("HEALTHCHECK", StringComparison.Ordinal)))
                        yield return file;
                }
            }
        }

        // The URL paths of a Dockerfile's HEALTHCHECK instructions, with their "\" continuation lines joined.
        private static IEnumerable<string> DockerfileProbes(string text)
        {
            string joined = Regex.Replace(text, @"\\\r?\n", " ");
            foreach (string line in joined.Split('\n'))
                if (line.TrimStart().StartsWith("HEALTHCHECK", StringComparison.Ordinal) && !line.Contains("NONE", StringComparison.Ordinal))
                    foreach (Match url in ProbeUrl.Matches(line))
                        yield return url.Groups["path"].Value;
        }

        // The healthcheck URL paths of each service in a compose file (services are indented two spaces).
        private static IEnumerable<(string Service, string Path)> ComposeProbes(string text)
        {
            string? service = null;
            foreach (string line in text.Split('\n'))
            {
                Match start = ComposeService.Match(line.TrimEnd('\r'));
                if (start.Success)
                {
                    service = start.Groups["name"].Value;
                    continue;
                }

                if (service != null && line.TrimStart().StartsWith("test:", StringComparison.Ordinal))
                    foreach (Match url in ProbeUrl.Matches(line))
                        yield return (service, url.Groups["path"].Value);
            }
        }
    }
}
