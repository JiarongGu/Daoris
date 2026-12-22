using Daoris.Hal;

using Daoris.Driver.Claude;

namespace Daoris.Captures.Claude;

sealed class ClaudeCapture() : Provider("Claude", new ClaudeFindings())
{
    const string Dedicated = "--dedicated-home";
    bool dedicatedHome;
    IOpenWatch? reads;
    public override string Help => $"{Word} [{Dedicated}]   {Dedicated}: no other session uses that home during capture";
    public override bool Options(IReadOnlyList<string> options)
    {
        dedicatedHome = options is [Dedicated];
        return options.Count == 0 || dedicatedHome;
    }

    protected override string FileName(Recording first) => first.Arguments.Last();
    public override Scrub Scrubber(string work, string home, Func<string, bool> scan) => new ClaudeScrub(work, home, scan);
    public override Probe Scenario(int number, string home, string work, string model, TimeSpan hold, IFiles files) =>
        new Scenario(number, home, work, model, hold, files);
    public override (FilePath Path, bool Tree)? Transcript(string home, string work) => (FilePath.Parse(Launch.TranscriptFolder(home, work)), true);

    public override IAsyncDisposable? Prepare(string home, string scratch, string work, IDictionary<string, string> env,
        Func<IEnumerable<string>, IOpenWatch> watch)
    {
        const string bash = "CLAUDE_CODE_GIT_BASH_PATH";
        if (Environment.GetEnvironmentVariable(bash) is { } value) env[bash] = value;
        if (!dedicatedHome) return null;
        return reads = watch(Configuration(home, scratch, work));
    }

    // The instructions and settings Claude Code reads from its home and from the folders it starts in.
    static IEnumerable<string> Configuration(string home, string scratch, string work)
    {
        yield return Path.Combine(home, "CLAUDE.md");
        yield return Path.Combine(home, "settings.json");
        yield return Path.Combine(home, "settings.local.json");
        foreach (var folder in new[] { scratch, work })
            foreach (var name in new[] { "CLAUDE.md", "CLAUDE.local.md", ".claude/CLAUDE.md", ".claude/settings.json", ".claude/settings.local.json" })
                yield return Path.Combine(folder, name);
    }

    public override async Task Finish()
    {
        if (reads != null) Findings.Check(await reads.Unopened(), "CLAUDE.md and settings files unopened at monitored locations");
        else ((ClaudeFindings)Findings).UnprovenConfiguration();
    }
}
