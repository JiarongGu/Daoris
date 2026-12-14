using System.Collections.Immutable;
using System.Text;
using Daoris.Doctrine;
using Daoris.Hal;
using Daoris.Runtime;

namespace Daoris.Driver.Claude;

static class Capture
{
    public static async Task<CaptureSet> Run(string root, string account, string model, IFiles files, IProcesses processes,
        CancellationToken ct, TimeSpan? hold = null, bool machineSettings = false, bool dedicatedHome = false)
    {
        var home = Path.TrimEndingDirectorySeparator(Path.GetFullPath(account)).Replace('\\', '/');
        var repo = FilePath.Parse(Path.GetFullPath(root).Replace('\\', '/'));
        var scratch = repo / "_fixtures" / ("capture-" + Guid.NewGuid().ToString("N"));
        var work = scratch / "work";
        Func<string, bool> scan;
        try { scan = Checks.PrivateNameScan(root); }
        catch (Exception e) when (e is IOException or InvalidDataException or UnauthorizedAccessException)
        {
            throw new InvalidDataException("Cannot load the private-name list declared in daoris.json.");
        }
        var scrub = new Scrub(work.Text, home, scan);
        scrub.Identifier(model, "model");
        var env = ImmutableSortedDictionary.CreateBuilder<string, string>();
        foreach (var key in new[] { "PATH", "PATHEXT", "COMSPEC", "ProgramFiles", "CLAUDE_CODE_GIT_BASH_PATH" })
            if (Environment.GetEnvironmentVariable(key) is { } value) env[key] = value;
        foreach (var key in new[] { "HOME", "USERPROFILE", "TEMP", "TMP" }) env[key] = scratch.Text;
        var findings = new Findings();
        var tapes = new List<Recording>();
        string? mark = null;
        try
        {
            await files.CreateFolderAsync(work);
            await using var reads = dedicatedHome ? new ConfigurationReads() : null;
            if (OperatingSystem.IsWindows()) reads?.Begin(home, work.Text, root, machineSettings);
            for (var number = 1; number <= 2; number++)
            {
                await using var machine = new Machine(files, processes);
                var run = new Scenario(number, home, work.Text, model, hold ?? TimeSpan.FromMilliseconds(400), files);
                try { await run.Play(machine, mark, env.ToImmutable(), ct); }
                catch (MarkRefusedException)
                {
                    findings.Check(false, "resume refused the mark or could not find its transcript");
                    break;
                }
                tapes.Add(await run.Evaluate(machine.Arguments, findings, ct));
                mark = run.Mark;
                if (mark == null || !findings.CanResume) break;
            }
            if (reads != null && OperatingSystem.IsWindows())
                findings.Check(await reads.Unopened(), "CLAUDE.md and settings files unopened at monitored locations");
            else findings.UnprovenConfiguration();
            var (data, json) = scrub.Clean(findings.Finish(tapes));
            var output = repo / "tests/Daoris.Driver.Claude.Tests/Captures";
            await files.CreateFolderAsync(output);
            await files.WriteWholeAsync(output / $"{tapes[0].Arguments.Last()}.json", Encoding.UTF8.GetBytes(json), ct);
            return data;
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            async Task Remove(FilePath path) => await files.DeleteAsync(path, true, cleanup.Token);
            await Task.WhenAll(Remove(scratch), Remove(FilePath.Parse(Launch.TranscriptFolder(home, work.Text))));
        }
    }
}
