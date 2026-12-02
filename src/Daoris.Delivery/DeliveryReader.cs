using System.Text.RegularExpressions;
using Daoris.Agents;
using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>The reader: an agent of another family than the builder's, asked in the run's copy (Agents' inquiry: read-only, every permission
/// ask denied, ended at the deadline), given the change against the line and the repository's brief. What it says begins `PASS` or `RED`
/// (then its findings); anything else is Broken. This unit reads the verdict; Agents never reads the words.</summary>
public sealed partial class Delivery
{
    const int MaxPatch = 60_000, MaxBrief = 20_000;

    static readonly Regex Verdict = new(@"^(?<word>PASS|RED)\b[\s:\-]*(?<rest>.*)$", RegexOptions.Singleline);

    async Task<Result> ReadAsync(string id, RunState run, Answerer who, string copyPath, TimeSpan limit, CancellationToken ct)
    {
        var main = options.Locate(new RepoId(run.Taken.Repo));
        var prompt = Prompt(Candidates.Patch(main, run.Taken.Line, run.Candidate!.Commit, MaxPatch), Candidates.Brief(main, run.Taken.Line, MaxBrief));
        var cast = options.Casting.Of("reader", new RepoId(run.Taken.Repo)) is { } row && row.Agent == who.Agent!.Value ? row : null;   // a model names one agent's own
        var answer = await options.Inquirer!.InquireAsync(new InquiryAsk(who.Agent!.Value, null, cast?.Model, cast?.Effort, copyPath, prompt, limit), _ => Task.CompletedTask, ct);
        return answer.Outcome == Outcome.Pass ? Parse(answer.LastMessage.Trim(), answer.Tier) : new Result(answer.Outcome, answer.Raw, answer.Tier);
    }

    static Result Parse(string words, string? tier)
    {
        if (Verdict.Match(words) is not { Success: true } match)
            return new Result(Outcome.Broken, $"the reader's words began with neither PASS nor RED: {(words.Length > 200 ? words[..200] : words)}", tier);
        var rest = match.Groups["rest"].Value.Trim();
        return match.Groups["word"].Value == "PASS" ? new Result(Outcome.Pass, rest.Length == 0 ? null : rest, tier)
            : new Result(Outcome.Red, rest.Length == 0 ? "the reader said RED and gave no findings" : rest, tier);
    }

    // The brief goes last: it is the repository's own words, and what it says outranks the template above it.
    static string Prompt(string patch, string brief) => $"""
        You are the reader of a change that is about to land on its line. Read the change below against the repository's brief; you may read
        files in this copy, and you may not change anything. Begin your last message with PASS if the change may land, or with RED followed by
        what must be fixed. Your last message is the verdict: nothing but your verdict and, for RED, your findings.

        # The change

        {patch}

        # The repository's brief

        {brief}
        """;
}
