using Daoris.Extension;
using Daoris.Hal;
using Daoris.Plugins;
using Daoris.Runtime;
using Daoris.Views;

namespace Daoris.Host;

/// <summary>What one start is made of. This build's own extensions take their turns first, then the installed ones in the order of
/// their list, contract by contract. It is composed once, with the home held and its record still closed, so every service of
/// every opening stands on the same platform.</summary>
sealed record Composition(IPlatform Platform, IReadOnlyList<IDriver> Drivers, IReadOnlyList<IService> Services,
    IReadOnlyList<DisplaySource> Displays, IReadOnlyList<IPluginDriver> Formats)
{
    /// <summary>The contracts a start can be extended in, in the order they stand on one another. A further kind of extension is one
    /// more line here and the place that uses what it adds.</summary>
    internal static readonly IReadOnlyList<Contract> Contracts = [
        new Contract<IPlatform>("platform", system => system.Platform, (system, next) => system with { Platform = next },
            platform => [new(platform, null)]),
        new Contract<IReadOnlyList<IDriver>>("drivers", system => system.Drivers, (system, next) => system with { Drivers = next },
            drivers => [.. drivers.Select(d => new Named(d, d.Describe().Provider))]),
        new Contract<IReadOnlyList<IPluginDriver>>("formats", system => system.Formats, (system, next) => system with { Formats = next },
            formats => [.. formats.Select(d => new Named(d, d.Format))]),
        new Contract<IReadOnlyList<IService>>("services", system => system.Services, (system, next) => system with
            { Services = next, Wiring = next.Aggregate(Host.Wiring.Core, (all, service) => all.With(service.Member)) },
            services => [.. services.Select(s => new Named(s, s.Member.Name))]),
        new Contract<IReadOnlyList<DisplaySource>>("displays", system => system.Displays, (system, next) => system with { Displays = next },
            displays => [.. displays.Select(d => new Named(d, d.Id))]),
    ];

    /// <summary>The core's services and the extensions', as one charter.</summary>
    public Configuration.Services Wiring { get; private init; } = Host.Wiring.Core;

    /// <summary>The installed extensions and what became of each.</summary>
    public IReadOnlyList<ExtensionEntry> Extensions { get; private init; } = [];

    /// <summary>One part of the system and the name it goes by, the same name only once.</summary>
    internal sealed record Named(object Part, string? Name);

    internal abstract record Contract(string Name, Type Type)
    {
        /// <summary>Give one extension its turn. What it broke or repeated is refused before anything stands on it.</summary>
        internal abstract (Composition System, IEnumerable<ExtensionPart> Added) Extend(Composition system, IExtension extension, Start start);
    }

    sealed record Contract<T>(string Name, Func<Composition, T> Current, Func<Composition, T, Composition> Replace,
        Func<T, IReadOnlyList<Named>> Parts) : Contract(Name, typeof(T))
    {
        internal override (Composition, IEnumerable<ExtensionPart>) Extend(Composition system, IExtension extension, Start start)
        {
            if (extension is not IExtension<T> part) return (system, []);
            var before = Parts(Current(system));
            var next = part.Extend(Current(system), start) ?? throw new InvalidOperationException($"It returned nothing for {Name}.");
            var after = Parts(next);
            if (after.GroupBy(p => p.Name).FirstOrDefault(same => same.Count() > 1) is { } twice)
                throw new InvalidOperationException($"It would leave {twice.Count()} of the {Name} named {twice.Key}.");
            return (Replace(system, next), after.Where(p => before.All(b => b.Part != p.Part)).Select(p => new ExtensionPart(Name, p.Name)));
        }
    }

    /// <summary>How long an installed plugin has to load, and then for each turn it takes. Reading its files is not counted.</summary>
    internal static readonly TimeSpan Patience = TimeSpan.FromSeconds(30);

    // Off this thread: code that never returns costs the plugin its place, and not the person their window. What it still does is read by no one.
    static async Task<T> WithinAsync<T>(Func<T> code, TimeProvider clock, CancellationToken quit)
    {
        var turn = Task.Run(code, CancellationToken.None);
        try { return await turn.WaitAsync(Patience, clock, quit).ConfigureAwait(false); }
        catch (TimeoutException) when (!turn.IsCompleted) { throw new TimeoutException($"It did not finish in {Patience.TotalSeconds:0} seconds."); }
    }

    /// <summary>An extension that fails in any of its parts, or takes too long, is left out whole and named on the list. One that brings the platform ends the
    /// start instead: what the person chose for everything to stand on must not be swapped in silence for another.</summary>
    public static async Task<Composition> ComposeAsync(Home home, Extensions installed, IReadOnlyList<IExtension> build, TimeProvider clock,
        CancellationToken quit)
    {
        await installed.SweepAsync(quit).ConfigureAwait(false);
        var start = new Start(home.Path.Text, clock);
        var turns = new List<Turn> { new(null, build) };
        foreach (var entry in (await installed.ListAsync(quit).ConfigureAwait(false)).Where(e => e.Enabled))
            try
            {
                var parts = await installed.FindAsync(entry, quit).ConfigureAwait(false);
                turns.Add(new(entry, await WithinAsync(parts, clock, quit).ConfigureAwait(false)));
            }
            catch (Exception e) when (!quit.IsCancellationRequested) { turns.Add(new(entry, []) { Failure = e }); }
        if (turns.Find(t => t.Failure is not null && t.Entry!.Extends.Contains(Contracts[0].Name)) is { } gone) throw new ExtensionException(gone.Entry!.Name, gone.Failure!);

        var (system, begun) = (new Composition(home.Platform, [], [], [], []), new Composition[Contracts.Count]);
        for (var at = 0; at < Contracts.Count;)
        {
            begun[at] = system;
            (system, var since) = await ExtendAsync(at, system, turns, start, clock, quit).ConfigureAwait(false);
            // An extension is in the system whole or not at all. From the first contract this one changed, later turns may stand on it, and are taken again.
            if (since is { } from) (at, system) = (from, begun[from]);
            else at++;
        }
        return system with { Extensions = [.. turns.Where(t => t.Entry is not null).Select(t => new ExtensionEntry(t.Entry!.Name, t.Entry.Version,
            t.Entry.Content, t.Failure is null ? ExtensionState.Running : ExtensionState.Failed, t.Added, t.Failure?.Message))] };
    }

    // One contract's turns, of the extensions that have not failed; or, once one fails, the first contract it had changed already.
    static async Task<(Composition System, int? Since)> ExtendAsync(int at, Composition system, IReadOnlyList<Turn> turns, Start start, TimeProvider clock,
        CancellationToken quit)
    {
        var contract = Contracts[at];
        foreach (var turn in turns)
        {
            turn.Added.RemoveAll(part => part.Contract == contract.Name);
            if (turn.Since >= at) turn.Since = null;
        }
        foreach (var turn in turns)
        foreach (var part in turn.Parts.Where(_ => turn.Failure is null))
        {
            var stands = system;
            try
            {
                (system, var added) = turn.Entry is null ? contract.Extend(stands, part, start)
                    : await WithinAsync(() => contract.Extend(stands, part, start), clock, quit).ConfigureAwait(false);
                if (!ReferenceEquals(system, stands)) turn.Since ??= at;
                turn.Added.AddRange(added);
            }
            catch (Exception e) when (turn.Entry is { } entry && !quit.IsCancellationRequested)
            {
                if (at == 0 || turn.Parts.Any(p => p is IExtension<IPlatform>)) throw new ExtensionException(entry.Name, e);
                turn.Failure = e;
                turn.Added.Clear();
                if (turn.Since is { } since) return (system, since);
            }
        }
        return (system, null);
    }

    /// <summary>One extension's turn: this build's, with no entry, or an installed one's.</summary>
    sealed record Turn(InstalledExtension? Entry, IReadOnlyList<IExtension> Parts)
    {
        public List<ExtensionPart> Added { get; } = [];
        public int? Since { get; set; }
        public Exception? Failure { get; set; }
    }
}

/// <summary>This start stands on an extension that failed. The person mends it or takes it off the list, which loads nothing.</summary>
public sealed class ExtensionException(string extension, Exception cause)
    : InvalidOperationException($"{extension} could not start: {cause.Message}", cause)
{
    public string Extension => extension;
}
