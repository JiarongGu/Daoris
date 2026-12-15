namespace Daoris.Runtime;

/// <summary>The places for resident runs (note 41). Recovery reserves in record order before any life starts.
/// A reservation can reach the front while its attempt is still preparing. Only a prepared attempt receives an
/// admission, either directly when it asks or through its life when the place comes free.</summary>
sealed class Admission(int capacity)
{
    readonly Lock gate = new();
    // The node stays with its reservation when promoted. Only a life that has
    // requested admission needs a notification, including after replacement.
    readonly Dictionary<Life, LinkedListNode<Life?>> places = [];
    readonly LinkedList<Life?> queue = [];

    public bool Reserve(Life life, bool wait = true, Life? previous = null)
    {
        lock (gate)
        {
            if (previous is not null && places.Remove(previous, out var held))
            {
                held.Value = null;
                places.Add(life, held);
                return true;
            }
            var full = places.Count - queue.Count >= capacity;
            if (!wait && full) return false;
            var place = new LinkedListNode<Life?>(null);
            if (full) queue.AddLast(place);
            places.Add(life, place);
            return true;
        }
    }

    public Input.Admission Admit(Life life)
    {
        lock (gate)
        {
            if (!places.TryGetValue(life, out var place))
            {
                Reserve(life);
                place = places[life];
            }
            place.Value = life;
            return new(life.Prepared, place.List is null);
        }
    }

    /// <summary>Give up a place, including a reservation whose prepare failed. A life still in line leaves
    /// without advancing the queue. A holder hands its place to the longest waiting life.</summary>
    public void Leave(Life life)
    {
        lock (gate)
        {
            if (!places.Remove(life, out var place)) return;
            if (place.List is not null) { queue.Remove(place); return; }
            if (queue.First is not { } next) return;
            queue.RemoveFirst();
            if (next.Value is { } ready) ready.Post(new Input.Admission(ready.Prepared, Given: true));
        }
    }
}
