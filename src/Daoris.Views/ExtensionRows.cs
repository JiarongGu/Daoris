using System.Text.Json;
using Daoris.Configuration;
using Daoris.Extension;
using Daoris.Kernel;
using Daoris.Plugins;

namespace Daoris.Views;

/// <summary>One layer an extension takes part in, by the contract's own name, and what it brought there. Says is the last line its
/// service told of itself in this start.</summary>
public sealed record ExtensionLayer(string Contract, string? Name = null, string? Says = null, DateTimeOffset? SaidAt = null)
{
    /// <summary>What a service or a driver does at this moment, as the kernel or the conversations show it. None until somebody has looked, and for a
    /// layer whose use nothing observes: a platform, a format, a panel.</summary>
    public LayerNow? Now { get; init; }
}

/// <summary>How a service stands in a group: it reads what was admitted, takes it to answer, or has it before anyone else may read it.</summary>
public enum Stance { Follows, Takes, Intercepts }

/// <summary>One group a service stands in now. InHand is what it holds, Waiting what the group has yet to begin, and Had what it was given
/// since this start, the last at LastAt.</summary>
public sealed record LayerStand(Stance Does, IReadOnlyList<string> Kinds, int InHand, int Waiting, long Had, DateTimeOffset? LastAt);

/// <summary>What a layer does now, beside what it says it can do. A service that is not Attached stands nowhere. Untaken are the kinds it
/// declares and takes nowhere now. Turns are the conversations a driver has at work.</summary>
public sealed record LayerNow(bool Attached, IReadOnlyList<LayerStand> Stands, IReadOnlyList<string> Untaken, int Turns = 0)
{
    static readonly Stance[] order = [Stance.Intercepts, Stance.Takes, Stance.Follows];

    internal static LayerNow Of(ExtensionPart service, ServiceStanding? standing)
    {
        LayerStand[] stands = [.. (standing?.Groups ?? []).Select(g => new LayerStand(
            g.Group.Intercepts ? Stance.Intercepts : g.Group.Watches ? Stance.Follows : Stance.Takes, g.Group.Kinds, g.InHand, g.Waiting, g.Had, g.LastAt))
            .OrderBy(stand => Array.IndexOf(order, stand.Does))];
        return new(standing is not null, stands, [.. (service.Serves ?? []).Where(kind =>
            !stands.Any(stand => stand.Does == Stance.Takes && stand.Kinds.Any(taken => Glob.Overlap(taken, kind))))]);
    }
}

/// <summary>A native plugin of this home. One changed while it runs has two entries: what runs now, then what the next start takes.</summary>
public sealed record ExtensionView(string Name, string Version, ExtensionState State, IReadOnlyList<ExtensionLayer> Layers, string? Problem = null);

/// <summary>Whether a plugin's files still read as they did when it was installed. Another build's registration is Unreadable here.</summary>
public enum PluginFiles { Ready, Changed, Failed, Unreadable }

/// <summary>One tool or skill, by the action its permission is set on. A skill has no connector.</summary>
public sealed record PluginOffer(string Door, string Title, string Summary, string? Connector, string? Hint, bool Asks, bool Hidden);

/// <summary>A program a plugin runs beside the sessions that use it, and how many it runs beside now. Problem is why it offers nothing, or
/// why it last stopped.</summary>
public sealed record PluginConnector(string Name, string Runs, int Running = 0, string? Problem = null);

public sealed record PluginView(string Id, string Title, bool Enabled, PluginFiles Files, IReadOnlyList<PluginOffer> Offers,
    IReadOnlyList<PluginConnector> Connectors, IReadOnlyList<string> Unused)
{
    public string? Format { get; init; }
    public string? Folder { get; init; }
    public string? Version { get; init; }
    public string? Description { get; init; }
    public string? Author { get; init; }
    public string? Problem { get; init; }
}

