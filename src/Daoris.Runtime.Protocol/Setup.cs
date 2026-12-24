using System.Collections.Immutable;

namespace Daoris.Configuration;

/// <summary>One part of the setup a maker's own program already has (note 117): what it is told, the skills with their commands and agents, its plugins,
/// its tool servers, and its other settings.</summary>
public enum SetupPart { Instructions, Skills, Plugins, Mcp, Settings }

/// <summary>Whose setup it is: the person's own, in their home, or the project's, in the folder the work is done in.</summary>
public enum SetupFrom { Personal, Project }

/// <summary>What a role's sessions bring of it from each place. The role's own settings stay the ones that decide its model, account and permissions.</summary>
public sealed record Setup(ImmutableArray<SetupPart> Personal, ImmutableArray<SetupPart> Project)
{
    public static Setup None { get; } = new([], []);

    /// <summary>Where nobody chose: all of the person's own, and what a project only says. A project's servers, plugins and settings start programs, which its
    /// maker's program would ask the person about first, so they come once the person names them.</summary>
    public static Setup Usual { get; } = new([.. Enum.GetValues<SetupPart>()], [SetupPart.Instructions, SetupPart.Skills]);

    public bool Has(SetupFrom from, SetupPart part) => (from == SetupFrom.Personal ? Personal : Project).Contains(part);

    /// <summary>The parts a reader can be given: what is read, never what runs.</summary>
    internal static ImmutableArray<SetupPart> Read(ImmutableArray<SetupPart> parts) =>
        [.. parts.Where(p => p is SetupPart.Instructions or SetupPart.Skills)];
}
