// SPDX-License-Identifier: MIT
// winget-regulad's builder (AGENTS.md, "The builder"). From the repository's
// root, after tools/fetch.ps1:
//
//   winget-regulad build [--site DIR] [--work DIR] [--live URL]
//
// It takes the winget manifests of the latest release of each repository in
// packages.jsonc (the newest, pre-releases included, where that file says so),
// its local overrides and the newest remaining dependencies
// from winget's community repository; merges each package's manifests with
// WinGetUtil; and builds source.msix and source2.msix into --site with
// winget-cli's WinGetSourceCreator, unsigned, unless the source at --live was
// built from the same inputs. In GitHub Actions it says whether it built in
// the step's `changed` output.

using System.Diagnostics;
using System.Net.Http.Headers;
using System.Security.Cryptography;
using System.Text;
using System.Text.Json;
using System.Xml;
using Microsoft.WinGetSourceCreator;
using Microsoft.WinGetUtil.Api;
using Microsoft.WinGetUtil.Common;
using WinGetSourceCreator.Model;
using Manifest = Microsoft.WinGetUtil.Models.V1.Manifest;

internal static class Program
{
    private const string Usage = "usage: winget-regulad build [--site DIR] [--work DIR] [--live URL]";
    private const string Community = "microsoft/winget-pkgs";

    private static readonly HttpClient Api = GitHubClient();
    private static readonly HttpClient Plain = PlainClient();

    private static async Task<int> Main(string[] args)
    {
        if (args.Length == 0 || args[0] != "build")
        {
            Console.Error.WriteLine(Usage);
            return 2;
        }
        string site = "site", work = "work";
        string? live = null;
        for (var i = 1; i < args.Length; i++)
        {
            var value = i + 1 < args.Length ? args[i + 1] : null;
            switch (args[i])
            {
                case "--site" when value is not null: site = value; i++; break;
                case "--work" when value is not null: work = value; i++; break;
                case "--live" when value is not null: live = value.TrimEnd('/'); i++; break;
                default:
                    Console.Error.WriteLine($"unknown argument {args[i]}\n{Usage}");
                    return 2;
            }
        }
        await Build(Path.GetFullPath(site), Path.GetFullPath(work), live);
        return 0;
    }

    private static async Task Build(string site, string work, string? live)
    {
        if (Directory.Exists(work)) Directory.Delete(work, true);
        var raw = Directory.CreateDirectory(Path.Combine(work, "raw")).FullName;
        var merged = Directory.CreateDirectory(Path.Combine(work, "merged")).FullName;

        // Each package's merged manifest, by its identifier, and where it came
        // from, for the log and the notices.
        var packages = new SortedDictionary<string, (string Path, string Origin)>(StringComparer.OrdinalIgnoreCase);
        var queue = new Queue<string>();

        var (repositories, prereleases, overrides) = ReadPackages();
        foreach (var repository in repositories)
        {
            var release = prereleases.Contains(repository)
                ? await NewestRelease(repository)
                : await GetJson($"repos/{repository}/releases/latest");
            var tag = release.GetProperty("tag_name").GetString()!;
            var dir = Directory.CreateDirectory(Path.Combine(raw, repository.Replace('/', '_'))).FullName;
            var count = 0;
            foreach (var asset in release.GetProperty("assets").EnumerateArray())
            {
                var name = asset.GetProperty("name").GetString()!;
                if (!name.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)) continue;
                await Download(asset.GetProperty("browser_download_url").GetString()!, Path.Combine(dir, name));
                count++;
            }
            if (count == 0) throw new InvalidOperationException($"{repository} {tag} has no winget manifests");
            var (id, manifest) = Merge(dir, merged);
            if (packages.ContainsKey(id)) throw new InvalidOperationException($"{repository} {tag} is {id} again");
            packages[id] = (manifest, $"{repository} {tag}");
            queue.Enqueue(id);
        }

