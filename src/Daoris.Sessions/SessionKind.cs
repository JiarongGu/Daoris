using Daoris.Drivers;
using Daoris.Copies;
using Daoris.Kernel;
using Daoris.Work;

namespace Daoris.Sessions;

/// <summary>What differs between a builder's session and a standing one, made once when the session is made and consulted wherever the two part ways (one record of differences, as one client consults a
/// dialect, never a branch on the kind at each place). Derived, never stored: the one persisted mark is `Started.Standing`, which a restart reads to skip a standing log.</summary>
internal sealed record SessionKind(
    string Role, Func<Session, string> Folder, Func<Session, Actor, IReadOnlyList<Tool>> Tools, Func<string> Brief,
    Func<Session, (string Name, string Email)?> CommitAs, RepoId? Repo, Func<string, Seat?> Seat, Func<string> Place, Func<Actor, string> CardName,
    bool OpensAtLook, bool AsksOfParts, bool ExitsWithWork, bool TakesAdmission, bool KeepsEveryMessage, bool TellsPlace, Func<Session, SessionDelivery>? Delivery)
{
    /// <summary>A builder's session: cast to `builder`, working in its copy (read live: a copy taken again may sit at another path), briefed by its ask, committing as the repository, opened at a look, asking other repositories' parts, ended with its Work session,
    /// seated and asked at its repository's place, queued for the machine, and holding the delivery half.</summary>
    internal static SessionKind Builder(SessionManager manager, string id, SessionWords opened, CopyLease copy) => new(
        CastRoles.Builder, session => session.Delivered.CopyPath, (session, actor) => session.BuilderTools(actor), () => Daoris.Sessions.Brief.Standing(id, opened.Title), session => CommitIdentity.In(session.Delivered.CopyPath), copy.Repo,
        role => manager.Options.Seats.Of(role, copy.Repo), () => manager.Options.Seats.PlaceOf(copy.Repo), _ => $"Line {id}'s builder",
        OpensAtLook: true, AsksOfParts: true, ExitsWithWork: true, TakesAdmission: true, KeepsEveryMessage: false, TellsPlace: false, Delivery: session => new SessionDelivery(session, manager, id, copy));

    /// <summary>A standing session: its owner's role, folder, tools and brief; no commit, repository or delivery; opened at its first word, never exited; seated and asked at the machine, never queued for it;
    /// every message kept.</summary>
    internal static SessionKind Of(StandingSession spec, SessionManagerOptions options) => new(
        spec.Role, _ => spec.Folder, (_, actor) => spec.Tools(actor), spec.Brief, _ => null, null, options.MachineSeat, () => "machine", asker => $"The Daoris {asker.Role}",
        OpensAtLook: false, AsksOfParts: false, ExitsWithWork: false, TakesAdmission: false, KeepsEveryMessage: true, TellsPlace: true, Delivery: null);
}
