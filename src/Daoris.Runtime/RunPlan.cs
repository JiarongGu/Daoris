using Daoris.Configuration;
using Daoris.Hal.Protocol;

namespace Daoris.Runtime;

/// <summary>What to open before any driver call. Ready supplies the new mark for the opening fact.</summary>
public abstract record RunPlan
{
    public sealed record Failure(string Why) : RunPlan;

    public sealed record Seed(Window Window, SessionFact.RunOpened Opened, RunStart Start) : RunPlan
    {
        internal Seed Refused() => Send(Window, Opened with { How = Opening.Refused }, Start);
    }

    internal static string? Unavailable(Given given, Card? card) => given.Refusal is { } why ? why
        : given.Cast.Provider is not { } provider ? "no provider is cast for it"
        : card is null ? $"no driver serves the provider {provider}"
        : !card.Supports(given.Harness)
            ? $"it is restricted, and the driver of {provider} cannot switch its provider's own tools off" : null;

    internal static string? Excess(Window window, Entry? next, int? limit, Report.Fill? live = null)
    {
        if (limit is null) return null;
        var (fill, input) = window.Cost(next, live);
        return fill > limit ? $"the window needs {fill} tokens, past the limit of {limit}"
            : fill > limit - input ? $"the window with its next input is past the limit of {limit} tokens" : null;
    }

    internal static Entry Prompt(int number) => new(number, Entry.Summarise,
        "Summarise this part of the session briefly for the next turn. Keep goals, decisions, evidence, references and unfinished work. Return only the summary.");

    internal static (Cast Cast, int? Limit)? Resolve(Session session, Card card, Cast cast, int reserve)
    {
        if (card.Resolve(cast.Model) is not { } model) return null;
        cast = cast with { Model = model.Name };
        return (cast, session.LimitFor(cast, reserve, card));
    }

    public static RunPlan Decide(Session session, Card card, Given given, int reserve, Do.Open? request = null)
    {
        if (Resolve(session, card, given.Cast, reserve) is not { } resolved)
            return new Failure($"no window for model {given.Cast.Model} on {given.Cast.Provider}");
        var (cast, limit) = resolved;
        var summary = request?.Summary;
        var input = session.NextInput;
        Window window;
        if (summary is null) window = session.Assemble(card.Seeding);
        else
        {
            input = Prompt(session.NextNumber);
            window = Window.Assemble(session.Entries, request!.Source.SelectMany(s => s.Numbers()), card.Seeding);
            if (limit is { } known) window = window.Fitting(known - Window.Native(input).Size, card.Seeding);
        }
        if (Excess(window, input, limit) is { } why) return new Failure(why);

        var opened = new SessionFact.RunOpened(session.Id, session.Run + 1, cast, null, Opening.Cold, card.Seeding, window.Spans, limit, window.Fill)
            { Summary = summary, Next = summary is null ? input?.N : null, Pinned = given.Pinned, AccountId = given.AccountId };
        var doors = RunDoor.Offered(given);
        var harness = given.Harness;
        if (session.ReadOnly)
        {
            if (!card.ReadOnly && !card.Restrictable) return new Failure("The driver cannot run read-only.");
            if (!card.ReadOnly) harness = Harness.Restricted;
            // Only Work can start a leased reader. Intersect its list with the
            // role's offered doors. Proof readers need only the hand-back.
            doors = doors.RemoveRange(doors.Keys.Where(name => name != Session.HandBack && !session.ReaderDoors.Contains(name)
                && !session.ReaderMay.Contains(name)));
            if (summary is null && !doors.ContainsKey(Session.HandBack)) return new Failure("A reading needs hand_back.");
            if (summary is null && session.ReaderDoors.Any(name => !doors.ContainsKey(name)))
                return new Failure("The role lacks a required reading door.");
        }
        var start = new RunStart(session.Id, opened.Run, cast, harness, doors, [], null, null, session.Folder, given.Env)
            { ReadOnly = session.ReadOnly };
        if (summary is null && card.Resumes && session.Resume is { Mark: { } mark } last && last.Cast == cast && last.AccountId == given.AccountId
            && window.PrefixLength(session.Covered) is { } skip)
            return Send(window, opened with { How = Opening.Warm }, start, skip, mark);
        return Send(window, opened, start);
    }

    static Seed Send(Window window, SessionFact.RunOpened opened, RunStart start, int skip = 0, string? mark = null)
    {
        var plain = opened.Seeding == Seeding.Plain;
        return new(window, opened with { Sent = window.SpansAfter(skip) }, start with
        {
            Window = plain ? [] : [.. window.Entries.Skip(skip)],
            Plain = plain ? window.Plain(skip) : null,
            Mark = mark,
        });
    }
}

public sealed partial class RuntimeService
{
    (IDriver?, Card?) Provider(Cast cast) => cast.Provider is { } name ? drivers.GetValueOrDefault(name) : default;

    /// <summary>The same immutable card for preview, run planning and limit moves.</summary>
    Card? Describe(Cast cast) => Provider(cast).Item2;

    /// <summary>A session's maker: the family of the model it last ran (D35), as a reader's is reported, or none before it ran.</summary>
    string? MakerOf(string id) => Table().GetValueOrDefault(id) is { LastWork: { } work } s && Describe(work.Cast) is { } card
        && (s.WorkModel ?? work.Cast.Model ?? card.Resolve(null)?.Name) is { } model ? card.FamilyOf(model) : null;

