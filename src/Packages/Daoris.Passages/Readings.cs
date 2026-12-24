namespace Daoris.Passages;

/// <summary>One version of a file: when it was first seen here, and what a reading of the whole told once one stands for it.</summary>
sealed class Reading((string File, int Digits) key, FileVersion version, long seen)
{
    public (string File, int Digits) Key => key;
    public FileVersion Version => version;
    public long Seen => seen;
    public TextIndex? Index { get; set; }

    /// <summary>One reads the whole at a time. Whoever asks meanwhile then has what that one found.</summary>
    public SemaphoreSlim Turn { get; } = new(1, 1);

    /// <summary>About what it takes in memory: its names and objects, and the index.</summary>
    public long Size => 1024 + (Index?.Size ?? 0);
}

/// <summary>The readings a process keeps, the last version of each file. Once they take more than <paramref name="most"/> bytes of memory, those asked for longest ago
/// go one by one.</summary>
sealed class Readings(long most)
{
    readonly Lock gate = new();
    readonly Dictionary<(string File, int Digits), LinkedListNode<Reading>> places = [];
    readonly LinkedList<Reading> recent = [];
    long size;

    /// <summary>What is kept of this version, or a new reading of it that was first seen <paramref name="now"/>.</summary>
    public Reading Of((string File, int Digits) key, FileVersion version, long now)
    {
        lock (gate)
        {
            var last = places.TryGetValue(key, out var place) ? Forget(place) : null;
            return Add(last?.Version == version ? last : new(key, version, now));
        }
    }

    /// <summary>This index stands for the version. It is kept with the reading while that is.</summary>
    public void Keep(Reading reading, TextIndex index)
    {
        lock (gate)
        {
            var there = places.TryGetValue(reading.Key, out var place) && place.Value == reading ? Forget(place) : null;
            reading.Index = index;
            if (there is not null) Add(there);
        }
    }

    Reading Add(Reading reading)
    {
        places[reading.Key] = recent.AddFirst(reading);
        size += reading.Size;
        while (size > most && recent.Last != recent.First) Forget(recent.Last!);
        return reading;
    }

    Reading Forget(LinkedListNode<Reading> place)
    {
        recent.Remove(place);
        places.Remove(place.Value.Key);
        size -= place.Value.Size;
        return place.Value;
    }
}
