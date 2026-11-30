using System.Text;
using System.Text.RegularExpressions;
using Daoris.Agents;
using Daoris.Copies;
using Daoris.Kernel;

namespace Daoris.Delivery;

/// <summary>The reader: an agent of another family than the builder's, started in the run's copy with every permission ask denied, given
/// the change against the line and the repository's brief. What it says begins `PASS` or `RED` (then its findings); anything else is Broken.</summary>
public sealed partial class Delivery
{
    const int MaxPatch = 60_000, MaxBrief = 20_000;

    static readonly Regex Verdict = new(@"^(?<word>PASS|RED)\b[\s:\-]*(?<rest>.*)$", RegexOptions.Singleline);

    async Task<Result> ReadAsync(string id, RunState run, Answerer who, string copyPath, TimeSpan limit, CancellationToken ct)
    {
        var main = options.Locate(new RepoId(run.Taken.Repo));
        var prompt = Prompt(Candidates.Patch(main, run.Taken.Line, run.Candidate!.Commit, MaxPatch), Candidates.Brief(main, run.Taken.Line, MaxBrief));
        using var deadline = CancellationTokenSource.CreateLinkedTokenSource(ct);
        deadline.CancelAfter(limit);

        Agents.Run reading;
        try
        {
            reading = await options.Agents!.StartAsync(new StartRequest(who.Agent!, who.Account, copyPath, prompt, null, null, null, [],
                (_, _) => Task.FromResult(PermissionVerdict.Deny("a reader reads and changes nothing")), RunMode.Read), deadline.Token);
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new Result(Outcome.TimedOut, "the reader did not start in time", null); }
        catch (Exception e) when (e is ArgumentException or InvalidOperationException) { return new Result(Outcome.Refused, e.Message, null); }

        var said = new StringBuilder();
        string? tier = null;
        Ended? end = null;
        try
        {
            await foreach (var fact in reading.Facts.WithCancellation(deadline.Token))
            {
                switch (fact)
                {
                    case Said s: said.Append(s.Text); break;
                    case MessageEnded: said.Clear(); break;   // only the last message is the verdict
                    case TierRan t: tier = t.Ran ?? t.Acknowledged ?? t.Asked; break;
                    case TurnEnded: await reading.FinishAsync(); break;   // one turn is the whole reading
                    case Ended e: end = e; break;
                }
            }
        }
        catch (OperationCanceledException) when (!ct.IsCancellationRequested) { return new Result(Outcome.TimedOut, "the reader did not answer in time", tier); }
        finally { if (end is null) await reading.CancelAsync(); }

        return end switch
        {
            { Kind: EndKind.Done } => Parse(said.ToString().Trim(), tier),
            { Kind: EndKind.Limit or EndKind.Access } => new Result(Outcome.Refused, end.Raw, tier),
            { Kind: EndKind.Fatal } when end.Raw?.Contains("refusal", StringComparison.OrdinalIgnoreCase) == true => new Result(Outcome.Refused, end.Raw, tier),
            _ => new Result(Outcome.Broken, end?.Raw ?? "the reader ended without a word", tier),
        };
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
