using System.Text.RegularExpressions;
using Daoris.Kernel;

namespace Daoris.Work;

/// <summary>Where a holder reads (by the question's place), and how often the runner looks when nothing told it of a change.</summary>
public sealed record HolderOptions(Func<string, string> WorkingDirectoryOf, TimeSpan? Poll = null);

/// <summary>Runs the holders of role questions: each question whose casting names a holder is put to that holder's agent as one read-only
/// inquiry, the run's session is bound as the only one that may answer it, and the holder's last message beginning `YES` or `NO` is its
/// answer. A holder that cannot start, runs out of time or is refused moves the question up its line. A runner started again over the same
/// home inquires again for each question still open: a session bound by a process that died answers nothing.</summary>
public sealed partial class HolderRunner(Work work, IInquirer inquirer, IClock clock, HolderOptions options)
{
    static readonly TimeSpan NoDeadline = TimeSpan.FromMinutes(30);

    [GeneratedRegex(@"^(?<word>YES|NO)(?![A-Za-z0-9_])[\s:,.;\-–—]*(?<rest>[\s\S]*)$")]
    private static partial Regex Verdict();

    /// <summary>Until the token ends; the inquiries still running are ended with it, and answer nothing.</summary>
    public async Task RunAsync(CancellationToken ct)
    {
        var attempts = new Dictionary<(string Id, Holder Holder), Task>();
        try
        {
            while (!ct.IsCancellationRequested)
            {
                var signal = work.QuestionsChanged;
                var open = work.Unanswered();
                foreach (var q in open)
                    if (!attempts.ContainsKey((q.Id, q.Holder!))) attempts[(q.Id, q.Holder!)] = Task.Run(() => HoldAsync(q, ct), CancellationToken.None);
                foreach (var done in attempts.Keys.Where(k => open.All(q => q.Id != k.Id)).ToList()) attempts.Remove(done);
                try { await Task.WhenAny(signal, Task.Delay(options.Poll ?? TimeSpan.FromMilliseconds(250), ct)); }
                catch (OperationCanceledException) { break; }
            }
        }
        finally { await Task.WhenAll(attempts.Values); }
    }

    async Task HoldAsync(QuestionState q, CancellationToken ct)
    {
        var id = new QuestionId(q.Id);
        var holder = q.Holder!;
        var left = q.Asked.Deadline == default ? NoDeadline : q.Asked.Deadline - clock.Now;
        if (left <= TimeSpan.Zero) return;   // the question's own deadline answers it

        using var own = CancellationTokenSource.CreateLinkedTokenSource(ct);
        var ask = new InquiryAsk(holder.Agent, holder.Account == "any" ? null : holder.Account, holder.Model, holder.Effort,
            options.WorkingDirectoryOf(q.Asked.Place ?? "machine"), Prompt(q, holder), left);
        try
        {
            var reply = await inquirer.InquireAsync(ask, async session =>
            {
                try { await work.BindHolderAsync(id, session, own.Token); }
                catch (WorkRefusedException) { own.Cancel(); }   // answered meanwhile: nothing to hold
            }, own.Token);
            if (ct.IsCancellationRequested) return;
            await Settle(id, reply);
        }
        catch (OperationCanceledException) { }
        catch (WorkRefusedException) { }   // answered by someone else while this one ran
        catch (Exception e) when (e is InvalidOperationException or ArgumentException or IOException) { await work.MoveUpAsync(id, e.Message, ct); }
    }

    async Task Settle(QuestionId id, InquiryReply reply)
    {
        var couldNot = reply.Outcome is Outcome.Refused or Outcome.TimedOut;
        if (reply.Session is not { Length: > 0 } session || couldNot)
        {
            await work.MoveUpAsync(id, couldNot ? $"{reply.Outcome}: {reply.Raw}" : "the holder's run did not start", CancellationToken.None);
            return;
        }
        var (outcome, words) = Read(reply);
        await work.AnswerAsync(id, outcome, words, new Channel(Door.SessionKey, session, [], reply.Tier), CancellationToken.None);
    }

    /// <summary>`YES` is Pass and `NO` Red, the rest of the message their words; any other last message, or a run that broke, is Broken.</summary>
    static (Outcome Outcome, string Words) Read(InquiryReply reply)
    {
        if (reply.Outcome != Outcome.Pass) return (Outcome.Broken, reply.Raw);
        var last = reply.LastMessage.Trim();
        if (Verdict().Match(last) is not { Success: true } m)
            return (Outcome.Broken, $"the holder's last words began with neither YES nor NO: {(last.Length > 200 ? last[..200] : last)}");
        var rest = m.Groups["rest"].Value.TrimEnd();
        return (m.Groups["word"].Value == "YES" ? Outcome.Pass : Outcome.Red, rest.Length == 0 ? m.Groups["word"].Value : rest);
    }

    static string Prompt(QuestionState q, Holder holder) =>
        $"You hold the role \"{holder.Role}\" at {q.Asked.Place}. Read what you need and change nothing. Begin your last message with YES or NO, then your words.\nQuestion:\n{q.Asked.What}";
}
