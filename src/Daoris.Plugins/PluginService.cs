using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Plugins;

/// <summary>Installs plugins and carries out what they offer. An installed one is a registration in the settings, so a session is offered its tools and the gate
/// judges each call as any other. This service answers the calls that passed, keeps their connectors running beside the sessions that use them and tells the
/// record what became of those. What a format looks like is its driver's alone.</summary>
public sealed partial class PluginService
{
    const string Facts = "plugins.facts", Manage = "plugins.manage";
    sealed record Registered(Plugin Plugin, Installed? Installed);

    readonly RecordWrites writes;
    readonly HalClient hal;
    readonly ProgramRunner programs;
    readonly Connectors connectors;
    readonly ProgramEnvironment? handed;
    readonly string home;
    readonly IReadOnlyList<IPluginDriver> drivers;
    readonly CancellationTokenSource closing = new();
    readonly CancellationToken stop;
    readonly SemaphoreSlim changing = new(1);
    volatile ImmutableSortedDictionary<string, Registered> plugins = ImmutableSortedDictionary<string, Registered>.Empty;
    volatile TaskCompletionSource folded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Dictionary<string, (string State, string? Why)> told = [];
    Handle Handle => writes.Handle;

    PluginService(RecordWrites writes, string home, IReadOnlyList<IPluginDriver> drivers, ProgramEnvironment? handed)
    {
        (this.writes, this.home, this.drivers, this.handed, stop) = (writes, home, drivers, handed, closing.Token);
        hal = new(writes.Handle);
        programs = new(writes, closing, acknowledgeExitFirst: false);
        connectors = new(writes, programs, handed, stop)
        {
            Tell = (key, state, why) => TellAsync(key.Plugin, state, why, key),
            Changed = (name, plugin, tools) => plugin.Connectors.FirstOrDefault(c => c.Name == name)?.Read != Installed.Print(tools),
        };
    }

