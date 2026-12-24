using System.Text.Json;
using Daoris.Admission;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Plugins;

public sealed partial class PluginService
{
    async Task<string> ManageAsync(Read read, CancellationToken ct)
    {
        // A session's allow on every kind is no approval of a program. Only the person installs one.
        if (read.Sender is not { } sender || Services.From(sender) != RuntimeProtocol.Person) throw new JsonException("Only the person installs or removes a plugin.");
        var message = read.Message.Message;
        string Field(string name) => JsonElement.Parse(message.Body).TryGetProperty(name, out var value) && value.GetString() is { } text
            && !string.IsNullOrWhiteSpace(text) ? text : throw new JsonException($"Give a {name}.");
        if (message.Kind == Look) return JsonSerializer.Serialize(await LookAsync(Field("folder"), ct).ConfigureAwait(false), Installed.Wire);
        await changing.WaitAsync(ct).ConfigureAwait(false);
        try
        {
            if (message.Kind == Install) await InstallAsync(Field("folder"), Field("id"), ct).ConfigureAwait(false);
            else if (!plugins.TryGetValue(message.Subject, out var registered)) throw new JsonException($"{message.Subject} is not installed.");
            else if (message.Kind == Remove) await RemoveAsync(message.Subject, ct).ConfigureAwait(false);
            else
            {
                var (driver, package) = await FindAsync(registered, ct).ConfigureAwait(false);
                await RegisterAsync(driver, registered.Installed!.Folder, package, registered.Plugin.Enabled, ct).ConfigureAwait(false);
            }
            return message.Kind == Install ? Field("id") : message.Subject;
        }
        finally { changing.Release(); }
    }

    async Task<IReadOnlyList<Found>> LookAsync(string folder, CancellationToken ct)
    {
        using var files = await FilesAsync(folder, ct).ConfigureAwait(false);
        var found = new List<Found>();
        Exception? trouble = null;
        foreach (var driver in drivers)
            // A format can come from a plugin. One that fails must not hide what the others read here.
            try
            {
                foreach (var package in await driver.ReadAsync(files, ct).ConfigureAwait(false))
                    found.Add(new(driver.Format, package, plugins.GetValueOrDefault(package.Id)?.Installed?.Folder));
            }
            catch (Exception e) when (!ct.IsCancellationRequested) { trouble ??= e; }
        return found.Count > 0 ? found : throw (trouble ?? new JsonException($"There is no plugin in {folder}."));
    }

    async Task InstallAsync(string folder, string id, CancellationToken ct)
    {
        if (plugins.GetValueOrDefault(id) is { } prior && prior.Installed?.Folder != folder)
            throw new JsonException($"{id} is already installed{(prior.Installed is { Folder: var from } ? $" from {from}" : "")}. Remove it first.");
        var found = (await LookAsync(folder, ct).ConfigureAwait(false)).FirstOrDefault(f => f.Package.Id == id)
            ?? throw new JsonException($"There is no plugin {id} in {folder}.");
        await RegisterAsync(drivers.First(d => d.Format == found.Format), folder, found.Package, null, ct).ConfigureAwait(false);
    }

    // Each connector starts once to list its tools. Sessions are offered that list from the registration, without starting anything.
    async Task RegisterAsync(IPluginDriver driver, string folder, Package package, bool? enabled, CancellationToken ct)
    {
        if (package.Problem is { } why) throw new JsonException(why);
        var listed = new List<(Connector Connector, IReadOnlyList<Tool> Tools)>();
        foreach (var connector in package.Connectors)
        {
            if (connector.Problem is not null) { listed.Add((connector, [])); continue; }
            try { listed.Add((connector, await ListAsync(driver, folder, package, connector.Name, ct).ConfigureAwait(false))); }
            catch (Exception e) when (!ct.IsCancellationRequested && e is not ObjectDisposedException) { listed.Add((connector with { Problem = e.Message }, [])); }
        }
        if (package.Skills.IsEmpty && listed.All(l => l.Tools.Count == 0))
            throw new JsonException(listed.Select(l => l.Connector.Problem).OfType<string>().FirstOrDefault() ?? $"{package.Title} has no skill and no tool for Daoris to offer.");
        await WriteAsync(package.Id, Installed.Register(driver.Format, folder, package, enabled, listed), ct).ConfigureAwait(false);
        if (told.GetValueOrDefault(package.Id).State is "failed" or "changed") await TellAsync(package.Id, "ready", null).ConfigureAwait(false);
    }

