using System.Collections.Immutable;
using System.Text;
using Daoris.Doctrine;
using Daoris.Hal;
using Daoris.Runtime;

namespace Daoris.Captures;

/// <summary>The system's watch on files a capture must prove no process opened, from its start until asked.</summary>
interface IOpenWatch : IAsyncDisposable
{
    Task<bool> Unopened();
}

/// <summary>One driver's probe. The tool finds each in its own assembly; its word on the command line is its name.</summary>
abstract class Provider(string name, Findings findings)
{
    public Findings Findings => findings;
    public string Word => name.ToLowerInvariant();
    /// <summary>Its usage after the account folder and model: its word and the options it reads.</summary>
    public virtual string Help => Word;
    /// <summary>Takes the options after the account folder and model; false refuses them.</summary>
    public virtual bool Options(IReadOnlyList<string> options) => options.Count == 0;
    readonly string file = Guid.NewGuid().ToString();
    public string Output(Recording first) => $"tests/Daoris.Driver.{name}.Tests/Captures/{FileName(first)}.json";
    protected virtual string FileName(Recording first) => file;
    public abstract Scrub Scrubber(string work, string home, Func<string, bool> scan);
    public abstract Probe Scenario(int number, string home, string work, string model, TimeSpan hold, IFiles files);
    public virtual void Launched(StartSpec start) { }
    public virtual IAsyncDisposable? Prepare(string home, string scratch, string work, IDictionary<string, string> env,
        Func<IEnumerable<string>, IOpenWatch> watch) => null;
    public virtual Task Finish() => Task.CompletedTask;
    public abstract (FilePath Path, bool Tree)? Transcript(string home, string work);

    public static IEnumerable<Provider> All() => typeof(Provider).Assembly.GetTypes()
        .Where(type => type.IsSubclassOf(typeof(Provider)) && !type.IsAbstract).OrderBy(type => type.Name)
        .Select(type => (Provider)Activator.CreateInstance(type)!);
}

static class Capture
{
    public static async Task<CaptureSet> Run(Provider provider, string root, string account, string model, IFiles files,
        IProcesses processes, Func<IEnumerable<string>, IOpenWatch> watch, CancellationToken ct, TimeSpan? hold = null,
        TimeProvider? clock = null)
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
        var scrub = provider.Scrubber(work.Text, home, scan);
        scrub.Identifier(model, "model");
        var env = ImmutableSortedDictionary.CreateBuilder<string, string>();
        foreach (var key in new[] { "PATH", "PATHEXT", "COMSPEC", "ProgramFiles" })
            if (Environment.GetEnvironmentVariable(key) is { } value) env[key] = value;
        foreach (var key in new[] { "HOME", "USERPROFILE", "TEMP", "TMP" }) env[key] = scratch.Text;
        var findings = provider.Findings;
        var tapes = new List<Recording>();
        string? mark = null;
        Exception? failure = null;
        try
        {
            await files.CreateFolderAsync(work).AsTask().WaitAsync(ct);
            await using var monitor = provider.Prepare(home, scratch.Text, work.Text, env, watch);
            for (var number = 1; number <= 2; number++)
            {
                await using var machine = new Machine(files, processes);
                var run = provider.Scenario(number, home, work.Text, model, hold ?? TimeSpan.FromMilliseconds(400), files);
                try { await run.Play(machine, mark, env.ToImmutable(), ct, clock); }
                catch (MarkRefusedException)
                {
                    findings.Check(false, "resume refused the mark or could not find its transcript");
                    if (machine.Start != null) tapes.Add(run.Refused(machine));
                    break;
                }
                finally { if (number == 1 && machine.Start != null) provider.Launched(machine.Start); }
                tapes.Add(await run.Evaluate([.. machine.Start.Arguments], findings, ct));
                mark = run.Mark;
                if (mark == null || !findings.CanResume) break;
            }
            await provider.Finish();
            var (data, json) = scrub.Clean(findings.Finish(tapes));
            var output = repo / provider.Output(data.Runs[0]);
            await files.CreateFolderAsync(output.Parent!.Value).AsTask().WaitAsync(ct);
            await files.WriteWholeAsync(output, Encoding.UTF8.GetBytes(json), ct);
            return data;
        }
        catch (Exception error)
        {
            failure = error;
            throw;
        }
        finally
        {
            using var cleanup = new CancellationTokenSource(TimeSpan.FromSeconds(10));
            async Task Remove(FilePath path, bool tree) => await files.DeleteAsync(path, tree, cleanup.Token).AsTask().WaitAsync(cleanup.Token);
            async Task RemoveTranscript()
            {
                if (provider.Transcript(home, work.Text) is { } transcript) await Remove(transcript.Path, transcript.Tree);
            }
            var removals = Task.WhenAll(Remove(scratch, true), RemoveTranscript());
            try { await removals; }
            catch (Exception error) when (failure != null || removals.Exception?.InnerExceptions.Count > 1)
            {
                var causes = removals.Exception?.InnerExceptions.AsEnumerable() ?? [error];
                throw new AggregateException(failure == null ? causes : causes.Prepend(failure));
            }
        }
    }
}
