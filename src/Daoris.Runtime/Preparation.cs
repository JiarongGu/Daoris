using System.Text.Json;
using Daoris.Configuration;
using Daoris.Kernel;

namespace Daoris.Runtime;

public sealed partial class RuntimeService
{
    async Task PrepareAsync(string id, Life life, Do.Prepare p)
    {
        var session = Table()[id];
        var reuse = session.Limits.Moving is null ? null : life.Agent;
        var attempt = session.Parent is { } parent && reuse is null
            ? await PrepareHelperAsync(id, life, parent, p.Asked).ConfigureAwait(false)
            : await PrepareAttemptAsync(session, life, p, reuse).ConfigureAwait(false);
        if (attempt is null) return;

        var (agent, given) = attempt;
        life.Prepared = p.Attempt;
        life.Summary = null;
        if (reuse is null)
        {
            life.Agent = agent;
            if (p.Work is { } work) await ResumeWorkAsync(id, life, agent, work).ConfigureAwait(false);
        }
        life.Given = given;
        life.Provider = Provider(given.Cast);
        life.Budget = life.Provider.Card is { } card ? WindowBudget.For(card, given, policy) : null;
        life.Token.ThrowIfCancellationRequested();
        await StepAsync(id, life, new Input.Prepared(new SessionFact.Opened(id, p.Attempt, p.Role, p.Place, p.Asked, agent.Consumer, !given.Queues.IsEmpty)))
            .ConfigureAwait(false);
    }

    async Task<Life.Attempt?> PrepareHelperAsync(string id, Life life, Parent parent, Cast? asked)
    {
        var (opened, stopped) = await life.PrepareAsync(ct => OpenHelperAsync(id, parent, asked, ct)).ConfigureAwait(false);
        if (stopped)
        {
            if (opened.Agent is { } late) await late.DisposeAsync().ConfigureAwait(false);
            if (opened.Given?.Consumer is { } consumer)
                await writes.RetryAsync(() => ConfigurationService.EndConsumerAsync(handle, consumer, id, "the open was stopped"), life.Token).ConfigureAwait(false);
            life.Token.ThrowIfCancellationRequested();
            if (life.InHand?.Verb is Verb.Resume) await StepAsync(id, life, new Input.Unprepared("the open was stopped")).ConfigureAwait(false);
            return null;
        }
        if (opened.Why is { } why)
        {
            await StepAsync(id, life, new Input.Unprepared(why)).ConfigureAwait(false);
            return null;
        }
        return new(opened.Agent!, opened.Given!);
    }

    async Task<(Given? Given, Handle? Agent, string? Why)> OpenHelperAsync(string id, Parent parent, Cast? asked, CancellationToken opening)
    {
        Life.Attempt? attempt = null;
        if (!opening.IsCancellationRequested && living.TryGetValue(parent.Session, out var owner))
        {
            var lookup = owner.AttemptAsync();
            while (!opening.IsCancellationRequested)
                try
                {
                    attempt = await lookup.WaitAsync(leases.Runtime, clock, opening).ConfigureAwait(false);
                    break;
                }
                catch (TimeoutException) { }
                catch (OperationCanceledException) when (opening.IsCancellationRequested) { break; }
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
    async Task<Life.Attempt?> PrepareAttemptAsync(Session session, Life life, Do.Prepare p, Handle? reuse)
    {
        var id = session.Id;
        var selected = session.Selected;
        var prepared = await Configured(ConfigurationService.Prepare, id, p.Attempt, p.Role, p.Place, life.Token, selected?.Cast ?? p.Asked,
            session.Limits.Moving?.Except ?? [], reuse?.Consumer, session.Parent is not null, selected is { Pinned: false, Cast.Account: not null }).ConfigureAwait(false);
        if (prepared.Reply?.Message is not { Kind: ConfigurationService.Prepared } reply)
        {
            if (prepared.Word == Kinds.Ended) life.Token.ThrowIfCancellationRequested();
            await StepAsync(id, life, new Input.Unprepared(prepared.Reply?.Message.Text ?? Machine.Why(prepared))).ConfigureAwait(false);
            return null;
        }
        var given = Given.FromBody(reply.Body);
        var agent = reuse ?? attach(given.Consumer!.Value);
        return new(agent, session.Parent is null ? given : life.Given!.WithCastFrom(given));
    }

    async Task ResumeWorkAsync(string id, Life life, Handle agent, WorkItem work)
    {
        var resume = ResumeTake(id, work);
        var (answer, _) = await life.PrepareAsync(ct => writes.RetryAsync(() => agent.CallAsync(resume, cancel: ct), ct)).ConfigureAwait(false);
        if (answer.Resumed is { } read) Offer(life, read);
    }

    static Message ResumeTake(string id, WorkItem work) => new(Kinds.TakeResume, id) { Body = JsonSerializer.Serialize(work, SessionFact.Wire) };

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
