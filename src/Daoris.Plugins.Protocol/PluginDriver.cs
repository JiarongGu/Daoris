using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Hal.Protocol;

namespace Daoris.Plugins;

/// <summary>A driver for one format of plugins, as an IDriver is for one maker's models: it reads packages, renders their skills and speaks to their
/// connectors. It starts nothing and decides nothing. What is installed is Configuration's, what may run is the gate's, and a package's layout and
/// its connectors' protocol stay in here.</summary>
public interface IPluginDriver
{
    /// <summary>The format's name, kept with each plugin installed through this driver.</summary>
    string Format { get; }

    /// <summary>The packages in a folder: the folder itself, or each one its catalogue lists. None where it holds nothing of this format. Reading runs nothing.</summary>
    Task<IReadOnlyList<Package>> ReadAsync(ILease files, CancellationToken ct);

    /// <summary>What an agent reads when it uses the skill.</summary>
    Task<string> RenderAsync(InUse plugin, string skill, string arguments, CancellationToken ct);

    Task<ConnectorStart> StartAsync(InUse plugin, string connector, CancellationToken ct);

    /// <summary>Greet a started connector and read its tools. The caller owns its program and bounds the wait.</summary>
    Task<IConnection> ConnectAsync(ProgramStreams streams, string folder, CancellationToken ct);
}

/// <summary>One plugin as its files tell it. Path leads to it from the folder read, empty for that folder itself.</summary>
public sealed record Package(string Id, string Title, string Path)
{
    public string? Version { get; init; }
    public string? Description { get; init; }
    public string? Author { get; init; }
    /// <summary>Whether it is on where no scope says otherwise.</summary>
    public bool Enabled { get; init; } = true;
    public ImmutableArray<Skill> Skills { get; init; } = [];
    public ImmutableArray<Connector> Connectors { get; init; } = [];
    /// <summary>The parts Daoris does not run, in the format's own words.</summary>
    public ImmutableArray<string> Unused { get; init; } = [];
    /// <summary>Why it cannot be installed as it stands.</summary>
    public string? Problem { get; init; }
}

/// <summary>Instructions an agent asks for by a tool. Asked: only when the person names it. Hidden: none for the person to pick.</summary>
public sealed record Skill(string Name, string Description)
{
    public string? Hint { get; init; }
    public bool Asked { get; init; }
    public bool Hidden { get; init; }
}

/// <summary>A program that offers tools. Runs shows the person what starts. Problem says why it cannot.</summary>
public sealed record Connector(string Name, string Runs)
{
    public string? Problem { get; init; }
}

/// <summary>A tool as its connector lists it. Input is its author's schema, passed on unchanged.</summary>
public sealed record Tool(string Name, string Description, JsonElement Input)
{
    public string? Title { get; init; }
    /// <summary>Its author says it can destroy something, so it starts out asking the person.</summary>
    public bool Destructive { get; init; }
}

/// <summary>An installed plugin at work. Files is the folder it was read from and Path leads to it from there. Folder and Data are its own folder and the
/// one it may keep things in, Work the folder of the session that uses it, none while it is only being looked at.</summary>
public sealed record InUse(ILease Files, string Path, string Folder, string Data, string? Work, string? Session,
    IReadOnlyDictionary<string, string> Variables);

/// <summary>CallLimit is how long one call may take where the package says so.</summary>
public sealed record ConnectorStart(IReadOnlyList<string> Command, string Folder, IReadOnlyDictionary<string, string> Environment, TimeSpan? CallLimit = null);

/// <summary>A greeted connector, which serves several calls at once.</summary>
public interface IConnection : IAsyncDisposable
{
    IReadOnlyList<Tool> Tools { get; }

    /// <summary>A cancelled call is told to the connector, which goes on serving. One whose connector stops speaking throws an IOException.</summary>
    Task<ToolResult> CallAsync(string tool, JsonElement arguments, CancellationToken ct);
}

/// <summary>What a tool answered. Files are what it returned beside its text, such as an image.</summary>
public sealed record ToolResult(string Text, bool Failed = false)
{
    public ImmutableArray<ResultFile> Files { get; init; } = [];
}

public sealed record ResultFile(string Extension, byte[] Content);
