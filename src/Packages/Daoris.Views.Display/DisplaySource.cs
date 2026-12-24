using Daoris.Kernel;

namespace Daoris.Views;

/// <summary>One contribution to a window watch: the record kinds it follows, what it keeps of them, and the panel that shows it.
/// Id names its slot. It needs no service and no driver, and any kind on the record can be followed. Its functions are called one at a time, off the
/// window's threads and beside other contributions'. One that takes long delays its own panels alone, and one that does not return is stopped.</summary>
public sealed class DisplaySource
{
    DisplaySource(string id, IReadOnlyList<string> kinds, Func<Read, string?> slot, Func<DisplayFold> begin) =>
        (Id, Kinds, Slot, Begin) = (id, kinds, slot, begin);

    public string Id { get; }
    public IReadOnlyList<string> Kinds { get; }

    /// <summary>Which of its panels a record belongs to. None leaves every panel alone.</summary>
    internal Func<Read, string?> Slot { get; }

    /// <summary>A fresh fold for each slot of each watch, so a replay never meets what an earlier one kept.</summary>
    internal Func<DisplayFold> Begin { get; }

    /// <summary>Take folds each record into what is kept, in record order including replay. The same value back means nothing
    /// changed. Show makes the panel of it, only when the window needs one, and null withdraws it. Start is shared between
    /// folds, so keep it immutable. Slot gives one source a panel for each thing its records speak of, such as a session.</summary>
    public static DisplaySource Follow<T>(string id, IReadOnlyList<string> kinds, T start, Func<T, Read, T> take, Func<T, Panel?> show,
        Func<Read, string?>? slot = null) => new(id, kinds, slot ?? (static _ => ""), () => new DisplayFold<T>(start, take, show));
}

abstract class DisplayFold
{
    /// <summary>True when what is kept changed.</summary>
    internal abstract bool Take(Read read);
    internal abstract Panel? Show();
}

sealed class DisplayFold<T>(T start, Func<T, Read, T> take, Func<T, Panel?> show) : DisplayFold
{
    T held = start;

    internal override bool Take(Read read)
    {
        var prior = held;
        held = take(prior, read);
        return !EqualityComparer<T>.Default.Equals(prior, held);
    }

    internal override Panel? Show() => show(held);
}

/// <summary>Authored content for one place, or for every place when it names none. The window lists it by its title, tone and
/// summary and draws the blocks when it is opened. Target is the place it is about, which opens through the window's own
/// navigation.</summary>
public sealed record Panel(Phrase Title, params IReadOnlyList<DisplayBlock> Blocks)
{
    /// <summary>What it says while closed: one short line.</summary>
    public Phrase? Summary { get; init; }
    public Tone? Tone { get; init; }
    public string? Place { get; init; }
    public string? Target { get; init; }
    /// <summary>Why it no longer follows the record. The window sets it when the contribution failed and keeps what it last showed.</summary>
    public string? Trouble { get; init; }

    internal bool ShowsAt(string place) => Place is null || Place == place;

    public bool Equals(Panel? other) => other is not null && Title == other.Title && Summary == other.Summary && Tone == other.Tone &&
        Place == other.Place && Target == other.Target && Trouble == other.Trouble && Blocks.SequenceEqual(other.Blocks);
    public override int GetHashCode() => HashCode.Combine(Title, Summary, Place, Target, Blocks.Count);
}