/// <summary>A plugin that a folder holds, before anything of it runs. Installed is the folder one of its name came from.</summary>
public sealed record PluginPackage(string Format, string Id, string Title, IReadOnlyList<string> Skills, IReadOnlyList<PluginConnector> Connectors,
    IReadOnlyList<string> Unused)
{
    public string? Version { get; init; }
    public string? Description { get; init; }
    public string? Author { get; init; }
    public string? Problem { get; init; }
    public string? Installed { get; init; }

    /// <summary>The plugin service's answer to a look.</summary>
    public static IReadOnlyList<PluginPackage> Read(string body) =>
        [.. JsonSerializer.Deserialize<Plugins.Found[]>(body, JsonSerializerOptions.Web)!.Select(found => new PluginPackage(found.Format,
            found.Package.Id, found.Package.Title, [.. found.Package.Skills.Select(s => s.Name)],
            [.. found.Package.Connectors.Select(c => new PluginConnector(c.Name, c.Runs, Problem: c.Problem))], found.Package.Unused)
        {
            Version = found.Package.Version, Description = found.Package.Description, Author = found.Package.Author,
            Problem = found.Package.Problem, Installed = found.Installed,
        })];
}

/// <summary>What is installed and how it stands. The native plugins come from their own list, the packages from the settings that register
/// them, and each service adds what it says of its own.</summary>
sealed class ExtensionRows
{
    internal static readonly string[] Watched = [ExtensionProtocol.Listed, ExtensionProtocol.Status, PluginService.State];

    readonly Dictionary<string, (string Text, DateTimeOffset At)> said = new(StringComparer.Ordinal);
    readonly Dictionary<string, (PluginFiles State, string? Why)> files = new(StringComparer.Ordinal);
    readonly Dictionary<(string Plugin, string Connector), string?> failures = [];
    readonly HashSet<(string Plugin, string Connector, long Consumer, string? Tag)> running = [];
    readonly Dictionary<string, (Plugin Plugin, string Text)> registered = new(StringComparer.Ordinal);
    IReadOnlyList<ExtensionEntry>? listed;
    // Whether this start has told its list yet. The last one's names consumers that are gone.
    bool told;
    IReadOnlyDictionary<long, ServiceStanding>? standing;
    IReadOnlyDictionary<string, int> turns = new Dictionary<string, int>();
    Row? native, packages;

    public IEnumerable<Row> Rows => new[] { packages, native }.OfType<Row>();

    public void Apply(Read read)
    {
        var message = read.Message.Message;
        if (message.Kind == PluginService.State)
        {
            Fold(message);
            if (packages is not null) Packages(read);
            return;
        }
        if (message.Kind == ExtensionProtocol.Listed)
            (listed, told) = (JsonSerializer.Deserialize<ExtensionList>(message.Body, Messages.Json)!.Extensions, true);
        else if (string.IsNullOrWhiteSpace(message.Text)) said.Remove(message.Subject);
        else said[message.Subject] = (message.Text, read.Message.At);
        if (listed is not null) Native(read);
    }

    void Fold(Message message)
    {
        var state = (message.Attrs["state"] as Value.Text)?.V;
        if (message.Attrs["connector"] is not Value.Text { V: var connector })
        {
            files[message.Subject] = (state switch { "changed" => PluginFiles.Changed, "failed" => PluginFiles.Failed, _ => PluginFiles.Ready }, message.Text);
            return;
        }
        // A replacement can greet us while the previous program is still leaving the same session.
        var beside = (message.Subject, connector, message.Attrs["consumer"] is Value.Number consumer ? (long)consumer.V : 0,
            (message.Attrs["tag"] as Value.Text)?.V);
        if (state is "running" or "changed") running.Add(beside); else running.Remove(beside);
        if (state == "failed") failures[(message.Subject, connector)] = message.Text;
        else if (state is "running" or "changed") failures.Remove((message.Subject, connector));
        // A connector can list other tools than it was installed with while its files read the same.
        if (state == "changed") files[message.Subject] = (PluginFiles.Changed, message.Text);
    }

    /// <summary>Take the registrations from a reading of the settings. A start leaves no program of the last one running, and none of its words.
    /// True where a row changed.</summary>
    public bool Settings(Read read, JsonElement body, bool start)
    {
        if (start)
        {
            running.Clear();
            said.Clear();
            (told, standing) = (false, null);
        }
        if (body.ValueKind != JsonValueKind.Object || !body.TryGetProperty("plugins", out var list)) return false;
        var seen = new HashSet<string>(StringComparer.Ordinal);
        var changed = start || packages is null;
        foreach (var item in list.EnumerateArray())
        {
            var plugin = item.Deserialize<Plugin>(Messages.Json)!;
            var text = item.GetRawText();
            seen.Add(plugin.Id);
            if (registered.TryGetValue(plugin.Id, out var prior) && prior.Text == text) continue;
            // A new registration is what its files said just now.
            if (prior.Text is not null) Forget(plugin.Id);
            registered[plugin.Id] = (plugin, text);
            changed = true;
        }
        foreach (var gone in registered.Keys.Where(id => !seen.Contains(id)).ToArray())
        {
            Forget(gone);
            registered.Remove(gone);
            changed = true;
        }
        if (!changed) return false;
        Packages(read);
        if (start && listed is not null) Native(read);
        return true;
    }

