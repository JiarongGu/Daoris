using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Configuration;

/// <summary>The original approval survives edits and replacements of the active doors. Only the latter confer permission.</summary>
sealed record GrantCard(string Role, GrantSource Source, IReadOnlyDictionary<string, Declaration> Doors);

/// <summary>Written with each window approval. The card identifies the publication across
/// restarts. Its original place can be narrower than the scope the person chose.</summary>
sealed record GrantSource(long Card, string Subject, string? Workspace, string? Repository, string? Room)
{
    public Task PublishAsync(RecordWrites writes, Scope scope, bool inForce, CancellationToken until = default)
    {
        var evidence = new Message(ConfigurationService.Grant, Subject)
        {
            Re = Card, Key = FormattableString.Invariant($"config.grant/{Card}"),
            Attrs = Attrs.None.With("grant", scope.Name).With("inForce", inForce ? "true" : "false"),
        };
        return writes.RetryAsync(() => writes.Handle.SendAdmittedAsync(evidence), until);
    }

    public static async Task RecoverAsync(RecordWrites writes, IReadOnlyList<SettingsFile> files, CancellationToken until)
    {
        // The kernel returns an existing fact unchanged, even when later edits
        // have changed the effect. Only a missing fact takes today's reading.
        foreach (var file in files.Where(f => f.Grants))
        foreach (var (role, source, doors) in file.Cards)
        {
            until.ThrowIfCancellationRequested();
            var place = new Place(source.Workspace, source.Repository, source.Room);
            var current = Profile.Resolve(files, place, role).Doors;
            var applied = doors.All(d => current.GetValueOrDefault(d.Key) is { Cell: Cell.Allow } door
                && (d.Value.Kind, d.Value.Is) == (door.Kind, door.Is));
            await ConfigurationService.Quietly(source.PublishAsync(writes, file.Scope, applied, until), until).ConfigureAwait(false);
        }
    }
}