    /// <summary>A reader's cast from the ready ones in cast order: the first on none of the avoided makers; failing that, the one
    /// whose maker comes latest in their order, the first among equals, as a fall-back. A maker not known (null) cannot be
    /// shown avoided, so a reading beside one is a fall-back too. Reads no further cast once one avoids them all.</summary>
    internal static async Task<(T Choice, bool Fallback)?> PickAsync<T>(IAsyncEnumerable<(T Choice, string Family)> ready,
        IReadOnlyList<string?> makers)
    {
        var known = makers.OfType<string>().Distinct().ToList();
        (T Choice, int Rank)? best = null;
        await foreach (var (choice, family) in ready.ConfigureAwait(false))
        {
            var rank = known.IndexOf(family);
            if (rank < 0) return (choice, makers.Contains(null));
            if (best is null || rank > best.Value.Rank) best = (choice, rank);
        }
        return best is { } chosen ? (chosen.Choice, true) : null;
    }

    // A reading can use the role's next cast before a limit. Resolve each through
    // configuration under the same assignment lock as an ordinary automatic start.
    async Task<(Given? Given, bool Fallback, string? Why)> ReaderAsync(Session session, CancellationToken ct)
    {
        var (profile, why) = await ExplainAsync(session, session.Asked, null, ct).ConfigureAwait(false);
        if (profile is null) return (null, false, why ?? "No reader profile.");
        if (!profile.OfferedDoors().Any(d => d.Key == Session.HandBack))
            return (null, false, "A reading needs hand_back.");
        var accounts = AccountsAt(session);
        var now = clock.GetUtcNow();
        var primary = profile.Pinned ? profile.Cast : profile.Cast with { Account = null };
        var picked = await PickAsync(Ready(), [.. session.Avoid.Select(MakerOf)]).ConfigureAwait(false);
        return picked is { } p ? (p.Choice, p.Fallback, null) : (null, false, "No read-only cast is ready for " + session.Role);

        async IAsyncEnumerable<(Given, string)> Ready()
        {
            foreach (var cast in profile.Next.Select(c => Casting.Bind(primary, c)).OfType<Cast>().Prepend(primary))
            {
                if (Describe(cast) is not { } card || !(card.ReadOnly || card.Restrictable)
                    || card.Resolve(cast.Model) is not { } model) continue;
                var spent = accounts.Where(a => a.Key.Provider == cast.Provider && a.Value.Limit?.Next > now)
                    .Select(a => a.Key.Account).ToArray();
                var (choice, _) = await ExplainAsync(session, cast, spent.OfType<string>(), ct).ConfigureAwait(false);
                if (choice is null || spent.Contains(choice.Cast.Account) || RunPlan.Unavailable(choice, card) is not null ||
                    CheckLaunch(choice) is not { MissingVariables.Length: 0 }) continue;
                yield return (choice, card.FamilyOf(model.Name));
            }
        }
    }

    LaunchCheck? CheckLaunch(Given given)
    {
        if (Describe(given.Cast) is not { } card) return null;
        bool Missing(string name) => string.IsNullOrWhiteSpace(ProgramEnvironment.Binding(given.Env, name, variables)?.Value);
        return new(card.Supports(given.Harness), card.Resolve(given.Cast.Model) is not null,
            [.. card.LaunchVariables.Where(Missing)]);
    }

    async Task OpenRunAsync(string id, Life life, Do.Open opening)
    {
        var session = Table()[id];
        var given = life.Given!;
        if (opening.Summary is not null)
        {
            if (life.Summary is { } cached) given = cached;
            else
            {
                var (summary, stopped) = await life.PrepareAsync(opening, ct => given.ForSummaryAsync(policy.CompactionCast, ExplainCast(session, ct))).ConfigureAwait(false);
                if (stopped) return;
                given = summary with { Doors = summary.Doors.Clear() };
                if (given.Refusal is null) life.Summary = given;
            }
        }
        var (driver, card) = opening.Summary is null ? life.Provider : Provider(given.Cast);
        var plan = RunPlan.Unavailable(given, card) is { } error ? new RunPlan.Failure(error)
            : RunPlan.Decide(session, card!, HandOffs.Offering(session, given, Describe), policy.Reserve, opening);
        if (plan is RunPlan.Seed { Opened: { Summary: not null, Cast: var cast } }
            && Accounts.GetValueOrDefault(AccountScope.Of(cast.Provider!, cast.Account, given.AccountId))?.Limit is { Last.Summary: true } reset
            && reset.Next > clock.GetUtcNow())
            plan = new RunPlan.Failure("the summary account is limited");
        if (plan is RunPlan.Failure failure)
        {
            await StepAsync(id, life, opening.Summary is { } pressure
                ? new Input.NoSummary(pressure, given.Cast, failure.Why) : new Input.Failed(failure.Why)).ConfigureAwait(false);
            return;
        }
        StartRun(life, (RunPlan.Seed)plan, driver!, card!);
    }

    void StartRun(Life life, RunPlan.Seed seed, IDriver driver, Card card)
    {
        var place = life.Place;
        life.Open(seed, driver, card,
            send => new RunMachine(life.Agent!, exits, life.Token, writes, send, name => EndLaunchAsync(name, life.Token, place: place), table.Writers.KeyComparer, canonicalFolder, place));
        if (seed.Opened.Summary is not null)
            life.Current!.Bound(new Life.SummaryDue(), policy.SummaryTimeout, clock);
    }
}
