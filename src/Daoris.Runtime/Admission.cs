namespace Daoris.Runtime;

/// <summary>The places for resident runs (note 41). Recovery reserves in record order before any life starts.
/// A reservation can reach the front while its attempt is still preparing. Only a prepared attempt receives an
/// admission, either directly when it asks or through its life when the place comes free.</summary>
sealed class Admission(int capacity, Lock gate, Func<string, object, bool> post)
{
    // The reservation belongs to the session across inbox swaps. Only an
    // attempt that has requested admission needs a notification on promotion.
    sealed record Waiting(string Id, int Attempt);
    readonly Dictionary<string, LinkedListNode<Waiting?>> places = [];
    readonly LinkedList<Waiting?> queue = [];

    public Input.Admission Admit(string id, int attempt) => new(attempt, Reserve(id, attempt: attempt));

    public bool Reserve(string id, bool wait = true, int? attempt = null)
    {
        lock (gate)
        {
            if (!places.TryGetValue(id, out var place))
            {
                var full = places.Count - queue.Count >= capacity;
                if (!wait && full) return false;
                place = new(null);
                if (full) queue.AddLast(place);
                places.Add(id, place);
            }
            if (place.List is null) return true;
            place.Value = attempt is { } number ? new(id, number) : null;
            return false;
        }
    }

    /// <summary>Give up a place, including a reservation whose prepare failed. A life still in line leaves
    /// without advancing the queue. A holder hands its place to the longest waiting life.</summary>
    public void Leave(string id)
    {
        lock (gate)
        {
            if (!places.Remove(id, out var place)) return;
            if (place.List is not null) { queue.Remove(place); return; }
            if (queue.First is not { } next) return;
            queue.RemoveFirst();
            if (next.Value is { } ready) post(ready.Id, new Input.Admission(ready.Attempt, Given: true));
        }
    }
}
