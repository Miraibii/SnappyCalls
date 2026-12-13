using System.Diagnostics;
using System.IO.Compression;
using System.Reflection;
using System.Security.Cryptography;
using System.Text.Json;
using System.Text.Json.Nodes;
using System.Text.RegularExpressions;
using System.Xml.Linq;

// Repository-root CLI. Uses only .NET libraries; no game runtime or credentials are loaded.
var root = Directory.GetCurrentDirectory();
try
{
    if (!File.Exists("SnappyCalls.sln")) throw new InvalidOperationException("Run from the repository root.");
    string? Option(string name) => Array.IndexOf(args, name) is var i && i >= 0 && i + 1 < args.Length ? args[i + 1] : null;
    var version = XDocument.Load("SnappyCalls/SnappyCalls.csproj").Descendants("Version").Single().Value;
    var manifest = JsonNode.Parse(File.ReadAllText("SnappyCalls/SnappyCalls.json"))!.AsObject();
    if (!Regex.IsMatch(version, @"^\d+\.\d+\.\d+\.\d+$") || manifest["AssemblyVersion"]!.GetValue<string>() != version ||
        manifest["InternalName"]!.GetValue<string>() != "SnappyCalls") throw new InvalidDataException("Project and manifest disagree.");
    var tag = "v" + version;
    if (Option("--expected-tag") is { Length: > 0 } expected && expected != tag) throw new InvalidDataException("Release tag does not match " + tag);
    var repository = Option("--repository") ?? Environment.GetEnvironmentVariable("GITHUB_REPOSITORY") ?? "";
    if (repository.Length > 0 && !Regex.IsMatch(repository, @"^[A-Za-z0-9][A-Za-z0-9-]*/[A-Za-z0-9_.-]+$"))
        throw new InvalidDataException("Invalid GitHub owner/repository identifier.");
    var output = Path.GetFullPath(Option("--output") ?? "artifacts", root);
    var dalamud = Environment.GetEnvironmentVariable("DALAMUD_HOME") ?? Path.Combine(
        Environment.GetFolderPath(Environment.SpecialFolder.ApplicationData), "XIVLauncher", "addon", "Hooks", "dev");
    if (args.Contains("--download"))
    {
        var cache = Path.Combine(root, ".cache", "dalamud", Guid.NewGuid().ToString("N"));
        Directory.CreateDirectory(cache);
        var archive = Path.Combine(cache, "latest.zip");
        using var http = new HttpClient { Timeout = TimeSpan.FromMinutes(5) };
        using var response = await http.GetAsync("https://goatcorp.github.io/dalamud-distrib/latest.zip", HttpCompletionOption.ResponseHeadersRead);
        response.EnsureSuccessStatusCode();
        await using (var stream = File.Create(archive)) await response.Content.CopyToAsync(stream);
        dalamud = Path.Combine(cache, "dev");
        ZipFile.ExtractToDirectory(archive, dalamud);
    }
    foreach (var file in new[] { "Dalamud.dll", "Dalamud.Bindings.ImGui.dll", "FFXIVClientStructs.dll", "Lumina.dll" })
        if (!File.Exists(Path.Combine(dalamud, file))) throw new FileNotFoundException("Missing " + file + "; set DALAMUD_HOME or pass --download.");

    void Dotnet(params string[] arguments)
    {
        var start = new ProcessStartInfo("dotnet") { UseShellExecute = false, WorkingDirectory = root };
        start.Environment["DALAMUD_HOME"] = Path.GetFullPath(dalamud);
        foreach (var argument in arguments) start.ArgumentList.Add(argument);
        using var process = Process.Start(start) ?? throw new InvalidOperationException("Could not start dotnet.");
        process.WaitForExit();
        if (process.ExitCode != 0) throw new InvalidOperationException("dotnet failed: " + string.Join(" ", arguments));
    }
    Dotnet("restore", "SnappyCalls.sln", "--locked-mode", "--verbosity", "minimal");
    var build = new List<string> { "build", "SnappyCalls.sln", "-c", "Release", "--no-restore", "--verbosity", "minimal" };
    if (repository.Length > 0) build.Add("-p:RepoUrl=https://github.com/" + repository);
    Dotnet(build.ToArray());
    Dotnet("run", "--project", "tests/SnappyCalls.Tests", "-c", "Release", "--no-build");

    var packaged = Path.Combine(root, "SnappyCalls", "bin", "Release", "SnappyCalls", "latest.zip");
    Verify(packaged, version);
    SmokeTests(packaged, version);
    Directory.CreateDirectory(output);
    File.Copy(packaged, Path.Combine(output, "latest.zip"), true);
    var builtManifest = File.ReadAllText("SnappyCalls/bin/Release/SnappyCalls.json");
    File.WriteAllText(Path.Combine(output, "SnappyCalls.json"), builtManifest);
    var names = new List<string> { "latest.zip", "SnappyCalls.json", "build-info.json", "RELEASE_NOTES.md" };
    if (repository.Length > 0)
    {
        var index = JsonNode.Parse(builtManifest)!.AsObject();
        index["RepoUrl"] = "https://github.com/" + repository;
        foreach (var key in new[] { "DownloadLinkInstall", "DownloadLinkUpdate", "DownloadLinkTesting" })
            index[key] = $"https://github.com/{repository}/releases/download/{tag}/latest.zip";
        index["LastUpdate"] = DateTimeOffset.UtcNow.ToUnixTimeSeconds(); index["DownloadCount"] = 0;
        File.WriteAllText(Path.Combine(output, "repo.json"), new JsonArray(index).ToJsonString(new JsonSerializerOptions { WriteIndented = true }));
        names.Add("repo.json");
    }
    else if (File.Exists(Path.Combine(output, "repo.json"))) File.Delete(Path.Combine(output, "repo.json"));
    var info = new
    {
        Version = version, Tag = tag, DalamudApiLevel = 15, Repository = repository,
        SourceCommit = Environment.GetEnvironmentVariable("GITHUB_SHA"),
        DalamudReferenceSha256 = Hash(Path.Combine(dalamud, "Dalamud.dll"))
    };
    File.WriteAllText(Path.Combine(output, "build-info.json"), JsonSerializer.Serialize(info, new JsonSerializerOptions { WriteIndented = true }));
    var section = Regex.Match(File.ReadAllText("CHANGELOG.md"), @"(?ms)^## \[" + Regex.Escape(version) + @"\][^\r\n]*\r?\n(.*?)(?=^## \[|\z)");
    var notes = section.Success ? section.Groups[1].Value.Trim() : "SnappyCalls " + version;
    notes += "\n\nBuild and offline checks passed. Current-client automatic detection, layout and native chat delivery still require in-game validation. LC practice stays Echo-only.\n";
    if (repository.Length > 0) notes += $"\nInstall: add this URL under /xlsettings > Experimental > Custom Plugin Repositories:\n\n```text\nhttps://raw.githubusercontent.com/{repository}/main/repo.json\n```\n";
    File.WriteAllText(Path.Combine(output, "RELEASE_NOTES.md"), notes);
    File.WriteAllLines(Path.Combine(output, "checksums.sha256"), names.Select(name => Hash(Path.Combine(output, name)) + "  " + name));
    if (Environment.GetEnvironmentVariable("GITHUB_OUTPUT") is { Length: > 0 } githubOutput)
        File.AppendAllText(githubOutput, $"version={version}\ntag={tag}\n");
    Console.WriteLine($"Verified SnappyCalls {version}; release files: {output}");
    return 0;
}
catch (Exception error) { Console.Error.WriteLine(error.Message); return 1; }

