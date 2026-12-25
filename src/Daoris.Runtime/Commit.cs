using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    static Message Accepted(Message request) => new(request.Kind == Say ? Queued : CarriedOut, request.Subject);

    static string Named(ActId act) => FormattableString.Invariant($"{act.Run}/{act.Turn}/{act.Id}");
    static string ActKey(SessionFact.ActIntended i) => $"act/{i.Session}/{Named(i.Act)}";

    Message Publication(Session s, SessionFact.ActIntended i, Card? driver) => new(i.Door is { } door ? Act(door) : Own(i.Class), i.Session)
    {
        Key = ActKey(i), Body = i.Input, Attrs = About(s, i, driver),
        // The current gate rules own the person's wait, including after a reload.
        // Leave room for the service to take the request after even the longest ask.
        Request = i.Door is not null, Deadline = i.Door is null ? null : writes.Deadline + Core.AskWait,
    };

    // A door's service works in the session's folder. A program it keeps for the run opens its group
    // inside the run's launch, so it is measured with the run and ends with it.
    static Attrs About(Session s, SessionFact.ActIntended i, Card? driver)
    {
        // A card names the act it holds, so whether it was ever let begin can be read from the record.
        var attrs = Attrs.None.With("act", Named(i.Act));
        if (driver?.DeliversRefusalReason == true) attrs = attrs.With("deliversRefusalReason", "true");
        if (i.Door is null) return attrs;
        attrs = attrs.With("folder", s.Folder);
        if (s.Runs.LastOrDefault()?.Site is { } site) attrs = attrs.With("site", site);
        if (i.Door == Session.HandBack && i.Files is { Count: > 0 } files)
            attrs = attrs.With("files", new Value.Texts([.. files.Select(file => file.Path)]));
        return s.Launches.LastOrDefault().Fact is { } opening ? attrs.With("launch", opening.Launch) : attrs;
    }

    // The session's own facts are the same for an act at work and one that waits for the person. Its card tells them apart, also after a restart.
    SessionFact NeverBegun(SessionFact fact)
    {
        if (fact is not SessionFact.CutOff cut) return fact;
        lock (gate) return cards.Waits(cut.Session, Named(cut.Act)) ? Machine.Unstarted(cut) : cut;
    }

    sealed class FactRefused(string why) : InvalidOperationException(why);

    internal delegate void Append(Unit unit, Action<int, Func<Task>> onRefusal);

    internal async Task<bool> WriteAsync(Machine.Step step, Append? append = null, Handle? agent = null,
        CancellationToken? until = null, Life.FromRun? retry = null, DateTimeOffset? deadline = null)
    {
        // A watcher can press as soon as the request commits, before the writer resumes.
        var reserved = step.Written.OfType<SessionFact.Requested>().SingleOrDefault()?.Session;
        if (reserved is not null) living[reserved] = new Life(stop.Token);
        try
        {
            var committed = await CommitAsync(step, append, agent, until, retry, deadline).ConfigureAwait(false);
            if (!committed || reserved is null) return committed;
            lock (gate)
            {
                if (stop.IsCancellationRequested) return true;
                var life = living[reserved];
                life.Seed(Machine.Prepare(table.Sessions[reserved]));
                Begin(reserved, life);
                reserved = null;
            }
            return true;
        }
        finally
        {
            if (reserved is not null && living.TryRemove(reserved, out var unused))
                using (unused) await Task.WhenAll(unused.Left().Select(a => Refuse(a, stop.IsCancellationRequested))).ConfigureAwait(false);
        }
    }

    async Task<bool> CommitAsync(Machine.Step step, Append? append, Handle? agent, CancellationToken? until, Life.FromRun? retry, DateTimeOffset? deadline)
    {
        var facts = step.Written.ToArray();
        for (var i = 0; i < facts.Length; i++) facts[i] = await Kept(NeverBegun(facts[i])).ConfigureAwait(false);
        // The driver can take time to close. Stop and cancellation of plugin work must be one commit.
        var terminal = step.Terminal ?? facts.OfType<SessionFact.Became>().FirstOrDefault(b => b.State == SessionState.Stopping)?.Session;
        var refusals = new List<(int Index, Func<Task> Handle)>();
        int lastWithdrawal = -1;

        // A unit is single use. Rebuild its calls and receipts from the same
        // staged facts on each attempt, keeping any large result just once.
        Task<Sent[]> Submit()
        {
            (until ?? stop.Token).ThrowIfCancellationRequested();
            using var unit = handle.BeginUnit();
            foreach (var fact in facts) unit.Send(fact.ToMessage());
            lastWithdrawal = -1;
            if (terminal is { } id)
            {
                var session = Table()[id];
                if (step.Terminal is not null)
                    foreach (var key in session.Withdrawals) lastWithdrawal = unit.Withdraw(key, agent, forSubject: id);
                foreach (var act in session.Open.Values)
                    if (act.Intent.Door?.StartsWith("plugin.", StringComparison.Ordinal) == true)
                        lastWithdrawal = unit.Withdraw(ActKey(act.Intent), agent, forSubject: id);
            }
            refusals.Clear();
            append?.Invoke(unit, (index, handler) => refusals.Add((index, handler)));
            return facts.Length == 0 && refusals.Count == 0 ? Task.FromResult(Array.Empty<Sent>()) : unit.CommitAsync();
        }

        while (true)
        {
            // Live settlement re-enters through the inbox to see intervening facts.
            var results = await writes.TryAsync(Submit, until ?? stop.Token, deadline ?? retry?.Deadline,
                defer: retry is null ? null : (delay, by) => retry.From.Retry(retry with { Deadline = by }, delay)).ConfigureAwait(false);
            if (results is null) return false;
            var refused = Array.FindIndex(results, r => r.Verdict is Verdict.Denied or Verdict.Unread);
            if (refused < 0)
            {
                lock (gate)
                    for (var i = 0; i < facts.Length; i++)
                    {
                        table = table.Fold(facts[i], results[i].Seq, clock.GetUtcNow(), out var wakes);
                        foreach (var wake in wakes) Post(wake.Session, wake);
                    }
                break;
            }
            if (refused >= facts.Length && refused <= lastWithdrawal)
            {
                terminal = null; // Retry once with the same facts and receipts, omitting all withdrawals.
                continue;
            }
            await DiscardAsync(facts).ConfigureAwait(false);
            if (refused < facts.Length) throw new FactRefused($"{facts[refused].Kind} was refused: {results[refused].Reason}");
            await refusals.Single(r => r.Index == refused).Handle().ConfigureAwait(false);
            return false;
        }
        foreach (var close in facts.OfType<SessionFact.Closed>())
            if (Table()[close.Session] is { Parent: { } parent } child)
                Post(parent.Session, Returned(child)!);
        return true;
    }

    async Task ApplyAsync(Session s, Life life, Machine.Step step, object? input, Receipt? delivery, Life.FromRun? proof)
    {
        // A close or stop can release the checkout to Work as soon as it commits.
        if (life.Command is not null && (step.Terminal is not null ||
            step.Written.Any(f => f is SessionFact.Became { State: SessionState.Stopping })))
            await life.EndCommandAsync().ConfigureAwait(false);
        var agent = life.Agent;
        var start = step.StartsWork && life.Work is { Started: false } ? life.Work : null;
        var calls = new List<Func<Task<Input>>>();
        (Input.Park Timer, DateTimeOffset Due)? park = null;
        DateTimeOffset? pause = null;
        Task Retry(bool work) => Machine.Retry(input, work) is { } retry ? StepAsync(s.Id, life, proof ?? retry) : Task.CompletedTask;
        Task LostWork() { life.EndWork(); return Retry(true); }
        Task LostVerb() { life.Answered(lost: true); return Retry(false); }
        // The kernel gives a notice out once, for one lease. What it says stands after that, so it comes to the session again as its next item. To decide
        // it here could wait on the account's reset, which this very write may hold.
        Task LostNotice()
        {
            if (input is not (Input.Reset or Input.Park or Input.Wake)) return Retry(false);
            life.Repeat(input);
            return Task.CompletedTask;
        }
        static Task NoWake() => throw new InvalidOperationException("the session's wake was refused");

        void Add(Unit unit, Action<int, Func<Task>> on)
        {
            calls.Clear();
            void Call(Do action, Message message, Func<Answer, Input> map, int? re = null)
            {
                // Keyed doors and questions survive shutdown. Only an own permission belongs to the run.
                var token = action is Do.Publish { Intent.Door: null } ? life.Current!.Token : CancellationToken.None;
                var (index, pending) = unit.Call(message, agent, re, token);
                async Task<Input> Answered() => map(await pending.ConfigureAwait(false));
                calls.Add(Answered);
                on(index, async () =>
                {
                    var resolved = step.Resolved(s, action, await Answered().ConfigureAwait(false));
                    await ApplyAsync(s, life, resolved, input, delivery, proof).ConfigureAwait(false);
                });
            }

            if (delivery?.Read is { Request: false } read) on(unit.Acknowledge(read.Receipt, by: agent), LostNotice);
            if (start is not null) on(unit.Start(start.Receipt, agent), LostWork);
            foreach (var action in step.Then)
                switch (action)
                {
                    case Do.Reply reply:
                        var taken = life.Work!;
                        var attrs = reply.Kind == WorkAnswer ? Attrs.None.With(AnsweredByAttr, s.Id) : Attrs.None;
                        var message = new Message(reply.Kind, taken.Message.Message.Subject)
                            { Body = reply.Body, Attrs = KeptFile.Write(reply.Files) is { } files ? attrs.With(FilesAttr, files) : attrs };
                        on(unit.Acknowledge(taken.Receipt, message, agent), LostWork);
                        break;
                    case Do.ReturnOffer offer:
                        var now = clock.GetUtcNow();
                        var next = offer.NextPull(s, life.Park, now);
                        pause = next > now ? next : null;
                        on(unit.GiveBack(delivery!.Read.Receipt, next is null && offer.Busy ? now + policy.Reoffer : next <= now ? now + policy.Backoff : now, agent), () => Retry(false));
                        break;
                    case Do.GiveBack:
                        var receipt = life.Work!.Receipt;
                        on(life.Take == WorkTake.Lost ? unit.Acknowledge(receipt, by: agent)
                            : unit.GiveBack(receipt, clock.GetUtcNow(), agent), LostWork);
                        break;
                    case Do.Notify:
                    case Do.Release { Drain: true } when life.Reading is { IsCompleted: false }:
                        on(unit.Send(new Message(WorkReady, s.Id) { About = agent!.Consumer }), NoWake);
                        break;
                    case Do.Publish p:
                        Call(p, Publication(s, p.Intent, life.Current?.Card), a => new Input.Published(p.Intent.Act, a, p.Index is null)
                            { Past = p.Intent.Door == Session.Ask ? AskedOn(a) : null }, p.Index);
                        break;
                    case Do.Send q:
                        Call(q, q.Route.Request, a => Question.Answered(q.Route.Question, a));
                        break;
                }
            if (life.InHand?.Read is { } verb)
            {
                if (step.VerbAnswer is { } action)
                {
                    var reply = action is Do.Refuse denied ? Refusal(verb.Message.Message, denied) : Accepted(verb.Message.Message);
                    on(unit.Acknowledge(verb.Receipt, reply), LostVerb);
                }
                else if (step.StartsVerb(input) && !verb.Started) on(unit.Start(verb.Receipt), LostVerb);
            }
            var timers = step.Timers(s);
            if (timers.Park is { } idle)
            {
                park = (new(idle.Run, idle.Turn), clock.GetUtcNow() + policy.Park);
                on(unit.Send(new Message(Park, s.Id)
                {
                    About = idle.Consumer, Due = park.Value.Due, Body = JsonSerializer.Serialize(park.Value.Timer),
                }), NoWake);
            }
            if (timers.Reset is { Limits.Wait: { } reset } waiting)
                on(unit.Send(new Message(Reset, s.Id)
                {
                    About = waiting.Consumer, Due = reset.Next,
                    Body = JsonSerializer.Serialize(new Input.Reset(waiting.Run, waiting.Turn, "continue"), SessionFact.Wire),
                }), NoWake);
        }

        // Bind only the step accepting the verb. Settlement and autonomous limits
        // can also write a state while some other receipt is in hand.
        var stop = input is Verb.Stop or Verb.ChangeLimit ? step.Written.OfType<SessionFact.Became>()
            .FirstOrDefault(b => b.State is SessionState.Stopping or SessionState.Stopped) : null;
        if (stop is not null && life.InHand?.Read.Message is { } request)
            step = step with { Written = step.Written.Replace(stop, stop with { Re = request.Seq, StopKey = request.Message.Key }) };

        try
        {
            Task<bool> Submit(Machine.Step chosen, CancellationToken until)
            {
                step = chosen;
                return WriteAsync(step, Add, agent, until, proof);
            }
            var committed = input is Input.Reset && !step.Written.IsEmpty
                ? await CommitResetAsync(s, step, Submit, life.Token).ConfigureAwait(false)
                : await Submit(step, life.Token).ConfigureAwait(false);
            if (delivery is not null) life.Reading = null;
            if (input is Input.Offer { Work: null }) delivery?.Renewal?.Dispose();
            if (!committed) return;
        }
        catch (Exception e) when (e is not OperationCanceledException && step.VerbAnswer is Do.Refuse && step.Written.IsEmpty)
        {
            life.Answered();
            return;
        }
        if (input is Input.Settled settled)
        {
            if (settled.Request is { Failure: null, Unexpected: false } && s.Resident && settled.Run == s.Run
                && (s.Summarising ? s.Compactions.LastOrDefault() is { Step: "summary", Failed: null } change && change.Run == s.Run
                    : s.EndReason != "providerFailed")
                && settled.Took is { } took)
                life.Place?.Learn(s.Runs[^1].Provider, took);
            life.Detach();
        }
        // The next run and the helpers of this one open with what the run took.
        if (step.Written.OfType<SessionFact.Moved>().FirstOrDefault(m => m.InPlace) is { } adjusted)
        {
            life.Current!.Adjusted(adjusted);
            (life.Given, life.Summary) = (life.Given! with { Cast = adjusted.To, Pinned = adjusted.Pinned }, null);
        }
        if (start is not null) life.StartWork();
        if (park is not null) life.Park = park;
        // A returned offer may have paused the reader until the old reset.
        if (s.Limits.Wait is not null && step.Written.Any(f => f is SessionFact.Waiting or SessionFact.Moved)) life.ResumePull();
        if (pause is { } at)
        {
            var delay = at - clock.GetUtcNow();
            if (delay > TimeSpan.Zero) life.PausePull(delay, clock);
        }
        if (step.VerbAnswer is not null) life.Answered();
        else if (step.StartsVerb(input)) life.StartVerb();
        // What the kernel answered with the commit is there now and is posted in the order it was asked for.
        foreach (var answered in calls) _ = life.AwaitAsync(agent!, answered());
        if (step.Terminal is not null)
        {
            // A child or an outstanding door can retain the consumer after
            // Stop. Its unentered questions must not survive until Resume.
            life.Direct.Release();
            EndChildren(s);
        }
        foreach (var action in step.Then) await CarryAsync(s.Id, life, action).ConfigureAwait(false);
    }

    async Task<Ticket> PlaceAsync(Session session, Life life, CancellationToken until, bool noWait = false)
    {
        var place = session.Place;
        var key = life.Given?.Cast.Provider ?? session.Selected?.Cast.Provider;
        if (key is null) lock (gate) key = table.Assignments.GetValueOrDefault(session.Id)?.Provider;
        key ??= session.LastWork?.Provider ?? session.Asked?.Provider ?? session.Role;
        var before = life.Place;
        if (before?.Ask.Key == key) return before;
        var ask = new Demand(Demand.SessionKind, key, place.Repository ?? place.Workspace ?? "", session.Id, NoWait: noWait);
        var by = writes.Deadline;
        life.Place = await writes.RetryAsync(() => AdmissionService.AskAsync(handle, ask, by, until), until, by).ConfigureAwait(false);
        // It goes on with another provider. The place is the session's, so nobody else gets it in between.
        before?.GiveWayTo(life.Place);
        return life.Place;
    }

    async Task LookedAsync(Ticket place, TimeSpan within, Life life)
    {
        try { await place.FirstLook.WaitAsync(within, clock, life.Token).ConfigureAwait(false); }
        catch (TimeoutException) { }
    }

    async Task CarryAsync(string id, Life life, Do action)
    {
        switch (action)
        {
            case Do.Prepare p:
                await PrepareAsync(id, life, p).ConfigureAwait(false);
                break;
            case Do.Admit:
                life.Token.ThrowIfCancellationRequested();
                // An attempt configuration refused is never prepared, so only the cast itself is left to judge.
                if (Fitness.Of(life.Given!.Cast, life.Provider.Card, life.Given.Own, Table()[id].ReadOnly) is { } unfit)
                    await StepAsync(id, life, new Input.Unserved(unfit)).ConfigureAwait(false);
                else
                {
                    var place = await PlaceAsync(Table()[id], life, life.Token).ConfigureAwait(false);
                    // Where nobody could look within a beat it waits in the queue as for any room. The same ticket wakes it, and its words are read meanwhile.
                    await LookedAsync(place, Scheduler.Beat, life).ConfigureAwait(false);
                    await StepAsync(id, life, life.Admission()).ConfigureAwait(false);
                }
                break;
            case Do.Open opening:
                await OpenRunAsync(id, life, opening).ConfigureAwait(false);
                break;
            case Do.Reserve reserve:
                var attempt = await PlaceAsync(Table()[id], life, life.Token, noWait: true).ConfigureAwait(false);
                await LookedAsync(attempt, writes.Lease, life).ConfigureAwait(false);
                var ready = attempt.Granted.IsCompletedSuccessfully;
                if (!ready) life.Leave();
                await StepAsync(id, life, reserve.Offer with { Reserved = ready }).ConfigureAwait(false);
                break;
            case Do.GiveBack or Do.Reply:
                life.EndWork();
                if (action is Do.GiveBack { Pause: true }) life.PausePull(policy.Backoff, clock);
                break;
            case Do.Notify:
                life.ResumePull();
                break;
            case Do.Turn when Machine.BeforeTurn(life.Take) is { } lost:
                await StepAsync(id, life, lost).ConfigureAwait(false);
                break;
            case Do.Turn t:
                var input = await WithFilesAsync(id, life, t.Input, life.Token).ConfigureAwait(false);
                input = life.Current!.Machine.ForSite(input);
                life.Current.Call((run, ct) => run.Turn(t.Number, input, ct));
                break;
            case Do.Say say:
                var said = await WithFilesAsync(id, life, say.Message with { Text = Window.Text(say.Message) }, life.Token).ConfigureAwait(false);
                said = life.Current!.Machine.ForSite(said);
                life.Current.Bound(new Life.OfferDue(say.Message.N), policy.Ending, clock);
                life.Current.Call((run, ct) => run.Say(say.Running, said, ct));
                break;
            case Do.Interrupt i:
                life.Current!.Bound(new Life.Due(i.Running), policy.Ending, clock);
                life.Current.Call((run, ct) => run.Interrupt(i.Running, ct));
                break;
            case Do.Adjust adjust:
                await AdjustAsync(id, life, adjust.Move).ConfigureAwait(false);
                break;
            case Do.Ask { Later: true } q:
                _ = life.AwaitAsync(life.Agent!, Task.FromResult<Input>(new Input.Unread(q.Question)));
                break;
            case Do.Ask q:
                var asker = Table()[id];
                if (asker.Questions.GetValueOrDefault(q.Question)?.Session is not { } to) _ = life.AwaitAsync(life.Agent!, RouteAsync(asker, q.Question, Task.CompletedTask, life.Token));
                // One session reads several questions in the order they were asked, also where all of them are sent again.
                else life.Asking[to] = life.AwaitAsync(life.Agent!, RouteAsync(asker, q.Question, life.Asking.GetValueOrDefault(to, Task.CompletedTask), life.Token));
                break;
            case Do.Decide d:
                life.Current?.Call((run, ct) => run.Decide(d.Act, d.Allow, d.Why, ct));
                break;
            case Do.Result r:
                // What a tool made lies in the folder before the agent reads where.
                var result = r.Files is null ? r.Text
                    : (await WithFilesAsync(id, life, new(0, Entry.ActResult, r.Text) { Files = r.Files }, life.Token).ConfigureAwait(false)).Text;
                life.Current?.Call((run, ct) => run.Result(r.Act, r.End, result, ct));
                break;
            case Do.Close close:
                _ = life.Current!.Close(policy, clock, close);
                break;
            case Do.Backoff b:
                life.After(new Input.Retry(b.Attempt, b.Run, b.Outage?.Turn), Task.Delay(b.Outage?.Pause ?? policy.Backoff, clock, life.Token));
                break;
            case Do.Leave or Do.Release:
                life.Leave();
                if (action is Do.Leave || life.Agent is not { } releasing) break;
                if (life.Direct.HasLeases && Table()[id].Listening) break;
                if (life.Reading is { } reading && (action is Do.Release { Drain: true } || reading.IsCompletedSuccessfully)
                    && !life.Token.IsCancellationRequested
                    && await reading.WaitAsync(policy.Ending, clock).ConfigureAwait(false) is { } last)
                    await StepAsync(id, life, last).ConfigureAwait(false);
                life.Release();
                await releasing.DisposeAsync().ConfigureAwait(false);
                if (!Table()[id].Borrows) await Configured(ConfigurationService.Release, id, life.Prepared).ConfigureAwait(false);
                else await writes.RetryAsync(() => ConfigurationService.EndConsumerAsync(handle, releasing.Consumer, id, "released"), life.Token).ConfigureAwait(false);
                break;
        }
    }
}
