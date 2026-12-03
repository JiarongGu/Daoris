# Part: one request, proved on the builder's ask to another repository (kernel route, slice 3)

Purpose: a builder that needs work in another repository asks for it and is told how it ended. Today its `quest` tool
publishes a quest and forgets it (`Lines/Asking.cs`): nothing comes back. This slice carries the ask on the bus's one
`Request` and one `Reply`, with no record or port of its own for it. It is the trial of the route (`comparison.md`
section 6): if a kind-specific record or port proves necessary, the slice stops and says so.

## Design

- **Kernel (`Due.cs`).** `Request` gains its `Kind` and the asking `Session` (both optional, so a check, a landing or a
  plugin's request is unchanged); its `Subject` is what is asked about and its term is its `Deadline`. `RequestEnd` is
  renamed `Reply` and gains `Evidence` (what the verdict stands on). `Bus.End` takes the evidence; `Bus.Find(kind,
  subject)` reads the one request of that kind about that subject. There is no new record: the reply is the request's
  end, in the same log. There is no separate `Ack`: the asker's receipt is the word it keeps (below).
- **Work.** `LinkAsync` and `Linked` are gone. `AskPartAsync(from, repo, title, brief, taker)` publishes a quest under the
  asking quest's ask, taken by the taker in the same write, and opens the request (`part`, the quest as subject, the
  asking session, a term of a week); the same part asked again is the one there is. `PartOf` is the check made before
  anyone is asked: the part already asked, else null, refused as a title another quest holds or as a cycle (the
  repository asked is the repository of any quest up the chain of `From`, the asker's own included). `CloseAsync` ends
  the part's request: a landed witness is `Pass` with evidence `line@tip`, a decline is `Refused` with the reason, a
  finish with nothing to land is `Pass` with no evidence; the term ends it `TimedOut` through the bus. `ReplyAsync`
  waits for the request's end and, first, ends it where its quest closed and a kill came between the two.
- **Lines.** The tool is `ask_part` (its act for the gate is `ask.part`; the agents' tool names admit no dot). It checks
  the repository, the title and the cycle, asks the gate (`ask.part`, renamed from `ask.quest`, with its statement
  word in both languages), publishes, starts the part's line itself, and returns at once. The `Called` fact keeps the
  part's quest; `LineState.OpenParts` are those not yet heard. The line waits on `ReplyAsync` for each (again after a
  restart, from its look) and keeps the reply as a `Said` word keyed `heard.part/<quest>`, as it does a `say`'s answer:
  the asker's next word, written once, whatever the order of a kill.
- **Deleted.** `LinkAsync`, `Linked`, `LinesOptions.StartQuest` and the host's wiring of it, the "lane" of the tool's
  words, the `ask.quest` act and its word (the act was `quest.publish` before slice 1; no kind of that name is left).
  The asks page keeps its lane rows (the part is a quest of the asker's ask, under its repository, with its state).

## Tests

- Kernel: a request keeps its kind and session and its reply the evidence across a restart; `Find`.
- Work: a part is a taken quest with one request, asked again is the same, its close is the reply (landed reference or
  reason); a cycle through the chain and a taken title are refused before anything is opened.
- Lines: one test proves the asker is told the landed reference, a restart in the middle loses nothing, and a cycle is
  refused.
- The flake of `M1_an_ask_becomes_a_quest...`: it read the repository (the landing proof) right after the line closed, while the copies were still returning, and the read failed beside that;
  it reads after both copies are free again (what the run still writes has ended).
