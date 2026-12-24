using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Kernel;
using Daoris.Runtime;
using static Daoris.Runtime.Protocol.RuntimeProtocol;

namespace Daoris.Work;

// A file can be handed on by its name alone. What the person gives comes with the request, already kept. An agent names one of its own task's files,
// or one in its folder, which can change or go at any time, so the runtime keeps it first and whoever is given it reads it as it was then.
public sealed partial class WorkService
{
    sealed record Brought(Read Read, ImmutableDictionary<string, KeptFile>? Files, string Refused = "");

    // By the request's sequence, for its second reading.
    readonly Dictionary<long, ImmutableDictionary<string, KeptFile>> brought = [];

    static IEnumerable<string> Unwritten(JsonElement input)
    {
        var written = new HashSet<string>(StringComparer.Ordinal);
        if (input.TryGetProperty("materials", out var given))
            foreach (var file in given.EnumerateArray())
                if (file.GetProperty("name").GetString()! is var name && file.TryGetProperty("text", out _)) written.Add(name);
                else yield return name;
        if (input.TryGetProperty("children", out var parts))
            foreach (var part in parts.EnumerateArray())
                if (part.TryGetProperty("materials", out var names))
                    foreach (var name in names.EnumerateArray().Select(n => n.GetString()!).Where(n => !written.Contains(n))) yield return name;
    }

    /// <summary>The files that come with a request, each by the name it uses, or null while an agent's own are still being kept.</summary>
    ImmutableDictionary<string, KeptFile>? Files(Read read, JsonElement input, string? session, BoardItem? from)
    {
        if (brought.Remove(read.Message.Seq, out var kept)) return kept;
        var files = KeptFile.Of(read.Message.Message).DistinctBy(f => f.Name).ToImmutableDictionary(f => f.Name, StringComparer.Ordinal);
        if (session is null) return files;
        var missing = Unwritten(input).Where(name => !files.ContainsKey(name) && !Team.Holds(from, name)).Distinct(StringComparer.Ordinal).ToArray();
        if (missing.Length == 0) return files;
        // Copying never holds up what else happens to the work.
        pending.Add(BringAsync(read, session, missing, files, from));
        return null;
    }

    async Task<Brought> BringAsync(Read read, string session, string[] names, ImmutableDictionary<string, KeptFile> files, BoardItem? from)
    {
        using var until = CancellationTokenSource.CreateLinkedTokenSource(read.Ended, closing.Token);
        // Read again after a restart, the request finds the answer it already had.
        var answer = await Handle.CallAsync(new(Keep, session)
        {
            Request = true, Key = FormattableString.Invariant($"bring/{read.Message.Seq}"), Deadline = writes.Deadline,
            Body = JsonSerializer.Serialize(names, Wire),
        }, cancel: until.Token);
        answer.Attachment?.Dispose();
        var known = from is null ? "" : Team.NoFile(from, names[0]) + " ";
        if (answer.Reply?.Message is not { Kind: Done } reply) return new(read, null, known + (answer.Reply?.Message.Text ?? answer.Reason ?? "Your folder could not be read."));
        return new(read, files.SetItems(names.Zip(KeptFile.Read(reply.Body), KeyValuePair.Create)));
    }

    async Task TakeAsync(Brought arrived)
    {
        if (arrived.Read.Ended.IsCancellationRequested) return;
        if (arrived.Files is null)
        {
            await RefuseAsync(arrived.Read, arrived.Refused);
            return;
        }
        brought[arrived.Read.Message.Seq] = arrived.Files;
        inbox.Enqueue((arrived.Read, null));
    }
}
