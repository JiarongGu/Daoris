using System.ComponentModel;
using System.Text;
using System.Text.Json.Nodes;
using Daoris.Kernel;

namespace Daoris.Drivers;

/// <summary>Where an agent's package comes from. Both calls say why in an `InvalidOperationException` when they cannot.</summary>
public interface IToolInstaller
{
    /// <summary>The newest version of a package.</summary>
    Task<string> LatestAsync(string package, CancellationToken ct);

    /// <summary>Installs one version into the folder, as npm lays it out (`node_modules/<package>/`), and returns the full path of the
    /// program its `package.json` names.</summary>
    Task<string> InstallAsync(string package, string version, string folder, CancellationToken ct);
}

/// <summary>Where an installed package's program is: the first `bin` its `package.json` names.</summary>
static class NpmLayout
{
    public static string Program(string folder, string package)
    {
        var root = Path.Combine(folder, "node_modules", package.Replace('/', Path.DirectorySeparatorChar));
        var bin = (File.Exists(Path.Combine(root, "package.json")) ? JsonNode.Parse(File.ReadAllText(Path.Combine(root, "package.json")))?["bin"] : null) switch
        {
            JsonValue one => one.GetValue<string>(),
            JsonObject many => many.Select(entry => entry.Value?.GetValue<string>()).FirstOrDefault(path => path is not null),
            _ => null,
        };
        var program = bin is null ? null : Path.GetFullPath(bin, root);
        return program is not null && File.Exists(program) ? program : throw new InvalidOperationException($"{package} installed no program (its package.json names no existing bin)");
    }
}

/// <summary>npm, started as a program with no shell: `npm view <package> version` and `npm install --prefix <folder> <package>@<version>`, each
/// bound by a timeout and every line it printed written to the log. Install scripts do not run: an adapter needs none.</summary>
public sealed class NpmInstaller(HeldProcesses held, Action<string> log, TimeSpan? viewBound = null, TimeSpan? installBound = null) : IToolInstaller
{
    readonly TimeSpan viewBound = viewBound ?? TimeSpan.FromSeconds(60), installBound = installBound ?? TimeSpan.FromMinutes(10);

    public async Task<string> LatestAsync(string package, CancellationToken ct)
    {
        var (exit, output, error) = await RunAsync(["view", package, "version"], Directory.GetCurrentDirectory(), viewBound, ct);
        var version = output.Split('\n', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries).LastOrDefault();
        return exit == 0 && !string.IsNullOrEmpty(version) ? version : throw new InvalidOperationException($"npm view {package} version failed (exit {exit}): {Tail(error)}");
    }

    public async Task<string> InstallAsync(string package, string version, string folder, CancellationToken ct)
    {
        Directory.CreateDirectory(folder);
        File.WriteAllText(Path.Combine(folder, "package.json"), "{\"private\":true}");
        var (exit, _, error) = await RunAsync(["install", "--prefix", folder, $"{package}@{version}", "--ignore-scripts", "--no-audit", "--no-fund", "--loglevel", "error"],
            folder, installBound, ct);
        if (exit != 0) throw new InvalidOperationException($"npm install {package}@{version} failed (exit {exit}): {Tail(error)}");
        return NpmLayout.Program(folder, package);
    }

    /// <summary>npm as a program: its own script where one lies beside the npm launcher of a folder on the path (the layout of Windows installers
    /// and nvm-windows, or `../lib` of a prefix), else the bare name. The launcher's own shim is never read: its shape differs by npm version.</summary>
    internal static string Locate(IEnumerable<string> pathFolders)
    {
        foreach (var folder in pathFolders.Select(f => f.Trim('"')).Where(f => f.Length > 0))
        {
            if (!File.Exists(Path.Combine(folder, "npm.cmd")) && !File.Exists(Path.Combine(folder, "npm"))) continue;
            foreach (var script in new[] { Path.Combine(folder, "node_modules", "npm", "bin", "npm-cli.js"), Path.Combine(folder, "..", "lib", "node_modules", "npm", "bin", "npm-cli.js") })
                if (File.Exists(script)) return Path.GetFullPath(script);
        }
        return "npm";
    }

    static string Tail(string words) => words.Trim() is { Length: > 0 } text ? (text.Length > 600 ? text[^600..] : text) : "no words";

    async Task<(int Exit, string Out, string Error)> RunAsync(string[] arguments, string cwd, TimeSpan bound, CancellationToken ct)
    {
        var spec = new ProcessSpec(Locate((Environment.GetEnvironmentVariable("PATH") ?? "").Split(Path.PathSeparator)), arguments, cwd, new Dictionary<string, string?> { ["NPM_CONFIG_UPDATE_NOTIFIER"] = "false" }, false, null);
        HeldProcess process;
        try { process = held.Start(spec, "toolchain:npm"); }
        catch (Exception e) when (e is IOException or Win32Exception or InvalidOperationException)
        {
            throw new InvalidOperationException($"npm could not be started: {e.Message}");
        }
        await using var _ = process;
        var output = Collect(process.Lines, "out", arguments[0]);
        var error = Collect(process.ErrorLines, "err", arguments[0]);
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(ct);
        limit.CancelAfter(bound);
        try
        {
            var exit = await process.Exited.WaitAsync(limit.Token);
            await Task.WhenAll(output, error).WaitAsync(TimeSpan.FromSeconds(10));
            return (exit, await output, await error);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested)
        {
            await process.EndTreeAsync();
            throw new InvalidOperationException($"npm {arguments[0]} did not end within {bound.TotalSeconds:0} s and was stopped");
        }
    }

    async Task<string> Collect(IAsyncEnumerable<string> lines, string stream, string verb)
    {
        var text = new StringBuilder();
        await foreach (var line in lines)
        {
            log($"npm {verb} {stream}: {line}");
            text.AppendLine(line);
        }
        return text.ToString();
    }
}

/// <summary>A folder standing for a registry: `<root>/<package>/<version>/` holds a package as npm would install it. The host uses it only
/// when a test says so (`DAORIS_HOST_REGISTRY` with `DAORIS_HOST_TESTING=1`), so a test installs with no network and no npm.</summary>
public sealed class FolderRegistry(string root) : IToolInstaller
{
    string Of(string package) => Path.Combine(root, package.Replace('/', Path.DirectorySeparatorChar));

    public Task<string> LatestAsync(string package, CancellationToken ct)
    {
        var versions = Directory.Exists(Of(package)) ? Directory.GetDirectories(Of(package)).Select(Path.GetFileName).OfType<string>().ToList() : [];
        if (versions.Count == 0) throw new InvalidOperationException($"the registry holds no package {package}");
        return Task.FromResult(versions.OrderBy(v => Version.TryParse(v.Split('-')[0], out var parsed) ? parsed : new Version(0, 0)).ThenBy(v => v, StringComparer.Ordinal).Last());
    }

    public Task<string> InstallAsync(string package, string version, string folder, CancellationToken ct)
    {
        var from = Path.Combine(Of(package), version);
        if (!Directory.Exists(from)) throw new InvalidOperationException($"the registry holds no {package}@{version}");
        var to = Path.Combine(folder, "node_modules", package.Replace('/', Path.DirectorySeparatorChar));
        foreach (var directory in Directory.GetDirectories(from, "*", SearchOption.AllDirectories)) Directory.CreateDirectory(directory.Replace(from, to));
        Directory.CreateDirectory(to);
        foreach (var file in Directory.GetFiles(from, "*", SearchOption.AllDirectories)) File.Copy(file, file.Replace(from, to), true);
        return Task.FromResult(NpmLayout.Program(folder, package));
    }
}
