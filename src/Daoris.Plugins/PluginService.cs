using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime;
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
    readonly string home;
    readonly IReadOnlyList<IPluginDriver> drivers;
    readonly CancellationTokenSource closing = new();
    readonly CancellationToken stop;
    readonly SemaphoreSlim changing = new(1);
    volatile ImmutableSortedDictionary<string, Registered> plugins = ImmutableSortedDictionary<string, Registered>.Empty;
    volatile TaskCompletionSource folded = new(TaskCreationOptions.RunContinuationsAsynchronously);
    readonly Dictionary<string, (string State, string? Why)> told = [];
    Handle Handle => writes.Handle;

    PluginService(RecordWrites writes, string home, IReadOnlyList<IPluginDriver> drivers)
    {
        (this.writes, this.home, this.drivers, stop) = (writes, home, drivers, closing.Token);
        hal = new(writes.Handle);
        programs = new(writes, closing, acknowledgeExitFirst: false);
        connectors = new(writes, programs, stop)
        {
            Tell = (key, tag, state, why) => TellAsync(key.Plugin, state, why, (key, tag)),
            Changed = (name, plugin, tools) => plugin.Connectors.FirstOrDefault(c => c.Name == name)?.Read != Installed.Print(tools),
        };
    }

    public static async Task<PluginService> OpenAsync(Handle handle, string home, IReadOnlyList<IPluginDriver> drivers, TimeSpan lease, TimeProvider clock,
        CancellationToken until)
    {
        var service = new PluginService(new(handle, clock, lease, TimeSpan.FromMilliseconds(100)), home, drivers);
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

    Task TellAsync(string plugin, string state, string? why, (Beside Key, string Tag)? beside = null)
    {
        var attrs = Attrs.None.With("state", state);
        if (beside is { } live) attrs = attrs.With("connector", live.Key.Connector).With("consumer", live.Key.Consumer).With("tag", live.Tag);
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
            reply = read.Group == Member.Name ? await CallAsync(read, ct).ConfigureAwait(false)
                : read.Group == Manage ? new(Done, subject) { Text = await ManageAsync(read, ct).ConfigureAwait(false) }
                : throw new JsonException("Broadcast a plugin's request.");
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

    async Task<Message> CallAsync(Read read, CancellationToken ct)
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
            // Nothing runs here, so every folder it names is for the session to open, where that is.
            var system = message.Attrs["site"] is Value.Text site ? await programs.EnvironmentAsync(ct, site: site.V).ConfigureAwait(false) : null;
            string There(string path) => system?.Folder(path) ?? path;
            return new(Done, message.Subject)
            {
                Text = await With(new Dictionary<string, string>(), use => driver.RenderAsync(use with { Folder = There(use.Folder), Data = There(use.Data) }, offer.Name, arguments, ct), ct)
                    .ConfigureAwait(false),
            };
        }
        var result = await connectors.CallAsync(new(plugin.Plugin.Id, connector, sender.Id), installed, asked,
            new(driver, (message.Attrs["launch"] as Value.Text)?.V, (variables, until) => With(variables, use => driver.StartAsync(use, connector, until), until)),
            offer.Name, input, ct).ConfigureAwait(false);
        var (text, files) = await KeepAsync($"{connector}-{offer.Name}", result, ct).ConfigureAwait(false);
        return new(result.Failed ? ActFailed : Done, message.Subject)
            { Text = text, Attrs = KeptFile.Write(files) is { } along ? Attrs.None.With(FilesAttr, along) : Attrs.None };
    }

    // An answer in the record is text of a bounded length. Anything else is kept as every file an agent is given is, and the runtime puts it in the
    // session's own folder. The tool has done its work by now. A file that cannot be written loses a part of the answer and undoes nothing.
    async Task<(string Text, IReadOnlyList<KeptFile> Files)> KeepAsync(string tool, ToolResult result, CancellationToken ct)
    {
        const int longest = 1 << 20;
        var parts = new List<string>();
        var kept = new List<KeptFile>();
        async Task<bool> Save(ResultFile file)
        {
            try
            {
                using var held = await FilesAsync(home, ct, write: true).ConfigureAwait(false);
                var name = kept.Count == 0 ? tool : $"{tool}-{kept.Count + 1}";
                kept.Add(await KeptFile.KeepAsync(held, $"{name}.{file.Extension}", file.Content, ct).ConfigureAwait(false));
                return true;
            }
            catch (Exception e) when (e is HalFault or IOException)
            {
                parts.Add($"[Could not be saved: {e.Message}]");
                return false;
            }
        }
        if (result.Text.Length <= longest) parts.Add(result.Text);
        else parts.Add(await Save(new("txt", System.Text.Encoding.UTF8.GetBytes(result.Text))).ConfigureAwait(false) ? "[The answer is too long to be given here. The file holds all of it.]"
            : result.Text[..(char.IsHighSurrogate(result.Text[longest - 1]) ? longest - 1 : longest)]);
        foreach (var file in result.Files) await Save(file).ConfigureAwait(false);
        return (string.Join('\n', parts.Where(p => p.Length > 0)), kept);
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