        // Load overrides before resolving dependencies. A package requested
        // directly and as a dependency must get the same installer.
        var mirrored = new List<string>();
        foreach (var name in overrides)
        {
            var dir = Path.Combine("manifests", name);
            var (id, manifest) = Merge(dir, merged);
            if (!string.Equals(name, id, StringComparison.OrdinalIgnoreCase))
                throw new InvalidOperationException($"{dir} contains {id}, expected {name}");
            packages.Add(id, (manifest, dir));
            mirrored.Add($"{id} (modified locally, see packages.jsonc)");
            queue.Enqueue(id);
        }

        // The community repository as of one commit, so that every manifest
        // taken from it is of the same snapshot.
        var community = (await GetJson($"repos/{Community}/commits/master")).GetProperty("sha").GetString()!;
        while (queue.Count > 0)
        {
            var id = queue.Dequeue();
            foreach (var dependency in Dependencies(Manifest.CreateManifestFromPath(packages[id].Path)))
            {
                if (packages.ContainsKey(dependency)) continue;
                var version = LatestVersion(dependency);
                var path = $"manifests/{char.ToLowerInvariant(dependency[0])}/{dependency.Replace('.', '/')}/{version}";
                var dir = Directory.CreateDirectory(Path.Combine(raw, dependency)).FullName;
                var escaped = string.Join('/', path.Split('/').Select(Uri.EscapeDataString));
                foreach (var file in (await GetJson($"repos/{Community}/contents/{escaped}?ref={community}")).EnumerateArray())
                {
                    var name = file.GetProperty("name").GetString()!;
                    if (file.GetProperty("type").GetString() != "file" || !name.EndsWith(".yaml", StringComparison.OrdinalIgnoreCase)) continue;
                    await Download(file.GetProperty("download_url").GetString()!, Path.Combine(dir, name));
                }
                var (mergedId, manifest) = Merge(dir, merged);
                if (!string.Equals(mergedId, dependency, StringComparison.OrdinalIgnoreCase))
                    throw new InvalidOperationException($"{path} is {mergedId}, not {dependency}");
                packages[dependency] = (manifest, $"{Community} {version}");
                mirrored.Add($"{dependency} {version}");
                queue.Enqueue(dependency);
            }
        }
        foreach (var (id, (_, origin)) in packages) Console.WriteLine($"{id}: {origin}");

        var digest = Digest(packages.Values.Select(p => p.Path));
        Console.WriteLine($"inputs: {digest}");
        if (live is not null && await LiveDigest(live) == digest)
        {
            Console.WriteLine($"{live} was built from these inputs: nothing to build");
            Output("changed", "false");
            return;
        }

