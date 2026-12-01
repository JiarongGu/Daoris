using System.Globalization;
using Daoris.Kernel.Rows;

namespace Daoris.Views;

/// <summary>One OS notice, worded in the owner's language: it names the wait by its title and never by an id, and `Opens` is the place its click opens.</summary>
public sealed record Notice(string Headline, string Body, string Opens);

/// <summary>What the desktop shows outside the window, without taking focus: an OS notice, and the taskbar's count of waits not yet shown. The desktop implements it
/// over the shell (a click on a notice brings the window forward and calls `ViewService.Go`); a host with no window has none.</summary>
public interface IOutside
{
    void Notice(Notice notice);
    void Count(int waiting, string words);
}

/// <summary>A wait the owner has not been shown: its row, the sentence the page draws as a toast (chrome, so the page words it in its own language) and the place that
/// shows it.</summary>
public sealed record Wait(string Row, Text Text, string Opens);

/// <summary>The waits on the owner not yet shown, which the page holds a toast for and the taskbar counts.</summary>
public sealed record Announced(IReadOnlyList<Wait> Waits);

/// <summary>When to announce, judged here and drawn elsewhere. A wait is new the first time it is seen waiting and again only after it ended; a new wait raises one notice,
/// and only while the window is not in front. A wait is shown when the window is in front on a place that shows it (Home shows every wait; a session shows its own);
/// until then it stands in the toasts and the count, whether it arrived in front or behind.</summary>
sealed class Announcer(Lexicon words)
{
    readonly HashSet<string> told = [];
    bool front;
    string place = "home";
    int counted;

    public void Front(bool value) => front = value;

    public void Viewing(string name) => place = name;

    /// <summary>The waits now, the notices that are new, and the count when it moved.</summary>
    public (Announced Said, IReadOnlyList<Notice> Notices, string? Count) Step(HomePlace.Chosen chosen, string lang)
    {
        told.IntersectWith(chosen.Waiting.Select(r => r.Id));   // one that ended is forgotten, so it is new when it waits again
        var unshown = new List<Wait>();
        var notices = new List<Notice>();
        foreach (var row in chosen.Waiting)
        {
            var opens = chosen.Opens.GetValueOrDefault(row.Id) ?? "home";
            var sentence = Sentence(row.Title, lang);
            if (told.Add(row.Id) && !front) notices.Add(new Notice(words.Say(Text.Of("views.announce.headline"), lang), words.Say(sentence, lang), opens));
            if (!(front && (place == "home" || place == opens))) unshown.Add(new Wait(row.Id, sentence, opens));
        }
        string? count = null;
        if (unshown.Count != counted)
        {
            counted = unshown.Count;
            count = words.Say(Text.Of("views.announce.count", new Dictionary<string, string> { ["count"] = counted.ToString(CultureInfo.InvariantCulture) }), lang);
        }
        return (new Announced(unshown), notices, count);
    }

    /// <summary>The toast's sentence around the wait's title: chrome stays chrome (one level of parts), authored is an argument, and a title that holds parts is said now.</summary>
    Text Sentence(Text title, string lang) =>
        title.Authored is { } written ? Text.Of("views.announce.waits", new Dictionary<string, string> { ["title"] = written })
        : title.Words!.Parts is null ? new Text(new Words("views.announce.waits", null, new Dictionary<string, Words> { ["title"] = title.Words }), null)
        : Text.Of("views.announce.waits", new Dictionary<string, string> { ["title"] = words.Say(title, lang) });
}
