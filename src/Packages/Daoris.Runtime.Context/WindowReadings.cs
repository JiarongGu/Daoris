using System.Collections.Immutable;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

/// <summary>Who told the size of a window: the maker of the agent at work, of that agent, or its maker's list of models for the account, or the driver's card,
/// which knows no account.</summary>
public enum WindowSource { Measured, Listed, Card }

/// <summary>How much fits the agent a cast names: its model's whole window, and what is left of it for the context once room is kept for the answer. Both are
/// none where nobody has told.</summary>
public sealed record WindowSize(Cast Cast, int? Whole, int Reserve)
{
    public int? Limit => Whole - Reserve;
    public WindowSource? Source { get; init; }
}

/// <summary>The account an agent runs on: the fingerprint its runs record, and the models its maker listed for whoever is signed in there, none where nobody has
/// read them. The same model can hold more on one plan than on another, so neither a list nor a measurement passes from one account to the next.</summary>
public sealed record AccountModels(string? Id, IReadOnlyList<Model>? Catalog = null)
{
    /// <summary>The fingerprint it has while nobody has read who is signed in, as after every start of the host. It names the home alone, so it
    /// contradicts no other.</summary>
    public string? Unread { get; init; }

    /// <summary>Whether what was told under this fingerprint can be of this account.</summary>
    public bool Is(string? id) => id is null || Id is null || id == Id || Unread is { } home && (id == home || Id == home);
}

/// <summary>What the makers told of their windows, over the agents of one conversation. A window's size belongs to its model on its account and holds from one
/// agent to the next. A count belongs to the agent that is reading: it ends when another opens, when the context gets shorter, and with a turn that brought
/// no new one. It outlives the program that gave it.</summary>
public sealed record WindowReadings
{
    readonly record struct Key(string? Provider, string? Account, string? Model);
    readonly record struct Told(int Window, string? Id, Report.Fill? Count, bool Fresh);

    // A measurement can come before the model it is of is confirmed, so each model keeps its own.
    ImmutableDictionary<Key, Told> Models { get; init; } = ImmutableDictionary<Key, Told>.Empty;
    // The model that really worked where one was asked for. A maker measures under that name, and the asked one is often a short word for it.
    ImmutableDictionary<Key, (string Model, string? Id)> Worked { get; init; } = ImmutableDictionary<Key, (string, string?)>.Empty;
    string? Id { get; init; }
    bool Aside { get; init; }

    /// <summary>The cast at work, as its last run was opened or adjusted.</summary>
    public Cast? Cast { get; private init; }
    /// <summary>The model and effort that really work, once the maker said so.</summary>
    public Tier? Ran { get; private init; }
    /// <summary>The model that really works. Until the maker said so it is the one asked for.</summary>
    public string? Model => Ran?.Model ?? Cast?.Model;

    /// <summary>The last count that still holds for the agent at work.</summary>
    public Report.Fill? Count => Model is { } model && Models.TryGetValue(At(model), out var told) ? told.Count : null;

    /// <summary>The count where this is the cast it was made for. Another agent's says nothing about what this one would hold.</summary>
    public Report.Fill? CountFor(Cast cast) => cast == Cast ? Count : null;

    /// <summary>What really works, where this is the cast it was told of.</summary>
    public Tier? RanFor(Cast cast) => cast == Cast ? Ran : null;

    /// <summary>The model that really worked where this cast did, also once another took over. Until its maker said so it is the one asked for.</summary>
    public string? RanAs(Cast cast) => cast == Cast && Ran is { } ran ? ran.Model
        : Worked.TryGetValue(new(cast.Provider, cast.Account, cast.Model), out var worked) ? worked.Model : cast.Model;

    /// <summary>A run opened to do the work, on the account of this fingerprint where it has one.</summary>
    public WindowReadings Open(Cast cast, string? account = null) =>
        Shortened() with { Cast = cast, Id = account, Ran = cast == Cast ? Ran : null, Aside = false };

    /// <summary>The agent at work goes on at another effort. What it holds is still counted. How deep it thinks now is told with its next turn.</summary>
    public WindowReadings Adjusted(Cast cast) => this with { Cast = cast, Ran = Ran is { } ran ? ran with { Effort = null } : null };

    /// <summary>A run opened beside the work, to write a summary. It fills a window of its own, so nothing it tells is about this one.</summary>
    public WindowReadings OpenAside() => Shortened() with { Aside = true };

    public WindowReadings Begin() => Each(told => told with { Fresh = false });

    public WindowReadings End() => Each(told => told.Fresh ? told : told with { Count = null });

    /// <summary>The context got shorter, by the maker or by Daoris. What was counted before is no longer in there.</summary>
    public WindowReadings Shortened() => Each(told => told with { Count = null });

    /// <summary>What a run reports, as its driver tells it. Reports about anything else change nothing.</summary>
    public WindowReadings Take(Report report) => report switch
    {
        Report.ProviderCompacted => Shortened(),
        Report.TurnEnded => End(),
        _ when Aside => this,
        Report.Fill fill => this with { Models = Models.SetItem(At(fill.Model), new(fill.Window, Id, fill, true)) },
        Report.Ran { Model: { } model } ran => this with { Ran = new(model, ran.Effort), Worked = Worked.SetItem(At(Cast?.Model), (model, Id)) },
        _ => this,
    };

    /// <summary>How much fits a cast: what its maker measured for the model on this account, else what it listed for the account, else what the card says. The
    /// cast comes back with the model the card resolves it to. Without <paramref name="account"/> nothing is known of who is signed in, and an
    /// account goes by its name alone.</summary>
    public WindowSize SizeFor(Cast cast, Card? card, int reserve, AccountModels? account = null)
    {
        if (card?.Resolve(cast.Model) is { } offered) cast = cast with { Model = offered.Name };
        bool Holds(string? id) => account?.Is(id) != false;
        var model = Worked.TryGetValue(new(cast.Provider, cast.Account, cast.Model), out var worked) && Holds(worked.Id) ? worked.Model : cast.Model;
        WindowSize Size(int? whole, WindowSource source) => new(cast, whole, reserve) { Source = source };
        if (model is null) return new(cast, null, reserve);
        if (Models.TryGetValue(new(cast.Provider, cast.Account, model), out var told) && Holds(told.Id)) return Size(told.Window, WindowSource.Measured);
        if (account?.Catalog?.FirstOrDefault(m => m.Name == model)?.Window is { } listed) return Size(listed, WindowSource.Listed);
        return card?.Resolve(model)?.Window is { } usual ? Size(usual, WindowSource.Card) : new(cast, null, reserve);
    }

    Key At(string? model) => new(Cast?.Provider, Cast?.Account, model);

    WindowReadings Each(Func<Told, Told> change) => this with { Models = Models.ToImmutableDictionary(m => m.Key, m => change(m.Value)) };
}
