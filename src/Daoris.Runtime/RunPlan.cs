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

    /// <summary><paramref name="account"/> is what is known of the models on the account the attempt was given.</summary>
    public static RunPlan Decide(Session session, Card? driver, Given given, int reserve, Do.Open? request = null, AccountModels? account = null)
    {
        if (Fitness.Unavailable(given, driver, session.ReadOnly) is { } unfit) return new Failure(unfit);
        var card = driver!;
        var size = session.Readings.SizeFor(given.Cast, card, reserve, account);
        var (cast, limit) = (size.Cast, size.Limit);
        var summary = request?.Summary;
        var input = session.NextInput;
        Window window;
        if (summary is null)
        {
            var reader = given.Doors.GetValueOrDefault(Sources.Door) is { Cell: Cell.Allow, Is: not DoorIs.Own } ? Sources.Door : null;
            window = Window.Assemble(session.Entries, session.Delivered, card.Seeding, reader);
        }
        else
        {
            input = SummaryPlan.Request(session.NextNumber);
            window = SummaryPlan.Reads(session.Entries, request!.Source, input, card.Seeding, limit);
        }
        if (window.Excess(input, limit) is { } why) return new Failure(why);

        var opened = new SessionFact.RunOpened(session.Id, session.Run + 1, cast, null, Opening.Cold, card.Seeding, window.Spans, limit, window.Fill)
            { Whole = size.Whole, Summary = summary, Next = summary is null ? input?.N : null, Pinned = given.Pinned, AccountId = given.AccountId, Site = given.Site };
        var doors = RunDoor.Offered(given);
        if (session.ReadOnly)
        {
            // Only Work can start a leased reader. Intersect its list with the
            // role's offered doors. Proof readers need only the hand-back, and the way back to what they were given the beginning of.
            doors = doors.RemoveRange(doors.Keys.Where(name => name is not (Session.HandBack or Sources.Door) && !session.ReaderDoors.Contains(name)
                && !session.ReaderMay.Contains(name)));
            if (summary is null && !doors.ContainsKey(Session.HandBack)) return new Failure("A reading needs hand_back.");
            if (summary is null && session.ReaderDoors.Any(name => !doors.ContainsKey(name)))
                return new Failure("The role lacks a required reading door.");
        }
        var start = new RunStart(session.Id, opened.Run, cast, given.Own, doors, [], null, null, session.Folder, given.Env)
            { ReadOnly = session.ReadOnly, Setup = summary is not null ? Setup.None : session.ReadOnly ? given.ReaderSetup : given.Setup };
        if (summary is null && GoesOn(session, card, cast, given, window) is var (mark, skip))
            return Send(window, opened with { How = Opening.Warm }, start, skip, mark);
        return Send(window, opened, start);
    }

    /// <summary>The mark the maker's program can go on from and how much of the window it has by then, none where it has to read all of it.</summary>
    internal static (string Mark, int Has)? GoesOn(Session session, Card card, Cast cast, Given given, Window window) =>
        card.Resumes && session.Resume is { Mark: { } mark } last && last.Cast == cast && last.AccountId == given.AccountId && last.Site == given.Site
            && window.PrefixLength(session.Covered) is { } has ? (mark, has) : null;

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

    /// <summary>What is known of the models on the account a cast runs on where the session works (<see cref="ProviderAccounts.Models"/>). None in a host
    /// that keeps no accounts.</summary>
    Func<Cast, string?, AccountModels?> ModelsAt(Session session) => (cast, id) => logins?.Models(session.Place, session.Role, cast, id);

    /// <summary>Every maker a session worked on, the latest first: the family of the model that really ran (D35), as a reader's is reported, none for one
    /// not known. A session keeps its conversation as a limit or the person moves it to another maker, so each of them wrote what it
    /// handed back.</summary>
    IEnumerable<string?> MakersOf(string id) => Table().GetValueOrDefault(id) is not { LastWork: not null } s ? [null]
        : s.Workers.Reverse().Distinct().Select(cast => Describe(cast) is { } card && (s.Readings.RanAs(cast) ?? card.Resolve(null)?.Name) is { } model
            ? card.FamilyOf(model) : null);

    /// <summary>The makers a reading avoids, in the order of the sessions it avoids.</summary>
    IReadOnlyList<string?> Avoided(Session session) => [.. session.Avoid.SelectMany(MakersOf)];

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
        var passed = new List<string>();
        var picked = await PickAsync(Ready(), Avoided(session)).ConfigureAwait(false);
        return picked is { } p ? (p.Choice, null) : (null, $"No read-only cast is ready for {session.Role}: {string.Join("; ", passed)}");

        async IAsyncEnumerable<(Given, string)> Ready()
        {
            foreach (var cast in profile.Cast.Following(profile.Next, profile.Pinned).Prepend(primary))
            {
                var card = Describe(cast);
                if (Fitness.Of(cast, card, profile.Own, readOnly: true) is { } unfit) { passed.Add(Fitness.Said(unfit)); continue; }
                var spent = accounts.Where(a => a.Key.Provider == cast.Provider && a.Value.Limit?.Next > now)
                    .Select(a => a.Key.Account).ToArray();
                var (choice, error) = await ExplainAsync(session, cast, spent.OfType<string>(), ct).ConfigureAwait(false);
                var why = choice is null ? error ?? "configuration gave no answer" : spent.Contains(choice.Cast.Account) ? "its account is at a limit"
                    : CheckLaunch(choice, readOnly: true) switch
                    {
                        { Refusal: { } refusal } => refusal,
                        { MissingVariables: { Length: > 0 } missing } => $"its launch lacks {string.Join(", ", missing)}",
                        _ => null,
                    };
                if (why is null) yield return (choice!, card!.Maker(cast.Model)!);
                else passed.Add($"{Fitness.Name(cast)} is not ready: {why}");
            }
        }
    }

    LaunchCheck CheckLaunch(Given given, bool readOnly = false)
    {
        var card = Describe(given.Cast);
        // A site gives every program there its own search path.
        bool Missing(string name) => !(given.Site is not null && name == "PATH") && string.IsNullOrWhiteSpace(ProgramEnvironment.Binding(given.Env, name, variables)?.Value);
        return new(given.Cast, Fitness.Of(given.Cast, card, given.Own, readOnly), given.Refusal, [.. (card?.LaunchVariables ?? []).Where(Missing)]);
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
        var plan = RunPlan.Decide(session, card, Sources.Offering(session, HandOffs.Offering(session, given, Describe)), policy.Reserve, opening,
            ModelsAt(session)(given.Cast, given.AccountId));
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
            send => new RunMachine(life.Agent!, exits, life.Token, writes, send, (name, grace) => EndLaunchAsync(name, life.Token, place: place, grace: grace),
                table.Writers.KeyComparer, canonicalFolder, place,
                seed.Opened.Site is { } site ? ct => sites.ReadAsync(site, false, ct) : null, forFolder));
        if (seed.Opened.Summary is not null)
            life.Current!.Bound(new Life.SummaryDue(), policy.SummaryTimeout, clock);
    }
}
