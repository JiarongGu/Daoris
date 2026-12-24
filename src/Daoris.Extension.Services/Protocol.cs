using Daoris.Kernel;

namespace Daoris.Extension;

/// <summary>Running took its place in this start. Failed did not, or stopped since: Problem says why. Next is on the list but takes
/// part from the next start. Leaving is off the list or turned off, and takes part until this one ends. Off is on the list, and no start
/// takes it until the person turns it on.</summary>
public enum ExtensionState { Running, Failed, Next, Leaving, Off }

/// <summary>What an extension has in force: a contract, and the name of the driver's provider or the service it brought.</summary>
public sealed record ExtensionPart(string Contract, string? Name = null)
{
    /// <summary>The consumer a service speaks as while this record is open. What it declared is known by it once the service is gone.</summary>
    public long? Consumer { get; init; }
    /// <summary>The kinds a service declares it answers. Whether anyone takes them now is the kernel's to say.</summary>
    public IReadOnlyList<string>? Serves { get; init; }
}

public sealed record ExtensionEntry(string Name, string Version, string Content, ExtensionState State,
    IReadOnlyList<ExtensionPart> Parts, string? Problem = null);

/// <summary>The body of <see cref="ExtensionProtocol.Listed"/>, in the order the extensions take their turns.</summary>
public sealed record ExtensionList(IReadOnlyList<ExtensionEntry> Extensions);

public static partial class ExtensionProtocol
{
    /// <summary>One line that a service shows beside its extension, in place of its last: what it does now, or what it needs.</summary>
    public const string Status = "extension.status@1";

    /// <summary>The status of one service. Send it from that service's own handle.</summary>
    public static Message Say(Service service, string text) => new(Status, service.Name) { Text = text };
}
