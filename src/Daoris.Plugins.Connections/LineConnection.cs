using System.Text.Json;
using Daoris.Driver;
using Daoris.Hal.Protocol;

namespace Daoris.Plugins.Connections;

/// <summary>A connector whose program takes and writes one JSON value a line and answers each call under the number it was asked with. What the lines hold is
/// the protocol's that derives from this. <see cref="LinePeer"/> keeps what <see cref="IConnection"/> promises for all of them. The program and its streams
/// are the plugin service's, so closing this ends neither.</summary>
public abstract class LineConnection(ProgramStreams streams) : LinePeer(streams.Input, streams.Output), IConnection
{
    public IReadOnlyList<Tool> Tools { get; private set; } = [];

    /// <summary>Begin to read, greet the program and keep its tools. One that cannot be greeted is closed.</summary>
    public async Task<IConnection> OpenAsync(CancellationToken ct)
    {
        _ = Task.Run(ReadAsync, CancellationToken.None);
        try
        {
            Tools = await GreetAsync(ct).ConfigureAwait(false);
            return this;
        }
        catch
        {
            await DisposeAsync().ConfigureAwait(false);
            throw;
        }
    }

    /// <summary>Say what the protocol opens with and ask which tools there are.</summary>
    protected abstract Task<IReadOnlyList<Tool>> GreetAsync(CancellationToken ct);

    public abstract Task<ToolResult> CallAsync(string tool, JsonElement arguments, CancellationToken ct);
}
