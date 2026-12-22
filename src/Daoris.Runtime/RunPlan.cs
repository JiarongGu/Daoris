using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Runtime.Protocol;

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

    /// <summary>Why the driver cannot carry the session as it must run, none where it can: a reading needs a driver that keeps it read-only.</summary>
    internal static string? Unfit(Session session, Card card) =>
        session.ReadOnly && !card.ReadOnly && !card.Restrictable ? "cannot run read-only" : null;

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
            if (Unfit(session, card) is { } unfit) return new Failure($"The driver {unfit}.");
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

    /// <summary>The makers a reading avoids, in order, each the family of the model its session last ran; none for one not known.</summary>
    IReadOnlyList<string?> Avoided(Session session) => [.. session.Avoid.Select(MakerOf)];

    /// <summary>Whether a reading on a maker is a fall-back: the maker is one it avoids, or it reads beside a session whose maker is not
    /// known, since that one cannot be shown avoided. Every attempt of a reading is judged by the cast it actually prepared.</summary>
    internal static bool FallsBack(IReadOnlyList<string?> avoided, string? family) =>
        avoided.Contains(null) || family is not null && avoided.Contains(family);

    /// <summary>A reader's cast from the ready ones in cast order: the first on none of the avoided makers; failing that, the one
    /// whose maker comes latest in their order, the first among equals. Reads no further cast once one avoids them all.</summary>
    internal static async Task<(T Choice, string Family)?> PickAsync<T>(IAsyncEnumerable<(T Choice, string Family)> ready,
        IReadOnlyList<string?> makers)
    {
        var known = makers.OfType<string>().Distinct().ToList();
        (T Choice, string Family, int Rank)? best = null;
        await foreach (var (choice, family) in ready.ConfigureAwait(false))
        {
            var rank = known.IndexOf(family);
            if (rank < 0) return (choice, family);
            if (best is null || rank > best.Value.Rank) best = (choice, family, rank);
        }
        return best is { } chosen ? (chosen.Choice, chosen.Family) : null;
    }

    // A reading can use the role's next cast before a limit. Resolve each through
    // configuration under the same assignment lock as an ordinary automatic start.
    async Task<(Given? Given, string? Why)> ReaderAsync(Session session, CancellationToken ct)
    {
        var (profile, why) = await ExplainAsync(session, session.Asked, null, ct).ConfigureAwait(false);
        if (profile is null) return (null, why ?? "No reader profile.");
        if (!profile.OfferedDoors().Any(d => d.Key == Session.HandBack))
            return (null, "A reading needs hand_back.");
        var accounts = AccountsAt(session);
        var now = clock.GetUtcNow();
        var primary = profile.Pinned ? profile.Cast : profile.Cast with { Account = null };
        var picked = await PickAsync(Ready(), Avoided(session)).ConfigureAwait(false);
        return picked is { } p ? (p.Choice, null) : (null, "No read-only cast is ready for " + session.Role);

        async IAsyncEnumerable<(Given, string)> Ready()
        {
            foreach (var cast in profile.Cast.Following(profile.Next, profile.Pinned).Prepend(primary))
            {
                if (Describe(cast) is not { } card || RunPlan.Unfit(session, card) is not null || card.Maker(cast.Model) is not { } maker) continue;
                var spent = accounts.Where(a => a.Key.Provider == cast.Provider && a.Value.Limit?.Next > now)
                    .Select(a => a.Key.Account).ToArray();
                var (choice, _) = await ExplainAsync(session, cast, spent.OfType<string>(), ct).ConfigureAwait(false);
                if (choice is null || spent.Contains(choice.Cast.Account) || RunPlan.Unavailable(choice, card) is not null ||
                    CheckLaunch(choice) is not { MissingVariables.Length: 0 }) continue;
                yield return (choice, maker);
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
                var (summary, stopped) = await life.PrepareAsync(opening, ct =>
                    ForRunAsync(given, given.Compaction?.Cast ?? policy.CompactionCast, cast => ExplainAsync(session, cast, null, ct))).ConfigureAwait(false);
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
