using Daoris.Hal;

using Daoris.Driver.Claude;

namespace Daoris.Captures.Claude;

sealed class ClaudeCapture(bool dedicatedHome) : Provider("Claude", new ClaudeFindings())
{
    ConfigurationReads? reads;
    protected override string FileName(Recording first) => first.Arguments.Last();
    public override Scrub Scrubber(string work, string home, Func<string, bool> scan) => new ClaudeScrub(work, home, scan);
    public override Probe Scenario(int number, string home, string work, string model, TimeSpan hold, IFiles files) =>
        new Scenario(number, home, work, model, hold, files);
    public override (FilePath Path, bool Tree)? Transcript(string home, string work) => (FilePath.Parse(IClaudeProbe.TranscriptFolder(home, work)), true);

    public override IAsyncDisposable? Prepare(string home, string scratch, string work, IDictionary<string, string> env)
    {
        const string bash = "CLAUDE_CODE_GIT_BASH_PATH";
        if (Environment.GetEnvironmentVariable(bash) is { } value) env[bash] = value;
        if (!dedicatedHome || !OperatingSystem.IsWindows()) return null;
        reads = new();
        reads.Begin(home, scratch, work);
        return reads;
    }

    public override async Task Finish()
    {
        if (reads != null) Findings.Check(await reads.Unopened(), "CLAUDE.md and settings files unopened at monitored locations");
        else ((ClaudeFindings)Findings).UnprovenConfiguration();
    }
}
