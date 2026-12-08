# The window's row contract (fixed in wave 1)

The window shows, translates and sends presses; it judges nothing (`ROADMAP.md`, "The window"). Every unit that has
something to show ships a row source at its cut-over; the views service (unit 9) merges the sources into one stream; the
page draws rows. This note fixes the shape every source and the page share. The types live in `Daoris.Kernel`
(namespace `Daoris.Kernel.Rows`), since they carry no domain word; the page's TypeScript types are generated from them at
build, so no parity test exists.

## Types

```csharp
public sealed record Words(string Key, IReadOnlyDictionary<string, string>? Args = null, IReadOnlyDictionary<string, Words>? Parts = null, IReadOnlyDictionary<string, DateTimeOffset>? Times = null);   // a catalogue key and its arguments; Times are instants an argument names, said as the reader's local time in the reader's language (a time is never formatted into Args); Parts are arguments that are themselves words (an actor), said in the reader's language in their place, in one pass with the arguments (a value that looks like a place is never filled); a part carries parts one level down (an actor its role) and those carry none, enforced at construction, so the page, Views' lexicon and the `rows` verb resolve the same way, two levels at most and one pass each
public sealed record Text(Words? Words, string? Authored);   // exactly one, enforced at construction: chrome is translated, authored content passes as written

public enum RowState { Idle, Working, Waiting, NeedsYou, Done, Failed, Off, Todo }   // Todo: a step not yet done and not yet its turn (reads "To do"); Idle: an actor or place with nothing to do

public sealed record RowAction(string Verb, Words Label, bool Confirm, bool Needs = false, Words? Tip = null, Words? Menu = null, string? Opens = null);   // a press the row offers; the page shows only these: a short label, the sentence that says what it does as its tip; Menu draws it as an item of a menu, Opens makes that item a link to a place
public sealed record Evidence(string How, DateTimeOffset AsOf, string? Tier);   // How: read, said, measured, guessed

public sealed record Row(
    string Id, string Kind, long Version,
    Text Title, Text? Detail,
    RowState State, Text? WaitsOn, DateTimeOffset? Since, DateTimeOffset? Deadline,
    IReadOnlyList<RowAction> Acts, Evidence Evidence, IReadOnlyList<string> Children,
    /* Shape, Subject, Opens, Form, Class as 13-window.md names them, and */ IReadOnlyDictionary<string, int>? Figures = null);   // Figures: numbers a place sums, never read back out of words

public abstract record RowChange;
public sealed record Upserted(Row Row) : RowChange;
public sealed record Removed(string Id, long Version) : RowChange;   // above every version the row had
public sealed record Settled : RowChange;   // once, after the snapshot: the source stands, with rows or none

public sealed record Press(string RowId, string Verb, JsonElement? Payload, long? Version = null, Actor? By = null);   // Version: the one the presser saw; By: the actor of the channel it came through, which Views sets from the seat (the page never names it)
public sealed record Answer(Row? Row, Words? Refusal);   // exactly one, enforced at construction

public interface IRowSource
{
    string Kind { get; }
    IAsyncEnumerable<RowChange> Watch(CancellationToken ct);   // a snapshot as Upserted rows, then Settled, then changes
    Task<Answer> PressAsync(Press press, CancellationToken ct);
}
```

## Rules

- **Judged before it leaves.** `State`, `WaitsOn`, `Since` and `Deadline` are computed by the source from its facts; the
  page never groups, sorts by rule, counts, or derives a word from another field. Order is the order `Children` gives,
  or the source's order for top-level rows of a kind.
- **Versions only rise.** The page replaces a row when a higher version arrives and ignores a lower one. A source keeps the
  highest version each id has had, a removal's included, so a row that comes back is above all of them.
- **One feed publishes.** Drivers' accounts and front desk, Copies' copies, Delivery's runs, Sessions' lines, Work's kinds,
  the Host's composers, set-up and stalled subjects, Views' preferences, the plugins' own and served rows, and the Map's
  dependencies all publish through the kernel's `RowFeed`. The references census
  is red on a row change made or channelled anywhere else in the units' production code. A source builds its rows and answers
  its presses, and the feed does the rest, once for every unit: the watchers (a snapshot, then each change), the refresh
  that compares each built row with the one last sent by its content (its version aside) and sends it again only where
  that changed or its build's own version rose, at a version above every one its id had and never below its build's, a
  first sight at the clock the source gives it, and the removal of a row the build no longer holds. A row the same as
  the last sent is never sent again, so nothing waits on a send that changed nothing. Its one lock holds every call, a
  build included, and a source takes it around its own state where a build reads that state or a press must be judged and
  done at one moment. A source whose reading is slow (a copy's git) or whose rows come in answers (a plugin's) hands them
  to `Apply`, with what it compares where that differs: less where a row says when it was read or asked (a plugin's
  rows; a row nothing else changed keeps the reading that saw it change), more where its version must move with something
  it does not show (the plan an Apply row applies, the digest switching a plugin on grants). The Kernel's ceiling (2,090 /
  1,400, `tools/units.json`) is the measured lines since it holds this feed, which eight units' sources each repeated before.