    async Task<IReadOnlyList<Tool>> ListAsync(IPluginDriver driver, string root, Package package, string connector, CancellationToken ct)
    {
        var environment = (await programs.EnvironmentAsync(ct).ConfigureAwait(false)).Start(handed?.Variables);
        using var files = await FilesAsync(root, ct).ConfigureAwait(false);
        var use = await InUseAsync(package.Id, files, root, package.Path, null, null, environment, ct).ConfigureAwait(false);
        var start = await driver.StartAsync(use, connector, ct).ConfigureAwait(false);
        foreach (var (name, value) in start.Environment) environment[name] = value;
        var demand = new Demand(Demand.ProgramKind, $"plugin.{package.Id}.{connector}", "", $"plugin.{package.Id}", Span: Connectors.Greeting * 2);
        return await programs.RunAsync(demand, "plugin", async run =>
        {
            var started = (await run.StartAsync([.. start.Command], start.Folder, environment, ProgramGrace.AtInputsEnd).ConfigureAwait(false)).Required();
            using var streams = started.Streams!;
            var lines = new LastLines();
            lines.Read(streams.Error);
            await using var connection = await connectors.GreetAsync(driver, streams, start.Folder, lines, run.Exited, run.Until).ConfigureAwait(false);
            run.Passed();
            return connection.Tools;
        }, ct).ConfigureAwait(false);
    }

    async Task RemoveAsync(string id, CancellationToken ct)
    {
        await WriteAsync(id, "", ct).ConfigureAwait(false);
        connectors.Stop(key => key.Plugin == id);
        // The folder it was installed from is the person's. Only what Daoris made for it goes.
        var gone = await writes.RetryAsync(() => hal.DeleteAsync(DataOf(id), writes.Deadline, recursive: true, cancel: ct), ct,
            repeat: r => r.Fault is Fault.Busy or Fault.Denied).ConfigureAwait(false);
        if (gone.Fault is { } fault) throw new HalFault(fault, $"The plugin is removed, but its data in {DataOf(id)} could not be deleted: {gone.Reason}");
    }

    // The settings are the one list of what is installed. Answer once this service has read its own write back from them.
    async Task WriteAsync(string id, string registration, CancellationToken ct)
    {
        async Task<Message> Ask(string kind, Attrs attrs, string body = "")
        {
            var answer = await Handle.CallAsync(new(kind, "plugins") { Request = true, Deadline = writes.Deadline, Attrs = attrs, Body = body }, cancel: ct).ConfigureAwait(false);
            var reply = answer.Reply?.Message ?? throw new IOException(answer.Reason ?? answer.Word);
            return reply.Kind == ConfigurationService.Refused ? throw new JsonException(reply.Text) : reply;
        }
        var scope = Attrs.None.With("scope", Scope.Plugin(id).Name);
        var hash = ScopeReading.FromBody((await Ask(ConfigurationService.ReadScope, scope).ConfigureAwait(false)).Body).Hash;
        var seen = folded.Task;
        var written = JsonElement.Parse((await Ask(ConfigurationService.Write, scope.With("replaces", hash), registration).ConfigureAwait(false)).Body);
        if (!written.GetProperty("inForce").GetBoolean()) throw new IOException("It is saved, but another settings file cannot be read, so it is not in force yet.");
        for (; ; seen = folded.Task)
        {
            var now = plugins.GetValueOrDefault(id)?.Installed;
            if (registration.Length == 0 ? !plugins.ContainsKey(id) : now is not null
                && Installed.Print(now) == Installed.Print(JsonElement.Parse(registration).GetProperty("plugin").GetProperty("package").Deserialize<Installed>(Installed.Wire))) return;
            await seen.WaitAsync(writes.Lease, writes.Clock, ct).ConfigureAwait(false);
        }
    }
}
