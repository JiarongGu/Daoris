using System.Collections.Immutable;
using Daoris.Runtime.Protocol;

namespace Daoris.Configuration;

/// <summary>What a role lets its agents do with the provider's own tools, class by class, as the gate decides each now (note 80). A class with no rule
/// here is refused, so a restricted role is one where every class is.</summary>
public sealed record OwnRules(ImmutableSortedDictionary<ActClass, Cell> Cells)
{
    /// <summary>The classes a rule can speak of. An act on one of Daoris's doors is judged as its door.</summary>
    public static ImmutableArray<ActClass> Classes { get; } = [.. Enum.GetValues<ActClass>().Where(c => c != ActClass.Door)];

    public static OwnRules None { get; } = new(ImmutableSortedDictionary<ActClass, Cell>.Empty);
    public static OwnRules Free { get; } = None.With(Cell.Allow, [.. Classes]);

    public Cell this[ActClass of] => Cells.GetValueOrDefault(of, Cell.Refused);
    public OwnRules With(Cell cell, params ReadOnlySpan<ActClass> classes)
    {
        var cells = Cells.ToBuilder();
        foreach (var of in classes) cells[of] = cell;
        return new(cells.ToImmutable());
    }

    // Two sets are one where every class has the same rule, named or not.
    public bool Equals(OwnRules? other) => other is not null && Classes.All(of => this[of] == other[of]);
    public override int GetHashCode() => Classes.Aggregate(0, (hash, of) => HashCode.Combine(hash, this[of]));
}
