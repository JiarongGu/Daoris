using System.Text.Json;
using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>The original approval survives edits and replacements of the active doors. Only the latter confer permission.</summary>
sealed record GrantCard(string Role, GrantSource Source, IReadOnlyDictionary<string, Declaration> Doors)
{
    public bool InForce(IReadOnlyList<SettingsFile> files)
    {
        var place = new Place(Source.Workspace, Source.Repository, Source.Room);
        var current = Profile.Resolve(files, place, Role).Doors;
        return Doors.All(d => current.GetValueOrDefault(d.Key) is { Cell: Cell.Allow } door
            && (d.Value.Kind, d.Value.Is) == (door.Kind, door.Is));
    }
}

/// <summary>Written with each window approval. The card identifies the publication across
/// restarts. Its original place can be narrower than the scope the person chose.</summary>
sealed record GrantSource(long Card, string Subject, string? Workspace, string? Repository, string? Room);

/// <summary>The grants file commits a card with its doors. Keep outstanding cards separately under the same lease
/// so replacing that file can revoke every door without losing an unpublished approval.</summary>
sealed class GrantOutbox(RecordWrites writes, ILease lease)
{
    const string Path = "grant-outbox.json";
    sealed record Entry(Scope Scope, GrantCard Card);
    readonly Dictionary<long, Entry> pending = [];
    readonly Queue<(Entry Entry, Func<bool> Applied)> ready = [];
    Task<SettingsFile[]>? recovery;
    IReadOnlyList<SettingsFile>? opening;
    Task saved = Task.CompletedTask;
    Task? publishing;
    bool added, removed;

    public Task Start(IReadOnlyList<SettingsFile> files, CancellationToken stop)
    {
        opening = files;
        return recovery = ReadAsync(stop);
    }

    // Use the grants reader for the same checks on the original subject, place and declarations.
    async Task<SettingsFile[]> ReadAsync(CancellationToken stop)
    {
        if (await lease.ReadAsync(Path, stop).ConfigureAwait(false) is not { } bytes) return [];
        using var json = JsonDocument.Parse(bytes);
        return [.. json.RootElement.EnumerateObject().Select(pair =>
        {
            var (scope, grants) = Scope.Of(pair.Name) ?? throw new JsonException(Path);
            if (!grants) throw new JsonException(Path);
            return SettingsFile.Read(pair.Value.GetRawText(), scope, grants);
        })];
    }

    // The independent copy wins even when a replacement reuses the card number. Only the loop merges the read.
    async Task MergeAsync()
    {
        if (opening is not { } files) return;
        void Recover(IEnumerable<SettingsFile> from, bool stored)
        {
            foreach (var file in from)
            foreach (var card in file.Cards)
                Enqueue(new(file.Scope, card), () => card.InForce(files), stored);
        }
        try
        {
            Recover(await recovery!.ConfigureAwait(false), stored: true);
            recovery = null;
        }
        finally
        {
            Recover(files, stored: false);
            opening = null;
        }
    }

    /// <summary>A reload that threw leaves the original card for the next start, with no reading to publish now.</summary>
    public void Add(Scope scope, GrantCard card, bool? inForce) =>
        Enqueue(new(scope, card), inForce is { } applied ? () => applied : null);

    void Enqueue(Entry entry, Func<bool>? applied, bool stored = false)
    {
        if (!pending.TryAdd(entry.Card.Source.Card, entry)) return;
        added |= !stored;
        if (applied is not null) ready.Enqueue((entry, applied));
    }

    // Only this loop changes pending. A write in progress owns its bytes, so another answer can add a card meanwhile.
    Task Save(CancellationToken stop)
    {
        added = removed = false;
        var snapshot = pending.Values.GroupBy(e => e.Scope.File(true)).ToDictionary(g => g.Key, g => new { version = 1, cards = g.Select(e => e.Card) });
        return saved = lease.WriteWholeAsync(Path, JsonSerializer.SerializeToUtf8Bytes(snapshot, Given.Wire), stop).AsTask();
    }

    /// <summary>Only a replacement can remove the original card. It needs a durable copy but never waits on publication.</summary>
    public async Task BeforeReplaceAsync(Scope scope)
    {
        await MergeAsync().ConfigureAwait(false);
        if (!pending.Values.Any(e => e.Scope == scope)) return;
        if (recovery is not null) throw new InvalidOperationException($"{Path} could not be read to preserve the pending grants");
        if (!saved.IsCompleted) await saved.ConfigureAwait(false);
        if (added || !saved.IsCompletedSuccessfully) await Save(default).ConfigureAwait(false);
    }

    public Task? Next(CancellationToken stop)
    {
        // Never overwrite an unreadable outbox. New approvals still have their original grants files.
        if (recovery is null && (added || removed && ready.Count == 0)) return Save(stop);
        if (!ready.TryPeek(out var item)) return null;
        return publishing = SendAsync(item.Entry, item.Applied, stop);
    }

    async Task SendAsync(Entry entry, Func<bool> applied, CancellationToken stop)
    {
        var source = entry.Card.Source;
        var message = new Message(ConfigurationService.Grant, source.Subject)
        {
            Re = source.Card, Key = FormattableString.Invariant($"config.grant/{source.Card}"),
            Attrs = Attrs.None.With("grant", entry.Scope.Name).With("inForce", applied() ? "true" : "false"),
        };
        await writes.RetryAsync(() => PublishAsync(message), stop).ConfigureAwait(false);
    }

    // A unit has its own commit. A failed publication cannot roll back an unrelated answer or a host join in the same batch.
    async Task PublishAsync(Message message)
    {
        using var unit = writes.Handle.BeginUnit();
        unit.Send(message);
        var sent = (await unit.CommitAsync().ConfigureAwait(false))[0];
        if (sent.Verdict != Verdict.Admitted) throw new InvalidOperationException(sent.Reason);
    }

    public async Task FinishedAsync(Task work)
    {
        if (work == recovery) await MergeAsync().ConfigureAwait(false);
        else await work.ConfigureAwait(ConfigureAwaitOptions.SuppressThrowing);
        if (work != publishing) return;
        publishing = null;
        var card = ready.Dequeue().Entry.Card.Source.Card;
        // Coalesce removals while draining. A crash before the save just resends the same key.
        if (work.IsCompletedSuccessfully) removed |= pending.Remove(card);
    }
}
