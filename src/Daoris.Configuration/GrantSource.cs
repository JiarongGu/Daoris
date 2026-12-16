using Daoris.Hal.Protocol;
using Daoris.Kernel;

namespace Daoris.Configuration;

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
        foreach (var (role, block) in file.Roles)
        foreach (var group in block.Doors.GroupBy(d => d.Value.Source))
        {
            if (group.Key is not { } source) continue;
            until.ThrowIfCancellationRequested();
            var place = new Place(source.Workspace, source.Repository, source.Room);
            var current = Profile.Resolve(files, place, role).Doors;
            var applied = group.All(d => current.GetValueOrDefault(d.Key) is { Cell: Cell.Allow } door
                && d.Value.Approved == new Declaration(door.Kind, door.Is));
            await source.PublishAsync(writes, file.Scope, applied, until).ConfigureAwait(false);
        }
    }
}
