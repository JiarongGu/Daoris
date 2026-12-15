using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    async Task PrepareAsync(string id, Life life, Do.Prepare p)
    {
        var session = Table()[id];
        (Given? Given, Handle? Agent, string? Why, long? Prepare) opened;
        if (session.Parent is { } parent && life.Agent is null)
        {
            var (helper, stopped) = await life.PrepareAsync(p, ct => OpenHelperAsync(id, parent, p.Asked, ct),
                atLimit: session.Listening && session.Limits.Wait is not null).ConfigureAwait(false);
            if (stopped)
            {
                if (helper.Agent is { } late) await late.DisposeAsync().ConfigureAwait(false);
                if (helper.Given?.Consumer is { } consumer)
                    await writes.RetryAsync(() => ConfigurationService.EndConsumerAsync(handle, consumer, id, "the open was stopped"), life.Token).ConfigureAwait(false);
                life.Token.ThrowIfCancellationRequested();
                if (life.InHand?.Verb is not Verb.Resume) return;
                helper.Why = "the open was stopped";
            }
            opened = (helper.Given, helper.Agent, helper.Why, null);
        }
        else opened = await PrepareAttemptAsync(session, life, p, life.Agent).ConfigureAwait(false);
        if (opened.Why is { } why)
        {
            await StepAsync(id, life, new Input.Unprepared(why)).ConfigureAwait(false);
            return;
        }
        life.Prepared = p.Attempt;
        life.Summary = null;
        var agent = life.Agent = opened.Agent!;
        var given = life.Given = opened.Given!;
        foreach (var work in new[] { life.Work is null ? p.Work : null, life.PendingDirect }.OfType<WorkItem>())
        {
            var (receipt, stopped) = await life.PrepareAsync(p, ct => ResumeAsync(agent, id, work, ct)).ConfigureAwait(false);
            if (work == life.PendingDirect)
            {
                if (receipt is not null) life.SeedRead(receipt, stopped);
                else if (!stopped) life.PendingDirect = null;
            }
            else if (receipt is not null) life.Offer(receipt);
            if (stopped) return;
        }
        life.Provider = Provider(given.Cast);
        life.Budget = life.Provider.Card is { } card ? WindowBudget.For(card, given, policy) : null;
        life.Token.ThrowIfCancellationRequested();
        // The reply identifies a normal attempt. A helper takes only the new cast
        // and environment from it, so record the hashes after combining the settings.
        var attempt = new SessionFact.Opened(id, p.Attempt, p.Role, p.Place, p.Asked, agent.Consumer, !given.Queues.IsEmpty)
        {
            Re = opened.Prepare,
            HelperHashes = session.Parent is not null && opened.Prepare is not null ? new(given.ProfileHash, given.GivenHash) : null,
        };
        await StepAsync(id, life, new Input.Prepared(attempt)).ConfigureAwait(false);
    }

    async Task<(Given? Given, Handle? Agent, string? Why)> OpenHelperAsync(string id, Parent parent, Cast? asked, CancellationToken opening)
    {
        opening.ThrowIfCancellationRequested();
        var lookup = AttemptAsync(parent.Session);
        Life.Attempt? attempt;
        while (true)
        {
            try { attempt = await lookup.WaitAsync(leases.Runtime, clock, opening).ConfigureAwait(false); break; }
            catch (TimeoutException) { }
        }
        if (attempt is null || opening.IsCancellationRequested) return (null, null, "the parent has no consumer");
        var session = Table()[id];
        var given = attempt.Given;
        if (session.Selected is { } selected)
        {
            var (choice, error) = await ExplainAsync(session, selected.Cast, session.Limits.Moving?.Except, opening,
                automatic: selected is { Pinned: false, Cast.Account: not null }).ConfigureAwait(false);
            if (choice is null) return (null, null, error);
            given = given.WithCastFrom(choice);
        }
        else given = await given.ForRunAsync(asked, ExplainCast(session, opening)).ConfigureAwait(false);
        if (given.Refusal is { } why) return (null, null, why);
        var open = ConfigurationService.OpenConsumer(id, given.ConsumerAttrs("helper", id));
        var answer = await writes.RetryAsync(() => attempt.Agent.CallAsync(open, cancel: opening), opening).ConfigureAwait(false);
        if (answer.Made is not { } consumer) return (null, null, Machine.Why(answer));
        return (given with { Consumer = consumer, Queues = given.Queues.Clear() }, opening.IsCancellationRequested ? null : attach(consumer), null);
    }

    // A move reuses the consumer so a held take and the helper tree stay attached.
    async Task<(Given? Given, Handle? Agent, string? Why, long? Prepare)> PrepareAttemptAsync(Session session, Life life, Do.Prepare p, Handle? reuse)
    {
        var id = session.Id;
        var selected = session.Selected;
        var prepared = await Configured(ConfigurationService.Prepare, id, p.Attempt, p.Role, p.Place, life.Token, selected?.Cast ?? p.Asked,
            session.Limits.Moving?.Except ?? [], reuse?.Consumer, session.Parent is not null, selected is { Pinned: false, Cast.Account: not null }).ConfigureAwait(false);
        if (prepared.Reply?.Message is not { Kind: ConfigurationService.Prepared } reply)
        {
            if (prepared.Word == Kinds.Ended) life.Token.ThrowIfCancellationRequested();
            return (null, null, prepared.Reply?.Message.Text ?? Machine.Why(prepared), null);
        }
        var given = Given.FromBody(reply.Body);
        var agent = reuse ?? attach(given.Consumer!.Value);
        return (session.Parent is null ? given : life.Given!.WithCastFrom(given), agent, null, prepared.Seq);
    }

    async Task<Receipt?> ResumeAsync(Handle reader, string id, WorkItem work, CancellationToken ct = default)
    {
        var resume = new Message(Kinds.TakeResume, id) { Body = JsonSerializer.Serialize(work, SessionFact.Wire) };
        var answer = await writes.RetryAsync(() => reader.CallAsync(resume, cancel: ct), ct).ConfigureAwait(false);
        return answer.Resumed is { } read ? new(read, Renewing(reader, read)) : null;
    }

    async Task<(Given? Choice, string? Error)> ExplainAsync(Session s, Cast cast, IEnumerable<string>? except, CancellationToken ct, bool automatic = false)
    {
        var answer = await Configured(ConfigurationService.Explain, s.Id, s.Attempt, s.Role, s.Place, ct, cast, except, automatic: automatic).ConfigureAwait(false);
        if (answer.Reply?.Message is { Kind: ConfigurationService.Explained } reply) return (Given.FromBody(reply.Body), null);
        return (null, answer.Reply?.Message.Text ?? Machine.Why(answer));
    }

    Func<Cast, Task<Answer>> ExplainCast(Session session, CancellationToken stopped) =>
        cast => Configured(ConfigurationService.Explain, session.Id, session.Attempt, session.Role, session.Place, stopped, cast);

    /// <summary>Configuration's answer to a request about the session's attempt, a prepare naming its role and its place, withdrawn where it is stopped.</summary>
    Task<Answer> Configured(string kind, string id, int attempt, string? role = null, Place? place = null, CancellationToken stopped = default, Cast? cast = null,
        IEnumerable<string>? except = null, long? reuse = null, bool helper = false, bool automatic = false)
    {
        var attrs = Attrs.None.With("session", id).With("attempt", attempt);
        foreach (var (name, value) in (ReadOnlySpan<(string, string?)>)[("role", role), ("workspace", place?.Workspace), ("repository", place?.Repository),
            ("room", place?.Room), ("provider", cast?.Provider), ("model", cast?.Model), ("effort", cast?.Effort), ("account", cast?.Account)])
            if (value is not null) attrs = attrs.With(name, value);
        if (except is not null) attrs = attrs.With("except", Value.List(except));
        if (automatic) attrs = attrs.With("selection", "automatic");
        if (reuse is { } consumer) attrs = attrs.With("reuse", consumer).With("kind", helper ? "helper" : "agent");
        return writes.RetryAsync(() => handle.CallAsync(new Message(kind, id)
        {
            Request = true, Deadline = writes.Deadline, Attrs = attrs,
        }, cancel: stopped), stopped);
    }
}
