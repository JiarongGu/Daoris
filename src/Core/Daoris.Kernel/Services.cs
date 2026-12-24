using System.Collections.Immutable;

namespace Daoris.Kernel;

/// <summary>A module's declaration for the opener to compile into a charter (<see cref="Charter.Of"/>): its name, what it alone publishes, the requests it
/// answers, and the notices it alone sends about one consumer.</summary>
public sealed record Service(string Name, ImmutableArray<string> Publications, ImmutableArray<string> Served, ImmutableArray<string> Direct)
{
    /// <summary>The attribute that holds a service's name on its consumer, for rules to read.</summary>
    public const string Attr = "service";

    IEnumerable<string> Declared => Publications.Concat(Served).Concat(Direct);

    /// <summary>These services and this one, attached after them. A declared kind is its declarer's alone, so a second claim to one
    /// would silence its owner: refuse it, and the kernel's own words, and a name already in use.</summary>
    public ImmutableArray<Service> After(IReadOnlyCollection<Service> standing)
    {
        if (standing.Any(s => s.Name == Name)) throw new ArgumentException($"There is already a service named {Name}.");
        foreach (var kind in Declared)
        {
            var owner = Glob.Overlap("kernel.*", kind) || Glob.Overlap(Kinds.Ask, kind) ? "the kernel"
                : standing.FirstOrDefault(s => s.Declared.Any(known => Glob.Overlap(known, kind)))?.Name;
            if (owner is not null) throw new ArgumentException($"The service {Name} declares {kind}, which belongs to {owner}.");
        }
        return [.. standing, this];
    }

    /// <summary>One of these tests holds for every consumer but the charter's service of this name, so a rule for each of them reaches everyone else.
    /// <paramref name="who"/> is where the gate reads the consumer: `consumer`, or the prefix of attributes that carry another's.</summary>
    public static ImmutableArray<Test> Not(string name, string who = "consumer") => [
        new($"{who}.charter", Op.Ne, Value.Of("true")),
        new($"{who}.{Attr}", Op.Missing),
        new($"{who}.{Attr}", Op.Ne, Value.Of(name)),
    ];
}

public sealed partial record Charter
{
    /// <summary>The charter of these services, one member for each in this order. A service holds every act, except what another one publishes or sends directly.
    /// Whoever sends something may withdraw it, even while it is being stopped. The opener's own rules come after these.</summary>
    public static Charter Of(IReadOnlyCollection<Service> services, params IEnumerable<Condition> rules) =>
        new([.. services.Select(s => Attrs.None.With(Service.Attr, s.Name))], [
            .. services.Select(s => new Condition(0, Effect.Allow, new Match("*",
                [new("consumer.charter", Op.Eq, Value.Of("true")), new($"consumer.{Service.Attr}", Op.Eq, Value.Of(s.Name))]))),
            .. from service in services
               from kind in service.Publications.Concat(service.Direct)
               from test in Service.Not(service.Name)
               select new Condition(0, Effect.Deny, new(kind, [test])),
            new(0, Effect.Allow, new(Kinds.Withdraw, [])),
            .. rules,
        ]);
}
