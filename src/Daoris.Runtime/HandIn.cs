using System.Collections.Immutable;
using System.Text.Json;
using Daoris.Configuration;
using Daoris.Hal.Protocol;
using Daoris.Kernel;
using Daoris.Runtime.Protocol;

namespace Daoris.Runtime;

static class HandIn
{
    internal static Door Door(Door declared) => new(declared.Kind, DoorIs.Tool, Cell.Allow)
    {
        Description = declared.Description,
        Input = JsonSerializer.SerializeToElement(new
        {
            type = "object",
            properties = new
            {
                result = new { type = "string" },
                files = Names("The files that are part of the result, by their paths in your folder; a folder stands for all it holds."
                    + " Each is copied as it is now and stays with the result. Leave out working files."),
            },
            required = new[] { "result" },
            additionalProperties = false,
        }),
    };

    internal static object Names(string says) => new { type = "array", description = says, items = new { type = "string", minLength = 1 } };
}

public sealed partial class RuntimeService
{
    internal const string RecordedResult = "Result recorded for this turn.";
    readonly List<Task> aside = [];

    Task KeepAsync(Read read)
    {
        var m = read.Message.Message;
        if (!Table().TryGetValue(m.Subject, out var session)) return AnswerAsync(read, Refusal(m, "it names no session of the runtime's"));
        if (JsonSerializer.Deserialize<string?[]>(m.Body) is not { } names || names.Contains(null)) throw new JsonException("it lists the files to keep by their paths");
        Copying(read, "handed on", async (held, ct) =>
            KeptReply(m, [.. (await NamedAsync(read.Message, session, names!, held, ct).ConfigureAwait(false)).Select(f => f.File!)]));
        return Task.CompletedTask;
    }

    static Message KeptReply(Message request, ImmutableList<KeptFile> kept) =>
        new(RuntimeProtocol.Done, request.Subject) { Text = RecordedResult, Body = JsonSerializer.Serialize(kept, SessionFact.Wire) };

    // The folder can be cleared as soon as the session has ended, so its files are kept before the hand-back is answered. A file that cannot be
    // kept refuses it while the agent is still there to put that right. Copying never holds up the other sessions' requests.
    void Copying(Read read, string way, Func<List<IDisposable>, CancellationToken, Task<Message>> act)
    {
        _ = Aside(read, async ct =>
        {
            // What was opened for it is let go once it is answered. The loop acknowledges that too, and both in one commit would fail together.
            var held = new List<IDisposable>();
            try { await AnswerAsync(read, await ActedAsync(held, ct).ConfigureAwait(false)).ConfigureAwait(false); }
            finally { held.ForEach(h => h.Dispose()); }
        });

        async Task<Message> ActedAsync(List<IDisposable> held, CancellationToken ct)
        {
            try { return await act(held, ct).ConfigureAwait(false); }
            catch (Exception fault) when (fault is HalFault or IOException or ArgumentException)
            {
                return Refusal(read.Message.Message, $"nothing was {way}, because {fault.Message}");
            }
        }
    }

    /// <summary>Serve a request beside the loop with its take renewed, so the loop goes on with the others. The task never fails.</summary>
    Task Aside(Read read, Func<CancellationToken, Task> serve)
    {
        var renewal = Renewing(handle, read);
        var task = Task.Run(async () =>
        {
            using var renewed = renewal;
            using var until = CancellationTokenSource.CreateLinkedTokenSource(read.Ended, stop.Token);
            try
            {
                try { await serve(until.Token).ConfigureAwait(false); }
                // The next start of the runtime takes the request up again.
                catch (OperationCanceledException) when (stop.IsCancellationRequested) { await ReturnAsync(read).ConfigureAwait(false); }
                // What goes wrong costs this request, and whoever sent it hears why.
                catch (Exception e) when (e is not (OperationCanceledException or ObjectDisposedException or RecordWrites.Expired))
                {
                    await AnswerAsync(read, Refusal(read.Message.Message, e.Message)).ConfigureAwait(false);
                }
            }
            // Nobody was answered. The take ends with its renewal and the request is offered again, here or to the next start.
            catch (RecordWrites.Expired) { }
            catch (OperationCanceledException) { }
            catch (ObjectDisposedException) { }
        });
        lock (gate)
        {
            aside.RemoveAll(t => t.IsCompleted);
            aside.Add(task);
        }
        return task;
    }

    /// <summary>Copies of these paths in the session's folder, as they are now. All of them are kept or none.</summary>
    async Task<ImmutableList<KeptFile>> CopyAsync(Stored request, Session session, string[] names, bool folders, List<IDisposable> held, CancellationToken ct)
    {
        // The request names the place, so taking it up again after a restart writes the same files.
        var place = $"{session.Id}/{request.Seq.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
        var began = false;
        try
        {
            var opened = await writes.RetryAsync(() => new HalClient(handle).OpenLeaseAsync(session.Folder, writes.Deadline, cancel: ct), ct).ConfigureAwait(false);
            var folder = opened.Required();
            held.Add(folder);
            var found = new SortedSet<string>(StringComparer.Ordinal);
            foreach (var name in names) await FindAsync(name, name.TrimEnd('/')).ConfigureAwait(false);
            var kept = ImmutableList.CreateBuilder<KeptFile>();
            foreach (var path in found)
            {
                ct.ThrowIfCancellationRequested();
                var content = await folder.ReadAsync(path, ct).ConfigureAwait(false) ?? throw new IOException($"{path} is gone.");
                var at = $"{place}/{path}";
                began = true;
                await results.CreateFolderAsync(at[..at.LastIndexOf('/')]).ConfigureAwait(false);
                await results.WriteWholeAsync(at, content, ct).ConfigureAwait(false);
                kept.Add(new(path, $"{Results}/{at}", content.Length) { Type = KeptFile.Picture(content) });
            }
            return kept.ToImmutable();

            async Task FindAsync(string name, string path)
            {
                ct.ThrowIfCancellationRequested();
                if (path.Length == 0 || path.Split('/').Any(p => p is "" or "." or "..") || path.Contains(':'))
                    throw new IOException($"{name} is not a file in your folder. Copy it there first, or leave it out.");
                FileEntry? entry = null;
                for (var end = path.IndexOf('/'); ; end = path.IndexOf('/', end + 1))
                {
                    entry = await folder.StatAsync(end < 0 ? path : path[..end]).ConfigureAwait(false);
                    if (entry is null) throw new IOException($"there is no {name} in your folder.");
                    if (entry.Link) throw new IOException($"{name} is reached through a link. Copy the file itself into your folder first.");
                    if (end < 0) break;
                }
                if (!entry.Folder) { found.Add(path); return; }
                if (!folders) throw new IOException($"{name} is a folder. Name each file in it that you hand on.");
                foreach (var (inner, each) in await folder.ListAsync(path).ConfigureAwait(false))
                    if (!each.Link) { if (each.Folder) await FindAsync(name, inner).ConfigureAwait(false); else found.Add(inner); }
            }
        }
        catch (Exception fault) when (fault is HalFault or IOException or ArgumentException)
        {
            if (began) await writes.RetryAsync(() => new HalClient(handle).DeleteAsync($"{home}/{Results}/{place}", writes.Deadline, recursive: true, cancel: ct), ct).ConfigureAwait(false);
            throw;
        }
    }
}