        var appxManifest = Path.Combine(work, "AppxManifest.xml");
        WriteAppxManifest(appxManifest, DateTime.UtcNow);
        // It empties the folder first.
        WinGetLocalSource.CreateLocalSource(new LocalSource
        {
            AppxManifest = appxManifest,
            WorkingDirectory = site,
            LocalManifests = packages.Values.Select(p => p.Path).ToList(),
        });
        // What the packages were made from, which winget doesn't read.
        foreach (var name in new[] { "index.db", "MappingFile.txt", "AppxManifest.xml" })
            File.Delete(Path.Combine(site, name));
        File.WriteAllText(Path.Combine(site, "inputs.sha256"), digest + "\n");
        await WriteNotices(Path.Combine(site, "THIRD-PARTY-NOTICES.txt"), community, mirrored);
        Output("changed", "true");
    }

    private static (List<string> Repositories, List<string> Prereleases, List<string> Overrides) ReadPackages()
    {
        var options = new JsonDocumentOptions { CommentHandling = JsonCommentHandling.Skip, AllowTrailingCommas = true };
        using var document = JsonDocument.Parse(File.ReadAllText("packages.jsonc"), options);
        List<string> Names(string key) =>
            document.RootElement.GetProperty(key).EnumerateArray().Select(r => r.GetString()!).ToList();
        return (Names("repositories"), Names("prereleases"), Names("overrides"));
    }

    // The newest published release, pre-releases included, which GitHub's
    // releases/latest leaves out. GitHub lists releases newest first.
    private static async Task<JsonElement> NewestRelease(string repository)
    {
        foreach (var release in (await GetJson($"repos/{repository}/releases")).EnumerateArray())
        {
            if (!release.GetProperty("draft").GetBoolean()) return release;
        }
        throw new InvalidOperationException($"{repository} has no published release");
    }

    // WinGetUtil's own merge of a package's manifests into one `merged`
    // manifest, which keeps every installer and locale: WinGetSourceCreator
    // indexes each .yaml file as a whole manifest (microsoft/winget-cli#6433),
    // and a singleton holds one installer. Returns the package's identifier
    // and the merged manifest's path, `<identifier>.yaml`.
    private static (string Id, string Path) Merge(string dir, string merged)
    {
        var probe = Path.Combine(merged, ".merging.yaml");
        using (var result = new WinGetFactory().CreateManifest(dir, probe,
                   WinGetCreateManifestOption.SchemaAndSemanticValidation | WinGetCreateManifestOption.ReturnResponseAsJson))
        {
            foreach (var d in result.Diagnostics)
                Console.WriteLine($"{d.Level}: {dir}: {d.ErrorId}: {d.Message} {d.Value}");
            if (!result.IsValid) throw new InvalidOperationException($"{dir}: {result.Message}");
        }
        var id = Manifest.CreateManifestFromPath(probe).Id;
        var path = Path.Combine(merged, $"{id}.yaml");
        File.Move(probe, path, true);
        return (id, path);
    }

    // Every package a manifest depends on, its installers' included.
    private static IEnumerable<string> Dependencies(Manifest manifest) =>
        new[] { manifest.Dependencies }
            .Concat(manifest.Installers?.Select(i => i.Dependencies) ?? [])
            .SelectMany(d => d?.PackageDependencies ?? [])
            .Select(p => p.PackageIdentifier)
            .Distinct(StringComparer.OrdinalIgnoreCase);

    // A community package's newest version, in winget's own order, from
    // Komac, which reads GITHUB_TOKEN from the environment.
    private static string LatestVersion(string id)
    {
        var start = new ProcessStartInfo(Path.Combine("third_party", "komac", "komac.exe"))
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
        };
        foreach (var arg in new[] { "list-versions", id, "--json" }) start.ArgumentList.Add(arg);
        using var komac = Process.Start(start)!;
        var stdout = komac.StandardOutput.ReadToEnd();
        var stderr = komac.StandardError.ReadToEnd();
        komac.WaitForExit();
        if (komac.ExitCode != 0) throw new InvalidOperationException($"komac list-versions {id}: {stderr.Trim()}");
        return JsonSerializer.Deserialize<List<string>>(stdout)?.LastOrDefault()
            ?? throw new InvalidOperationException($"komac list-versions {id}: no versions");
    }

    // What the source is built from: this repository's commit, so that a
    // change to the builder rebuilds it, and every merged manifest.
    private static string Digest(IEnumerable<string> manifests)
    {
        using var sha = IncrementalHash.CreateHash(HashAlgorithmName.SHA256);
        sha.AppendData(Encoding.UTF8.GetBytes($"commit {Commit()}\n"));
        foreach (var path in manifests.OrderBy(Path.GetFileName, StringComparer.Ordinal))
        {
            sha.AppendData(Encoding.UTF8.GetBytes($"{Path.GetFileName(path)}\n"));
            sha.AppendData(File.ReadAllBytes(path));
        }
        return Convert.ToHexString(sha.GetHashAndReset()).ToLowerInvariant();
    }

    private static string Commit()
    {
        var sha = Environment.GetEnvironmentVariable("GITHUB_SHA");
        if (!string.IsNullOrEmpty(sha)) return sha;
        try
        {
            var start = new ProcessStartInfo("git", "rev-parse HEAD") { RedirectStandardOutput = true, RedirectStandardError = true };
            using var git = Process.Start(start)!;
            var head = git.StandardOutput.ReadToEnd().Trim();
            git.WaitForExit();
            return git.ExitCode == 0 ? head : "none";
        }
        catch (System.ComponentModel.Win32Exception)
        {
            return "none";
        }
    }

    // The live source's inputs, or null where it has none yet.
    private static async Task<string?> LiveDigest(string live)
    {
        using var response = await Plain.GetAsync($"{live}/inputs.sha256");
        return response.IsSuccessStatusCode ? (await response.Content.ReadAsStringAsync()).Trim() : null;
    }

    // The template's Version, from the time of the build: winget updates its
    // copy of the source only to a newer package. Each of its parts fits in
    // 16 bits: 2026.1220.1530.0.
    private static void WriteAppxManifest(string path, DateTime now)
    {
        var xml = new XmlDocument();
        xml.Load(Path.Combine("assets", "AppxManifest.xml"));
        var ns = new XmlNamespaceManager(xml.NameTable);
        ns.AddNamespace("n", "http://schemas.microsoft.com/appx/manifest/foundation/windows10");
        var identity = (XmlElement)xml.SelectSingleNode("/n:Package/n:Identity", ns)!;
        identity.SetAttribute("Version", $"{now.Year}.{now.Month * 100 + now.Day}.{now.Hour * 100 + now.Minute}.0");
        xml.Save(path);
    }

    // The community repository's license, which its manifests are under, as of
    // the commit they were taken from.
    private static async Task WriteNotices(string path, string community, List<string> mirrored)
    {
        var license = await Plain.GetStringAsync($"https://raw.githubusercontent.com/{Community}/{community}/LICENSE");
        var text = new StringBuilder()
            .AppendLine($"These manifests come from {Community} under its license below.")
            .AppendLine($"Unmodified copies are from {community}.")
            .AppendLine()
            .AppendJoin(Environment.NewLine, mirrored.Order(StringComparer.Ordinal))
            .AppendLine()
            .AppendLine()
            .Append(license);
        File.WriteAllText(path, text.ToString().ReplaceLineEndings("\n"));
    }

    private static void Output(string name, string value)
    {
        var output = Environment.GetEnvironmentVariable("GITHUB_OUTPUT");
        if (!string.IsNullOrEmpty(output)) File.AppendAllText(output, $"{name}={value}\n");
    }

    private static async Task<JsonElement> GetJson(string path)
    {
        using var response = await Api.GetAsync(path);
        var body = await response.Content.ReadAsStringAsync();
        if (!response.IsSuccessStatusCode) throw new HttpRequestException($"GET {path}: {(int)response.StatusCode} {body}");
        return JsonDocument.Parse(body).RootElement.Clone();
    }

    private static async Task Download(string url, string path)
    {
        await using var stream = await Plain.GetStreamAsync(url);
        await using var file = File.Create(path);
        await stream.CopyToAsync(file);
    }

    // GitHub's API, with GITHUB_TOKEN where it's set: without one, GitHub
    // allows 60 requests an hour.
    private static HttpClient GitHubClient()
    {
        var client = PlainClient();
        client.BaseAddress = new Uri("https://api.github.com/");
        client.DefaultRequestHeaders.Accept.Add(new MediaTypeWithQualityHeaderValue("application/vnd.github+json"));
        client.DefaultRequestHeaders.Add("X-GitHub-Api-Version", "2022-11-28");
        var token = Environment.GetEnvironmentVariable("GITHUB_TOKEN");
        if (!string.IsNullOrEmpty(token)) client.DefaultRequestHeaders.Authorization = new AuthenticationHeaderValue("Bearer", token);
        return client;
    }

    // Downloads, which need no token: release assets and raw files.
    private static HttpClient PlainClient()
    {
        var client = new HttpClient();
        client.DefaultRequestHeaders.UserAgent.Add(new ProductInfoHeaderValue("winget-regulad", "1"));
        return client;
    }
}
