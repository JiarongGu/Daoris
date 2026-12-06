using System.Globalization;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>One OS notice, worded in root's language: it names the wait by its title and never by an id, `Opens` is the place its click opens.</summary>
public sealed record Notice(string Headline, string Body, string Opens);

/// <summary>What the desktop shows outside the window, without taking focus: an OS notice, and the taskbar's count of what waits on root. The desktop implements it
/// over the shell (a click on a notice brings the window forward and calls `ViewService.Go`); a host with no window has none.</summary>
public interface IOutside
{
    void Notice(Notice notice);
    void Count(int waiting, string words);
}

/// <summary>A wait root has not been shown: its row, the sentence the page draws as a toast (chrome, so the page words it in its own language), the place that
/// shows it and its deadline, which orders the soonest first.</summary>
public sealed record Wait(string Row, Text Text, string Opens, DateTimeOffset? Deadline = null);

/// <summary>The waits on root not yet shown, soonest first: the page draws one toast for them, which names the first and counts the rest, and the taskbar counts them.</summary>
public sealed record Announced(IReadOnlyList<Wait> Waits);

/// <summary>When to announce, judged here and drawn elsewhere. A wait is new the first time it is seen waiting and again only after it ended; a new wait raises one notice,
/// and only while the window is known to be behind (until the desktop has said, nothing is noticed), and none for a wait that began before the seen mark (root saw it before
/// the window last closed). A wait is shown when the window is in front on a place that shows it (Home shows every wait; a session shows its own), and once shown it is never a toast
/// again: until then it stands as a row of the shell and the page draws the one toast for it, whether it arrived in front or behind; a dismissal counts every wait standing as shown. The taskbar says the strip's one count.</summary>
sealed class Announcer(Lexicon words)
{
    readonly HashSet<string> told = [], shown = [];
    bool? front;   // not known until the desktop says
    string place = "home";
    int counted;

    /// <summary>Whether the window's standing changed.</summary>
    public bool Front(bool value)
    {
        var changed = front != value;
        front = value;
        return changed;
    }

    public void Viewing(string name) => place = name;

    /// <summary>Whether the desktop has said the window is behind.</summary>
    public bool Behind => front == false;

    /// <summary>Root dismissed the toast: the waits it stood for count as shown.</summary>
    public void Dismiss(IEnumerable<Wait> waits) => shown.UnionWith(waits.Select(w => w.Row));

    /// <summary>The waits not yet shown, the notices that are new, and the taskbar's count when it moved.</summary>
    public (Announced Said, IReadOnlyList<Notice> Notices, (int Waiting, string Words)? Count) Step(HomePlace.Chosen chosen, DateTimeOffset seen, string lang)
    {
        var standing = chosen.Waits.Select(r => r.Id).ToHashSet();
        told.IntersectWith(standing);   // one that ended is forgotten, so it is new when it waits again
        shown.IntersectWith(standing);
        var unshown = new List<Wait>();
        var notices = new List<Notice>();
        foreach (var row in chosen.Waits.OrderBy(r => r.Deadline ?? DateTimeOffset.MaxValue).ThenBy(HomePlace.At).ThenBy(r => r.Id, StringComparer.Ordinal))
        {
            var opens = chosen.Opens.GetValueOrDefault(row.Id) ?? "home";
            var sentence = Sentence(row.Title, lang);
            if (HomePlace.At(row) <= seen) told.Add(row.Id);
            if (front is { } inFront)
            {
                if (told.Add(row.Id) && !inFront) notices.Add(new Notice(words.Say(Text.Of("views.announce.headline"), lang), words.Say(sentence, lang), opens));
                if (inFront && (place == "home" || place == opens)) shown.Add(row.Id);
            }
            if (!shown.Contains(row.Id)) unshown.Add(new Wait(row.Id, sentence, opens, row.Deadline));
        }
        (int, string)? count = null;
        if (chosen.Owed != counted)
        {
            counted = chosen.Owed;
            count = (counted, words.Say(counted > 0 ? Text.Of("views.strip.waiting", new Dictionary<string, string> { ["count"] = counted.ToString(CultureInfo.InvariantCulture) }) : Text.Of("views.strip.nothing"), lang));
        }
        return (new Announced(unshown), notices, count);
    }

    /// <summary>The toast's sentence around the wait's title: chrome stays chrome (one level of parts), authored is an argument, and a title that holds parts is said now.</summary>
    Text Sentence(Text title, string lang) =>
        title.Authored is { } written ? Text.Of("views.announce.waits", new Dictionary<string, string> { ["title"] = written })
        : title.Words!.Parts is null ? new Text(new Words("views.announce.waits", null, new Dictionary<string, Words> { ["title"] = title.Words }), null)
        : Text.Of("views.announce.waits", new Dictionary<string, string> { ["title"] = words.Say(title, lang) });
}