    void Forget(string plugin)
    {
        files.Remove(plugin);
        foreach (var key in failures.Keys.Where(key => key.Plugin == plugin).ToArray()) failures.Remove(key);
    }

    /// <summary>Take what a look at the bus and the conversations found, or nothing where nobody looks any more: what was so then may not be
    /// so when the page comes back. True where the row changed.</summary>
    public bool Look(IReadOnlyList<ServiceStanding>? services, IReadOnlyDictionary<string, int> working)
    {
        (standing, turns) = (services?.ToDictionary(s => s.Consumer), working);
        if (native is null) return false;
        var views = Views();
        // A record compares its lists by reference, and every look brings new ones.
        if (JsonSerializer.Serialize(views, Messages.Json) == JsonSerializer.Serialize(native.Extensions, Messages.Json)) return false;
        native = native with { Version = native.Version + 1, Extensions = views };
        return true;
    }

    // A look can have moved the row past the record's own position.
    static Row Put(Row? prior, string id, Read read) => new(id, id, Math.Max(read.Pos, (prior?.Version ?? 0) + 1), new($"{id}.title"), prior?.Since ?? read.Message.At, read.Message.At,
        new(read.Message.Seq, read.Message.Message.Re));

    void Native(Read read) => native = Put(native, "extensions", read) with
    {
        Acts = ["install", "enable", "disable", "remove"],
        Extensions = Views(),
    };

    ExtensionView[] Views() => [.. listed!.Select(entry => new ExtensionView(entry.Name, entry.Version, entry.State, [.. entry.Parts.Select(Layer)], entry.Problem))];

    ExtensionLayer Layer(ExtensionPart part) => (part.Contract == "services" && part.Name is { } service && said.TryGetValue(service, out var word)
        ? new ExtensionLayer(part.Contract, service, word.Text, word.At) : new ExtensionLayer(part.Contract, part.Name)) with { Now = Now(part) };

    // What waits for the next start names no part yet, so it does nothing now either.
    LayerNow? Now(ExtensionPart part) => standing is null || !told || part.Name is null ? null : part.Contract switch
    {
        "services" => LayerNow.Of(part, part.Consumer is { } consumer ? standing.GetValueOrDefault(consumer) : null),
        "drivers" => new(true, [], [], turns.GetValueOrDefault(part.Name)),
        _ => null,
    };

    void Packages(Read read) => packages = Put(packages, "plugins", read) with
    {
        Acts = ["look", "install", "refresh", "remove"],
        Plugins = [.. registered.Values.OrderBy(r => r.Plugin.Title, StringComparer.CurrentCultureIgnoreCase).Select(r => View(r.Plugin))],
    };

    PluginView View(Plugin plugin)
    {
        if (Installed.Of(plugin) is not { } kept) return new(plugin.Id, plugin.Title, plugin.Enabled, PluginFiles.Unreadable, [], [], []);
        var (state, why) = files.GetValueOrDefault(plugin.Id);
        return new(plugin.Id, plugin.Title, plugin.Enabled, state,
            [.. kept.Offers.Select(o => new PluginOffer(o.Door, o.Title, o.Summary, o.Connector, o.Hint, o.Asks, o.Hidden))],
            [.. kept.Connectors.Select(c => new PluginConnector(c.Name, c.Runs, running.Count(r => r.Plugin == plugin.Id && r.Connector == c.Name),
                c.Problem ?? failures.GetValueOrDefault((plugin.Id, c.Name))))], kept.Unused)
        {
            Format = kept.Format, Folder = kept.Folder, Version = kept.Version, Description = kept.Description, Author = kept.Author, Problem = why,
        };
    }
}