- **Acts are the only buttons.** A press names a verb the row offered; anything else is refused with its words.
- **No machine path, credential or account secret in any field.** A shared host may relay rows; a row is safe to show
  anyone root shows the window to. A folder is root’s to open, so a row names the slot or the repository and offers the act `open-folder`, which the
  desktop answers by opening the folder it reads from its own records. The one exception is what root decides on: the evidence under their card (Work's
  `evidence` row) shows what an agent asked to run as it wrote it, decoded but never prettier than the truth (the tool, a shell's command or the script of a shell argv, then each other argument as `name: value`, never the agent's JSON escapes; a control, format, line- or paragraph-separator character and anything beyond ASCII in a command reads `{XXXX}`, and its caption counts its lines: Lines' `Patterns.Readable`), whole up to 64 Ki characters, with only the line's copy rewritten to a path relative to it
  and the user's home to `~` (`CopyPaths.Scrubbed`, in Copies: the one rewrite, which a gate's output, the red that relays it to the builder and a builder's `say` share); any other path it names stands. Rows never leave the desktop (a shared host exchanges records, not rows), and
  no token reaches that evidence: a plugin's token is behind its wall, given through its own row and kept in its data folder, and Daoris writes no
  part of a plugin row's press payload into a row (D390). A field marked confidential is never shown back.
- **A form says how it is drawn.** `FormSpec` carries what the page needs, never the page reading a row's kind: `Confidential` masks the field, and
  `Titled` draws the row's title over the field where the title is the one name of what it is for (a plugin's own form rows set it).
  `Fields` gives a composer any additional named inputs in order. Each has its label, and a pick names its choices as child row IDs.
  An accepted press may carry a `Notice` with the words of its outcome.
- **An act says how it is drawn.** An act with a `Menu` is an item of one menu button so labelled, which the row's acts of the same menu (by its key)
  share in their order; a `Form` of the row is
  drawn, labelled, at the head of each menu of a card; an act with an `Opens` is a link to that place (its menu item goes there; the palette never offers one as a press); the page never reads a row's kind or a verb's name to decide it. Choosing an item from the opened menu is its press, a held act's
  included: opening the menu and choosing is the deliberate gesture a hold stands for. Enter or Space opens the menu (a held key once) and the focus goes to its
  list, the arrows move among its items, Enter chooses one, Esc closes it and gives the focus back to its button, Tab closes it; each heading is a labelled group,
  and an item keeps its label, its tip its description. It opens over the window, so no card or scroller cuts it.
- **Evidence is honest.** `How` says whether the value was read from the agent, said by it, measured here or guessed;
  `AsOf` is when; `Tier` is the model tier that ran, where a model ran.
- **No id is a row's text.** A role, a place, an outcome, a session's end and an unreported tier are catalogue words (`Wording.Role`, `Wording.Place`,
  `Outcome.Worded`, `lines.end.*`, `work.answer.detail.untold`), never the id or enum name, and an unreported tier is stored as none, never a word; a line is named by its repository and a copy's folder by what holds it, never their ids.
- **Words are keys.** Every `Words.Key` exists in the English and Chinese catalogues (`src/Daoris.Page/locales/`, made in
  wave 4; until then each unit keeps its keys in `<unit>/Words.json` and the census checks both languages).

## The first source: accounts (the pilot's cut-over)

Kind `account`; one row per account. Title: the provider's own words (`agents.account.title`, never a name; the name the card shows is the child row `<account>/name`). Detail: the agent and the plan word.
State: Ready → Idle; Spend capped → NeedsYou (the workspace's cap is reached); Near limit → Idle with `Detail` saying the share; Limited → Waiting with `Deadline` = reset; Signed out → NeedsYou; Off → Off; Extra billing → NeedsYou; Unclear → Waiting with no
deadline. Acts include `switch-on` / `switch-off`, `read-usage`, `read-all` and `allow-extra` / `forbid-extra` with confirmation.
Children show the name, identity, plan, usage windows, the balance rows (`balance`: extra usage or credits, shown only for a non-zero balance, a spend limit or unlimited; `prepaid`: one per entry) and one age for the reading. A window past its
reset reads free. `reading` and `read-failed` describe the current or last attempt. Figures include `rank`, `used` (the
fullest live quota window, percent), `at` and `next` where a limit would move work to that account.
Evidence follows the latest live window, balance observation or sign-in. An account with none is `guessed` as of its addition.
A press on a vanished account, or on a verb the row no longer offers, is a refusal with words and never an exception. A refresh
never runs inside the writer's call; one that fails is logged, and the timer goes on.
