namespace Daoris.Runtime;

/// <summary>The places for resident runs (note 41). Recovery reserves in record order before any life starts.
/// A reservation can reach the front while its attempt is still preparing. Only a prepared attempt receives an
/// admission, either directly when it asks or through its life when the place comes free.</summary>
sealed class Admission(int capacity)
{
    sealed class Place
    {
        public Life? RequestedBy { get; set; }
        public LinkedListNode<Place>? Waiting { get; set; }
    }

    readonly Lock gate = new();
    readonly Dictionary<Life, Place> places = [];
    readonly LinkedList<Place> queue = [];
    bool Full => places.Count - queue.Count >= capacity;

    Place Join(Life life)
    {
        var place = new Place();
        if (Full)
            place.Waiting = queue.AddLast(place);
        places.Add(life, place);
        return place;
    }

    public bool Reserve(Life life, bool wait = true)
    {
        lock (gate)
        {
            if (!wait && Full) return false;
            Join(life);
            return true;
        }
    }

    public Input.Admission Admit(Life life)
    {
        lock (gate)
        {
            var place = places.GetValueOrDefault(life) ?? Join(life);
            place.RequestedBy = life;
            return new(life.Prepared, place.Waiting is null);
        }
    }

    /// <summary>Give up a place, including a reservation whose prepare failed. A life still in line leaves
    /// without advancing the queue. A holder hands its place to the longest waiting life.</summary>
    public void Leave(Life life)
    {
        lock (gate)
        {
            if (!places.Remove(life, out var place)) return;
            if (place.Waiting is { } waiting)
            {
                queue.Remove(waiting);
                return;
            }

            if (queue.First is not { Value: var next }) return;
            queue.RemoveFirst();
            next.Waiting = null;
            if (next.RequestedBy is { } ready) ready.Post(new Input.Admission(ready.Prepared, Given: true));
        }
    }
}
