namespace Daoris.Views;

/// <summary>What the window was last sent. An open or a change that brings anything new is one step, and each row
/// remembers the step that last carried it. A page still holding a step needs only what came after it.</summary>
sealed class Picture
{
    // Rows taken away, oldest first. A page from before the oldest one still kept needs the whole place.
    const int Kept = 1000;
    readonly Queue<(string Id, long Step)> gone = [];
    readonly Dictionary<string, (Row Row, long Step)> rows = [];
    long origin, step;

    public Row? this[string id] => rows.GetValueOrDefault(id).Row;

    /// <summary>Takes the place as it stands now. Sessions stay listed in every place, so the caller names only
    /// those that changed. A row's version rises with its content.</summary>
    public ChangeMsg? Advance(IEnumerable<Row> place, IEnumerable<Row> sessions)
    {
        var next = step + 1;
        List<Row> upsert = [];
        void Put(Row row)
        {
            // Away from Home a task travels as its title. That cannot replace the whole one the page holds.
            if (this[row.Id] is { } held && row.Version <= held.Version && (row.Task is null || held.Task is not null)) return;
            rows[row.Id] = (row, next);
            upsert.Add(row);
        }
        HashSet<string> present = [];
        foreach (var row in place)
        {
            present.Add(row.Id);
            Put(row);
        }
        foreach (var row in sessions) Put(row);
        string[] remove = [.. rows.Where(r => r.Value.Row.Kind != "session" && !present.Contains(r.Key)).Select(r => r.Key)];
        foreach (var id in remove)
        {
            rows.Remove(id);
            gone.Enqueue((id, next));
        }
        while (gone.Count > Kept) origin = gone.Dequeue().Step;
        return upsert.Count == 0 && remove.Length == 0 ? null : new(step = next, upsert, remove);
    }

    /// <summary>The rows of these ids for a page that holds a step, or all of them where that step is not one of ours.</summary>
    public SnapshotMsg Open(string place, IEnumerable<string> ids, long? held)
    {
        var since = held >= origin && held <= step ? held : null;
        return new(place, step, [.. ids.Select(id => rows[id]).Where(r => since is null || r.Step > since).Select(r => r.Row)])
        {
            Since = since,
            Gone = since is null ? null : [.. gone.Where(g => g.Step > since && !rows.ContainsKey(g.Id)).Select(g => g.Id).Distinct()],
        };
    }
}