static string Hash(string path) { using var stream = File.OpenRead(path); return Convert.ToHexStringLower(SHA256.HashData(stream)); }

static void Verify(string path, string version)
{
    using var zip = ZipFile.OpenRead(path);
    var expected = new[] { "SnappyCalls.deps.json", "SnappyCalls.dll", "SnappyCalls.json" };
    if (!zip.Entries.Select(e => e.FullName).Order().SequenceEqual(expected.Order()) || zip.Entries.Count != 3 ||
        zip.Entries.Any(e => e.Length is <= 0 or > 32 * 1024 * 1024)) throw new InvalidDataException("Unexpected plugin ZIP contents.");
    using var reader = new StreamReader(zip.GetEntry("SnappyCalls.json")!.Open());
    var manifest = JsonNode.Parse(reader.ReadToEnd())!;
    if (manifest["InternalName"]!.GetValue<string>() != "SnappyCalls" || manifest["AssemblyVersion"]!.GetValue<string>() != version ||
        manifest["DalamudApiLevel"]!.GetValue<int>() != 15) throw new InvalidDataException("Incorrect package identity, version or API.");
    var temporary = Path.GetTempFileName();
    try
    {
        using (var input = zip.GetEntry("SnappyCalls.dll")!.Open()) using (var output = File.Create(temporary)) input.CopyTo(output);
        var assembly = AssemblyName.GetAssemblyName(temporary);
        if (assembly.Name != "SnappyCalls" || assembly.Version?.ToString() != version) throw new InvalidDataException("Assembly version disagrees with manifest.");
    }
    finally { File.Delete(temporary); }
}

static void SmokeTests(string archive, string version)
{
    var directory = Path.Combine(Directory.GetCurrentDirectory(), ".cache", "package-checks", Guid.NewGuid().ToString("N"));
    Directory.CreateDirectory(directory);
    void Reject(Action action) { try { action(); } catch { return; } throw new InvalidDataException("Invalid package was accepted."); }
    Verify(archive, version);
    Reject(() => Verify(archive, "999.0.0.0"));
    var extra = Path.Combine(directory, "extra.zip"); File.Copy(archive, extra);
    using (var zip = ZipFile.Open(extra, ZipArchiveMode.Update)) using (var writer = new StreamWriter(zip.CreateEntry("Dalamud.dll").Open())) writer.Write("unexpected");
    Reject(() => Verify(extra, version));
    var invalid = Path.Combine(directory, "invalid.zip"); File.Copy(archive, invalid);
    using (var zip = ZipFile.Open(invalid, ZipArchiveMode.Update))
    {
        zip.GetEntry("SnappyCalls.dll")!.Delete();
        using var writer = new StreamWriter(zip.CreateEntry("SnappyCalls.dll").Open()); writer.Write("not an assembly");
    }
    Reject(() => Verify(invalid, version));
    Console.WriteLine("PASS: package identity, wrong-version rejection, extra-file rejection and invalid-assembly rejection.");
}
