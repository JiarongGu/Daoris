namespace Daoris.Views;

/// <summary>The receiving end of the row stream. Dispatch opens, replies and changes on the
/// same queue. Keep showing the last complete place while an OPEN is in flight.</summary>
public sealed class WindowRows(Action<OpenRequest, Action<SnapshotMsg>> open)
{
    readonly SortedDictionary<long, ChangeMsg> early = [];
    readonly Dictionary<string, Row> rows = [];
    // Removing a row must retain its version until the next authoritative snapshot.
    readonly Dictionary<string, long> removed = [];
    OpenRequest? request;
    long generation;
    bool opening = true;

    public long Seq { get; private set; }
    public IReadOnlyDictionary<string, Row> Rows => rows;

    public void Open(OpenRequest place)
    {
        var mine = ++generation;
        request = place;
        opening = true;
        open(place, snapshot =>
        {
            if (mine != generation || !opening) return;
            rows.Clear();
            removed.Clear();
            foreach (var row in snapshot.Rows) rows.Add(row.Id, row);
            Seq = snapshot.Seq;
            opening = false;
            var waiting = early.Values.ToArray();
            early.Clear();
            foreach (var change in waiting) Receive(change);
        });
    }

    public void Receive(ChangeMsg change)
    {
        if (change.Seq <= Seq) return;
        if (opening)
        {
            early.TryAdd(change.Seq, change);
            return;
        }
        if (change.Seq != Seq + 1)
        {
            Open(request!);
            return;
        }
        Seq = change.Seq;
        long Version(string id) => rows.TryGetValue(id, out var prior) ? prior.Version : removed.GetValueOrDefault(id, -1);
        foreach (var row in change.Upsert)
        {
            if (row.Version <= Version(row.Id)) continue;
            removed.Remove(row.Id);
            rows[row.Id] = row;
        }
        foreach (var gone in change.Remove)
        {
            if (gone.Version <= Version(gone.Id)) continue;
            removed[gone.Id] = gone.Version;
            rows.Remove(gone.Id);
        }
    }
}
