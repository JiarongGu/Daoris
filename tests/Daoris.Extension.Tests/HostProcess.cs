using System.Diagnostics;
using System.Text;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Views;
using Xunit;

namespace Daoris.Extension.Tests;

/// <summary>The built console host as a person runs it, over a scratch home. Its environment is made here, so no provider's
/// program, sign-in or folder of the person at this machine can be found.</summary>
public abstract class HostProcess : IDisposable
{
    protected static readonly string Root = Up(AppContext.BaseDirectory);
    static readonly string Build = new DirectoryInfo(AppContext.BaseDirectory).Parent!.Name;
    protected readonly string scratch = Directory.CreateDirectory(Path.Combine(Root, "_fixtures",
        Environment.GetEnvironmentVariable("DAORIS_WSL") ?? "", $"extension-{Guid.NewGuid():N}")).FullName;
    /// <summary>The home a start opens, and the build that opens it.</summary>
    protected string Home { get; set; }
    protected string Host { get; set; } = Path.Combine(Output("src/Daoris.Drivers"), "daoris-host.dll");
    protected string Work => Path.Combine(scratch, "work");

    static string Up(string at)
    {
        while (!File.Exists(Path.Combine(at, "Daoris.Rebuild.slnx"))) at = Path.GetDirectoryName(at)!;
        return at;
    }

    protected static string Output(string project) => Path.Combine(Root, project, "bin", Build, "net10.0");
    protected static string Example(string name) => Output($"examples/extensions/Daoris.Example.{name}");

    protected HostProcess()
    {
        Home = Path.Combine(scratch, "home");
        foreach (var folder in new[] { Work, Path.Combine(scratch, "person"), Path.Combine(scratch, "temp") }) Directory.CreateDirectory(folder);
        var settings = Path.Combine(Home, Scope.Machine.File(grants: false));
        Directory.CreateDirectory(Path.GetDirectoryName(settings)!);
        File.WriteAllText(settings, """
            { "version": 1, "defaults": { "cast": { "provider": "echo" } }, "roles": { "builder": {} } }
            """);
    }

    Process Start(string[] args)
    {
        var dotnet = Path.GetDirectoryName(Environment.GetEnvironmentVariable("DOTNET_HOST_PATH")) ?? Path.GetFullPath(Path.Combine(
            System.Runtime.InteropServices.RuntimeEnvironment.GetRuntimeDirectory(), "..", "..", ".."));
        var start = new ProcessStartInfo(Path.Combine(dotnet, "dotnet"))
        {
            UseShellExecute = false, CreateNoWindow = true, WorkingDirectory = scratch,
            RedirectStandardInput = true, RedirectStandardOutput = true, RedirectStandardError = true,
            StandardInputEncoding = new UTF8Encoding(false), StandardOutputEncoding = Encoding.UTF8, StandardErrorEncoding = Encoding.UTF8,
        };
        var system = Environment.GetFolderPath(Environment.SpecialFolder.System);
        var kept = new[] { "SystemRoot", "SystemDrive", "ComSpec", "PATHEXT", "NUMBER_OF_PROCESSORS" }
            .Select(name => (name, Environment.GetEnvironmentVariable(name))).Where(v => v.Item2 is not null).ToList();
        start.Environment.Clear();
        foreach (var (name, value) in kept) start.Environment[name] = value;
        start.Environment["PATH"] = string.Join(Path.PathSeparator, dotnet, system);
        start.Environment["DAORIS_HOME"] = Home;
        foreach (var name in new[] { "USERPROFILE", "HOME", "APPDATA", "LOCALAPPDATA" }) start.Environment[name] = Path.Combine(scratch, "person");
        foreach (var name in new[] { "TEMP", "TMP" }) start.Environment[name] = Path.Combine(scratch, "temp");
        start.ArgumentList.Add(Host);
        foreach (var arg in args) start.ArgumentList.Add(arg);
        return Process.Start(start)!;
    }

    /// <summary>One command to its end.</summary>
    protected async Task<(int Exit, string Output, string Error)> Run(params string[] args)
    {
        using var process = Start(args);
        process.StandardInput.Close();
        var (output, error) = (process.StandardOutput.ReadToEndAsync(), process.StandardError.ReadToEndAsync());
        await Ended(process);
        return (process.ExitCode, await output, await error);
    }

    protected async Task<string> Done(params string[] args)
    {
        var (exit, output, error) = await Run(args);
        Assert.True(exit == 0, $"{string.Join(' ', args)} exited with {exit}. {output}{error}");
        return output;
    }

    static async Task Ended(Process process)
    {
        try { await process.WaitForExitAsync(Patience.Token); }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    }

    protected sealed record Line(string? Reply, string? Event, string? OperationId, JsonElement Data);

    /// <summary>A console seat that is open, read as JSON lines.</summary>
    protected sealed class Seat(Process process)
    {
        public async Task<Line> Next() => await process.StandardOutput.ReadLineAsync(Patience.Token) is { } line
            ? JsonSerializer.Deserialize<Line>(line, Messages.Json)!
            : throw new IOException($"The host closed. {await process.StandardError.ReadToEndAsync(Patience.Token)}");

        public void Send(object command) => process.StandardInput.WriteLine(JsonSerializer.Serialize(command, Messages.Json));

        public async Task<JsonElement> Ask(string command, object fields)
        {
            var line = JsonSerializer.SerializeToNode(fields, Messages.Json)!.AsObject();
            line["command"] = command;
            Send(line);
            Line next;
            do next = await Next();
            while (next.Reply is null);
            Assert.Equal(command, next.Reply);
            return next.Data;
        }

        public Task<JsonElement> Press(string row, string verb, object? payload = null, long version = 0) => Ask("press", new { row, verb, version, payload });

        /// <summary>Machine also asks how loaded the machine is, which is read only while a seat shows it.</summary>
        public async Task<IReadOnlyList<Row>> Open(string place, bool? machine = null) =>
            (await Ask("open", new { place, machine })).Deserialize<OpenReply>(Messages.Json)!.Snapshot!.Rows;

        /// <summary>Open the place again whenever something in it changed, until it shows what is waited for.</summary>
        public async Task<T> Until<T>(string place, Func<IReadOnlyList<Row>, T?> read, bool? machine = null) where T : class
        {
            await Ask("watch", new { place, machine });
            while (true)
            {
                if (read(await Open(place, machine)) is { } found) return found;
                while ((await Next()).Event != "change") { }
            }
        }
    }

    protected async Task Serve(Func<Seat, Task> visit)
    {
        using var process = Start(["serve", "--seat", "console"]);
        try
        {
            await visit(new(process));
            process.StandardInput.Close();
            // The last replies must not hold up the drain.
            await process.StandardOutput.ReadToEndAsync(Patience.Token);
            await process.WaitForExitAsync(Patience.Token);
            Assert.True(process.ExitCode == 0, await process.StandardError.ReadToEndAsync(Patience.Token));
        }
        finally { if (!process.HasExited) process.Kill(entireProcessTree: true); }
    }

    public void Dispose()
    {
        // A scanner can still hold a library the host just let go of, as in Testing's Scratch.
        try { Directory.Delete(scratch, recursive: true); } catch (Exception e) when (e is IOException or UnauthorizedAccessException) { }
        GC.SuppressFinalize(this);
    }
}
