using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal;
using Daoris.Hal.Protocol;
using Daoris.Hal.Service;
using Daoris.Hal.Windows;
using Daoris.Kernel;
using Daoris.Testing;
using Xunit;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Map.Windows.Tests;

public sealed class CommitTest
{
    [Fact]
    public async Task Hal_reads_the_packed_main_line_even_with_a_different_checkout_and_dirty_manifest()
    {
        using var scratch = new Scratch("map ");
        var root = new WindowsPaths().FromSystem(scratch.Path);
        var repo = root / "source";
        var processes = new SystemProcesses();
        var env = new Dictionary<string, string>(processes.RequiredEnvironment) { ["PATH"] = Environment.GetEnvironmentVariable("PATH")! };
        var span = TimeSpan.FromMinutes(1);
        using var bound = new CancellationTokenSource(span);
        var ct = bound.Token;
        async Task<string> Git(params string[] args)
        {
            var start = processes.Start(new("git", ["-c", "user.name=Test", "-c", "user.email=test@example.invalid", .. args], env, repo));
            await using var tree = Assert.IsType<StartResult.Started>(start).Tree;
            tree.Input.Close();
            var output = new StreamReader(tree.Output).ReadToEndAsync(ct);
            var error = new StreamReader(tree.Error).ReadToEndAsync(ct);
            Assert.Equal(0, (await tree.Exited.WaitAsync(ct)).Code);
            await error;
            return (await output).Trim();
        }
        Directory.CreateDirectory(scratch.Sub("source/app"));
        await Git("init", "-b", "main");
        await File.WriteAllTextAsync(scratch.Sub("source/daoris.json"), "{}", ct);
        await File.WriteAllTextAsync(scratch.Sub("source/package.json"), "{}" + new string(' ', 4 << 20), ct);
        var manifest = scratch.Sub("source/app/package.json");
        var padding = new string('a', 1024);
        await File.WriteAllTextAsync(manifest, $$$"""
            {"description":"{{{padding}}}","dependencies":{
            "kept":"1"}}
            """, ct);
        await Git("add", ".");
        await Git("commit", "-m", "main");
        var tip = await Git("rev-parse", "main");
        await Git("switch", "-c", "side");
        await File.WriteAllTextAsync(manifest, JsonSerializer.Serialize(new { description = padding, name = "different" }), ct);
        await Git("commit", "-am", "side");
        await Git("gc");
        await File.WriteAllTextAsync(manifest, "{", ct);
        Directory.CreateDirectory(scratch.Sub("settings/repositories"));
        await File.WriteAllTextAsync(scratch.Sub("settings/repositories/app.json"),
            JsonSerializer.Serialize(new { version = 1, repositoryFolder = repo.Text }), ct);

        var services = new Services(HalService.Member, ConfigurationService.Member, MapService.Member, WindowAsks.Member);
        var clock = TimeProvider.System;
        using var record = new SqliteStore(":memory:");
        await using var bus = Microkernel.Open(record, clock, services.Charter, TimeSpan.FromSeconds(1), span);
        var members = services.Attach(bus);
        var running = new List<Task>();
        try
        {
            running.Add((await HalService.OpenAsync(members["hal"], new SystemFiles(clock), processes, null, 2, span, clock, ct)).RunAsync());
            running.Add((await ConfigurationService.OpenAsync(members["config"], services, root.Text, span, clock, ct)).RunAsync());
            running.Add((await MapService.OpenAsync(members["map"], span, clock, ct, env["PATH"])).RunAsync());
            async Task<JsonElement> Ask(string name)
            {
                var answer = await members["window"].CallAsync(new(Act(name), "window")
                {
                    Request = true, Deadline = clock.GetUtcNow() + span, Body = """{"repository":"app"}""",
                }, cancel: ct);
                Assert.True(answer.Reply?.Message.Kind == Done, answer.Reply?.Message.Text);
                return JsonElement.Parse(answer.Reply!.Message.Text!);
            }
            var coverage = await Ask("refresh_dependencies");
            var large = Assert.Single(coverage.GetProperty("unreadable").EnumerateArray());
            Assert.Equal("package.json", large.GetProperty("path").GetString());
            Assert.Contains("limit", large.GetProperty("why").GetString());
            var half = Assert.Single((await Ask("read_dependencies")).GetProperty("unmatched").EnumerateArray());
            Assert.Equal("npm/kept", half.GetProperty("surface").GetProperty("key").GetString());
            var proof = half.GetProperty("evidence");
            Assert.Equal(tip, proof.GetProperty("commit").GetString());
            Assert.Equal("app/package.json", proof.GetProperty("path").GetString());
            Assert.Equal(2, proof.GetProperty("line").GetInt32());
            var commands = record.Broadcasts(0, long.MaxValue).Where(row => row.Kind == HalProtocol.Start)
                .Select(row => record.Get(row.Seq)!.Message).ToArray();
            Assert.All(commands, command => Assert.Equal("git", command.Subject));
            foreach (var name in new[] { "rev-parse", "ls-tree", "cat-file" })
                Assert.Contains(commands, command => ((Value.Texts)command.Attrs["args"]!).V.Contains(name));
        }
        finally
        {
            foreach (var name in new[] { "map", "config", "hal" }) await members[name].DisposeAsync();
            await Task.WhenAll(running).WaitAsync(ct);
        }
    }
}