    public static async Task<PluginService> OpenAsync(Handle handle, string home, IReadOnlyList<IPluginDriver> drivers, TimeSpan lease, TimeProvider clock,
        CancellationToken until, ProgramEnvironment? handed = null)
    {
        var service = new PluginService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), home, drivers, handed);
        var writes = service.writes;
        var through = await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Facts,
            [ConfigurationService.Loaded, ConfigurationService.Changed, State, Kinds.ConsumerEnded], fromStart: true, until), until).ConfigureAwait(false);
        while (await handle.ReadThroughAsync(Facts, through).WaitAsync(until).ConfigureAwait(false) is { } row) service.Fold(row.Message.Message);
        await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Member.Name, [Calls], int.MaxValue, lease, until: until), until).ConfigureAwait(false);
        await writes.RetryAsync(() => handle.DeclareAndJoinAsync(Manage, [Look, Install, Refresh, Remove], int.MaxValue, lease, until: until), until).ConfigureAwait(false);
        return service;
    }

    public async Task RunAsync()
    {
        programs.Track(CheckAsync());
        try
        {
            await programs.SuperviseAsync(read =>
            {
                if (read.Receipt != 0) programs.Track(ServeAsync(read));
                else if (Fold(read.Message.Message)) programs.Track(ReconsiderAsync());
                return Task.CompletedTask;
            }).ConfigureAwait(false);
        }
        finally { await connectors.CloseAsync().ConfigureAwait(false); }
    }

    /// <summary>True where the settings changed under running connectors.</summary>
    bool Fold(Message message)
    {
        if (message.Kind == State)
        {
            if (message.Attrs["connector"] is null) told[message.Subject] = (((Value.Text)message.Attrs["state"]!).V, message.Text);
            return false;
        }
        if (message.Kind == Kinds.ConsumerEnded)
        {
            if (message.Attrs["consumer"] is Value.Number id) connectors.Stop(key => key.Consumer == (long)id.V);
            return false;
        }
        if (!JsonElement.Parse(message.Body).TryGetProperty("plugins", out var listed)) return false;
        plugins = listed.Deserialize<Plugin[]>(JsonSerializerOptions.Web)!
            .ToImmutableSortedDictionary(p => p.Id, p => new Registered(p, Installed.Of(p)), StringComparer.Ordinal);
        Interlocked.Exchange(ref folded, new(TaskCreationOptions.RunContinuationsAsynchronously)).SetResult();
        return connectors.Running.Length > 0;
    }

    Task TellAsync(string plugin, string state, string? why, Beside? beside = null)
    {
        var attrs = Attrs.None.With("state", state);
        if (beside is { } key) attrs = attrs.With("connector", key.Connector).With("consumer", key.Consumer);
        return writes.RetryAsync(() => Handle.SendAdmittedAsync(new(State, plugin) { Attrs = attrs, Text = why }), stop);
    }

    // The files can move or change while Daoris is closed. Tell it once, before a session finds out.
    async Task CheckAsync()
    {
        try
        {
            foreach (var (id, registered) in plugins)
            {
                (string State, string? Why) found;
                try
                {
                    var (_, package) = await FindAsync(registered, stop).ConfigureAwait(false);
                    found = (Installed.Print(package) == registered.Installed!.Read ? "ready" : "changed", null);
                }
                catch (Exception e) when (e is not (OperationCanceledException or ObjectDisposedException)) { found = ("failed", e.Message); }
                if (found != (told.TryGetValue(id, out var last) ? last : ("ready", null))) await TellAsync(id, found.State, found.Why).ConfigureAwait(false);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { }
    }

    // A connector goes with its registration, and with the last of its tools its session may still call.
    async Task ReconsiderAsync()
    {
        try
        {
            foreach (var (key, live) in connectors.Running)
            {
                var kept = plugins.GetValueOrDefault(key.Plugin)?.Installed is { } now && Installed.Print(now) == Installed.Print(live.Plugin);
                if (kept)
                {
                    var given = await ExplainAsync("plugin", live.Asked, stop).ConfigureAwait(false);
                    kept = live.Plugin.Offers.Any(offer => offer.Connector == key.Connector && given.Doors.ContainsKey(offer.Door)
                        && given.Effective?.GetValueOrDefault(offer.Door, Cell.Refused) is Cell.Allow or Cell.Ask);
                }
                if (!kept) connectors.Stop(other => other == key);
            }
        }
        catch (Exception e) when (e is OperationCanceledException or ObjectDisposedException) { }
    }

    async Task ServeAsync(Read read)
    {
        using var attachment = read.Attachment;
        using var ending = CancellationTokenSource.CreateLinkedTokenSource(read.Ended, stop);
        var ct = ending.Token;
        var subject = read.Message.Message.Subject;
        Message? reply = null;
        var renew = writes.RenewAsync(read, ct, retry: true, lost: ending.Cancel);
        try
        {
            var (kind, text) = read.Group == Member.Name ? await CallAsync(read, ct).ConfigureAwait(false)
                : read.Group == Manage ? (Done, await ManageAsync(read, ct).ConfigureAwait(false))
                : throw new JsonException("Broadcast a plugin's request.");
            reply = new(kind, subject) { Text = text };
        }
        catch (OperationCanceledException) when (ct.IsCancellationRequested) { }
        catch (NoAnswer e) { reply = new(ActUnknown, subject) { Text = e.Message }; }
        // Every other failure comes before the tool was asked for anything.
        catch (Exception e) when (e is not ObjectDisposedException || !stop.IsCancellationRequested) { reply = new(Refused, subject) { Text = e.Message }; }
        finally
        {
            ending.Cancel();
            await renew.ConfigureAwait(false);
        }
        if (!stop.IsCancellationRequested)
            await writes.RetryAsync(() => Handle.Acknowledge(read.Receipt, read.Ended.IsCancellationRequested ? null : reply), stop).ConfigureAwait(false);
    }

    Task<Given> ExplainAsync(string session, Attrs asked, CancellationToken ct) => programs.RetryAsync(ConfigurationService.Explain, async () =>
    {
        var answer = await Handle.CallAsync(new(ConfigurationService.Explain, session) { Request = true, Deadline = writes.Deadline, Attrs = asked }, cancel: ct)
            .ConfigureAwait(false);
        var reply = answer.Reply?.Message ?? throw new IOException(answer.Reason ?? answer.Word);
        return reply.Kind == ConfigurationService.Explained ? Given.FromBody(reply.Body) : throw new JsonException(reply.Text);
    }, ct);

    async Task<(string Kind, string Text)> CallAsync(Read read, CancellationToken ct)
    {
        var message = read.Message.Message;
        if (read.Sender is not { } sender || sender.Attrs["session"] is not Value.Text session || sender.Attrs["role"] is not Value.Text role ||
            sender.Attrs["place"] is not Value.Texts scopes || message.Subject != session.V)
            throw new JsonException("Call a plugin's tool from its session.");

        // The kernel stamps the sender, so a caller supplies arguments and never a place. The gate lets a full harness call what no door
        // declares, and a plugin can be turned off after the call was admitted. Judge it here on the settings now in force.
        var asked = Attrs.None.With("role", role);
        var place = Place.FromNames(scopes.V);
        if (place.Repository is { } repo) asked = asked.With("repository", repo);
        if (place.Workspace is { } workspace) asked = asked.With("workspace", workspace);
        if (place.Room is { } room) asked = asked.With("room", room);
        var given = await ExplainAsync(session.V, asked, ct).ConfigureAwait(false);
        var name = message.Kind["act.".Length..^"@1".Length];
        if (given.Refusal is { } why) throw new JsonException(why);
        if (!given.Doors.TryGetValue(name, out var door) || door.Kind != message.Kind || plugins.GetValueOrDefault(name.Split('.')[1]) is not { Installed: { } installed } plugin
            || installed.Offers.FirstOrDefault(o => o.Door == name) is not { } offer)
            throw new JsonException("This tool is not installed here, or its plugin is turned off.");
        var cell = given.Effective?.GetValueOrDefault(name, Cell.Refused);
        if (cell is not (Cell.Allow or Cell.Ask)) throw new JsonException("This tool is refused here.");
        if (cell == Cell.Ask && read.Revision != given.Revision) throw new JsonException("Its permission changed while it waited. Call it again.");
        var input = JsonElement.Parse(message.Body, new JsonDocumentOptions { AllowDuplicateProperties = false });
        door.ValidateInput(input);

        var folder = (message.Attrs["folder"] as Value.Text)?.V;
        var driver = Driver(installed);
        async Task<T> With<T>(IReadOnlyDictionary<string, string> variables, Func<InUse, Task<T>> use, CancellationToken until)
        {
            using var files = await FilesAsync(installed.Folder, until).ConfigureAwait(false);
            return await use(await InUseAsync(plugin.Plugin.Id, files, installed.Folder, installed.Path, folder, session.V, variables, until).ConfigureAwait(false)).ConfigureAwait(false);
        }
        if (offer.Connector is not { } connector)
        {
            var arguments = !input.TryGetProperty("arguments", out var words) ? "" : words.ValueKind == JsonValueKind.String ? words.GetString()!
                : throw new JsonException("Give the skill's arguments as one text.");
            return (Done, await With(handed?.Variables ?? new Dictionary<string, string>(), use => driver.RenderAsync(use, offer.Name, arguments, ct), ct).ConfigureAwait(false));
        }
        var result = await connectors.CallAsync(new(plugin.Plugin.Id, connector, sender.Id), installed, asked,
            new(driver, (message.Attrs["launch"] as Value.Text)?.V, (variables, until) => With(variables, use => driver.StartAsync(use, connector, until), until)),
            offer.Name, input, ct).ConfigureAwait(false);
        return (result.Failed ? ActFailed : Done, await KeepAsync(plugin.Plugin.Id, result, ct).ConfigureAwait(false));
    }

    // An answer in the record is text of a bounded length. Anything else goes to a file its agent can open.
    // The tool has done its work by now. A file that cannot be written loses a part of the answer and undoes nothing.
    async Task<string> KeepAsync(string plugin, ToolResult result, CancellationToken ct)
    {
        const int longest = 1 << 20;
        var parts = new List<string>();
        async Task<bool> Save(ResultFile file)
        {
            var folder = $"{DataOf(plugin)}/results";
            var name = $"{Guid.NewGuid():N}.{file.Extension}";
            try
            {
                using var results = await FilesAsync(folder, ct, write: true).ConfigureAwait(false);
                await results.CreateFolderAsync().ConfigureAwait(false);
                await results.WriteWholeAsync(name, file.Content, ct).ConfigureAwait(false);
            }
            catch (Exception e) when (e is HalFault or IOException)
            {
                parts.Add($"[Could not be saved: {e.Message}]");
                return false;
            }
            parts.Add($"[Saved to {folder}/{name}]");
            return true;
        }
        if (result.Text.Length <= longest) parts.Add(result.Text);
        else if (!await Save(new("txt", System.Text.Encoding.UTF8.GetBytes(result.Text))).ConfigureAwait(false))
            parts.Insert(0, result.Text[..(char.IsHighSurrogate(result.Text[longest - 1]) ? longest - 1 : longest)]);
        foreach (var file in result.Files) await Save(file).ConfigureAwait(false);
        return string.Join('\n', parts.Where(p => p.Length > 0));
    }

    string DataOf(string plugin) => $"{home.TrimEnd('/')}/plugins/{plugin}";

    async Task FolderAsync(string path, CancellationToken ct)
    {
        var made = await writes.RetryAsync(() => hal.CreateFolderAsync(path, writes.Deadline, cancel: ct), ct).ConfigureAwait(false);
        if (made.Fault is { } fault) throw new HalFault(fault, made.Reason);
    }

    async Task<ILease> FilesAsync(string folder, CancellationToken ct, bool write = false) =>
        (await writes.RetryAsync(() => hal.OpenLeaseAsync(folder, writes.Deadline, write, ct), ct).ConfigureAwait(false)).Required();

    async Task<InUse> InUseAsync(string plugin, ILease files, string root, string path, string? work, string? session,
        IReadOnlyDictionary<string, string> variables, CancellationToken ct)
    {
        await FolderAsync(DataOf(plugin), ct).ConfigureAwait(false);
        return new(files, path, path.Length == 0 ? root : $"{root.TrimEnd('/')}/{path}", DataOf(plugin), work, session, variables);
    }

    IPluginDriver Driver(Installed installed) => drivers.FirstOrDefault(d => d.Format == installed.Format)
        ?? throw new JsonException($"This build has no driver for {installed.Format} plugins.");

    async Task<(IPluginDriver Driver, Package Package)> FindAsync(Registered registered, CancellationToken ct)
    {
        var installed = registered.Installed ?? throw new JsonException("Another build of Daoris registered this plugin. Add it again.");
        var driver = Driver(installed);
        using var files = await FilesAsync(installed.Folder, ct).ConfigureAwait(false);
        var package = (await driver.ReadAsync(files, ct).ConfigureAwait(false)).FirstOrDefault(p => p.Id == registered.Plugin.Id && p.Path == installed.Path)
            ?? throw new JsonException($"There is no plugin {registered.Plugin.Id} in {installed.Folder} any more.");
        return (driver, package);
    }
}
