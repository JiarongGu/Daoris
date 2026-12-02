# The bus, plugins and agents' talk (D387)

Purpose: one mechanism by which a fact wakes the work it makes due, an obligation always ends, a plugin extends the product
from outside the Host, and agents ask one another, every producer an actor the core minted (D380). Designed from the old
designs (D356, D64 and its siblings, FOUNDATION1, the event hook and channel designs, the fabric events, co-working, the
cross-agent brainstorm, the session lifecycle) by Fable and Sol; their answers and the old designs' table are kept in the
steward's scratch. Budget about 2,000 production lines across the Kernel, a new `Daoris.Plugins` unit and the wiring.

## The bus (Kernel)

- **Envelope.** A fact appended to a unit's `FactLog` carries `kind` (`name@version`), `subject`, `actor`, `causes` and
  `correlation` (the first cause's correlation, read from its pointer; a fact with no cause is its own). The unit's log stays the
  truth. A question's facts each cite the one before (or the bus fact that caused them), and the requests and timers opened for it
  cite the fact that put it there, so a question is one correlation: its `asked` fact's.
- **Journal.** `bus/journal.jsonl`, one pointer per fact (`n, unit, stream, seq, kind, subject, actor, correlation`), ids and
  codes only, written after the fact by the host holding the lock and repaired at start from the logs. One order, one cursor.
- **Router.** A subscriber is a name, a set of kinds and a durable cursor; delivery in memory, serial per subject, parallel
  across subjects; the cursor is written after the handler returns. A handler re-reads its subject's facts; the pointer is a
  hint. A consuming fact keyed by its cause is the receipt, so a second delivery decides the same. A handler that throws, or runs
  past two minutes, parks its subject alone: logged with the subject and why, listed (`Bus.Parked`, drawn by the Host as one `stalled`
  row per subject), what follows on that subject held, and delivered again in order by a bus timer a minute later, then every five.
- **Requests.** `request { answerer: actor | role, deadline, subject }`, answered by one of the five outcomes; at its deadline
  the bus writes `TimedOut`, and Work's chain names who is next. Every wait names a request or a timer, and may also name a
  fact about its subject that ends it sooner (an asker waits on `question.answered` and the question's deadline).
- **Timers.** Due times are facts in one file (`bus/due.jsonl`, a request's deadline among them); one waiter sleeps to the
  earliest, a minute at most (a clock that jumped or a machine that slept is read again within one), and an item it cannot read
  or act on is logged and passed over; deadlines, retries (1, 2, 4, 8, 16 minutes) and account resets are timers. A unit wakes a subject
  through one timer (`Wake`): a pending one due sooner stands, a later one is cancelled for the new time, and a restart finds the one there is,
  so no subject gathers a chain of them.
- **Growth.** An append reads only its log's tail for the next sequence, and `due.jsonl` is folded once in memory and carried
  forward; compacting the journal and `due.jsonl` is later.
- **Outside effects.** Intended under a key before sending, closed by an observed receipt; uncertain is reconciled by asking.
- **Readers.** The window reads rows; local programs read `events --after <n> --once` on the anonymous pipe.

## Plugins (`Daoris.Plugins`, referencing the Kernel only)

A folder with `plugin.json`: `id` (lower-case letters, digits and `-`; never `held` or `emitted`, the unit's own folders beside the
plugins', its processes' records and what they emit), `version`, `wire` (an integer; this build speaks 1), the
`command` that starts it where it speaks, and its sections (`agents`, `servers`, `tools`, `routes`, `subscribes`, `rows`, and how it signs
in: `secrets`, each `{ name, for }`, and `cli`, each a host CLI's name), all read before anything runs: a part it does not know, a wire it
does not speak, an entry with no plain name, a secret that does not say what it is for, a section its own process
serves (`tools`, `routes`, `subscribes`, `rows`) with no command, or a command whose program lies outside its own folder is refused
with its reason, and nothing is installed. Its surface is the command and each entry with its declaration (`routes/land`); a grant
names the surface's digest.

- **Install and grants.** `plugin add <folder>` is the seat's, and the unit refuses any actor but the owner whatever the channel: the
  folder is copied to the home's `plugins/<id>/app` (whole beside it first, then swapped in, so a copy that fails leaves what was
  installed; a link or junction in it is never followed), its source recorded, the surface it declares granted, and it starts off; the
  seat shows what it declares (the command, each section's entries with their declarations) and the digest. `plugin on <id> <digest>`
  switches it on with the digest the owner was shown (`plugin on <id>` shows it again), its row's act with the row the owner read (the
  row names what it declares, and a press carries its version); `plugin off <id>` (or the row's act) switches it off; all the owner's
  alone. `plugin update <id>` reads the source again: the same
  surface is installed at once; a changed one changes nothing and shows its change (`+`, `-`, `~` per entry) with its digest, which
  `plugin accept <id> <digest>` installs (refused where the source changed since). A plugin runs only while the surface installed is
  the one granted. `plugins/<id>/data` is its own and survives every update. A plugin is a row of kind `plugin`, in the Studio's
  Plugins section.
- **The process and the wire.** A plugin that speaks runs beside the Host on the Kernel's one line peer (`LinePeer`: JSON-RPC lines
  over stdio, moved out of the ACP door, which speaks it too), wire 1: `deliver` to it (a request with its id, the key it
  performs under (a route's), its kind and body, and the actor that asked; or a fact it subscribes to, as its journal pointer: ids and codes only),
  `answer { request, outcome, words }` (and `rows` where it answers `rows.read@1`) and `emit { kind, subject }` from it, and its one request, `secret.read@1 { name }`, answered by its id (slice S). Each start mints a `Plugin` actor of a family of its own (scope
  `plugin:<id>`): what it emits is that actor's, its kind prefixed `<id>/` by the Host (never a core kind; a kind with a `/` is
  refused), and it ends only the requests delivered to it. It is started when something is due to it and ended after five minutes
  with nothing open or delivered (a request the bus ended, at its deadline or otherwise, is no longer open); its end, a crash among
  them, ends what it had open `Broken`, and a start ends `Broken` what a host before it left open to a plugin. Its environment is
  made, never inherited: what starts a program (`SystemRoot`, `PATH`, `PATHEXT`, `ComSpec`), `TEMP` and `TMP` inside its data
  folder, and its own names (`DAORIS_PLUGIN_ID`, `DAORIS_PLUGIN_DATA`, `DAORIS_PLUGIN_WIRE`), so no key, token or home of the Host's
  reaches it; a plugin whose granted surface names a host CLI in `cli` also gets the profile that CLI finds the owner's own login by
  (`USERPROFILE`, `HOMEDRIVE`, `HOMEPATH`, `APPDATA`, `LOCALAPPDATA`, `HOME` where set). The program its command starts is a file of its app folder (a relative path is resolved there, never in its data
  folder or the Host's) or a path the manifest declares absolute, which the owner saw in its surface; `${plugin}` and `${data}` in its
  command are its app and data folders, and a program in its data folder is refused, so nothing it wrote there runs as it.
- **A bounded wire.** Frames to a plugin wait in a queue of its own (256) that one writer drains, each write within 30 seconds; a line
  from it, on either stream, is at most 1 MiB; it emits, and writes lines to the Host's log, at most 200 times a second. Past any of
  these it is ended `Broken`, so a plugin that stops reading or floods never holds the Host; its subscription's handler starts it and
  queues on a task of its own, which the bus's bound applies to. A frame the Host cannot act on is logged and passed over, and the wire reads on.
- **Routes.** `IRoutes` (a Kernel port) asks `<plugin>/<route>` as a bus request (answerer `plugin:<id>`, a deadline of five
  minutes) with the repository, branch, line and commit, under the key `<run>/<commit>`, the same for every ask about that
  candidate, and the address of the repository's push remote (`remote`, read by Copies with any user, password or token, query and
  fragment left out; a remote that is a path on this machine, none, or one that keeps an `@` it cannot tell apart is a block that says
  so, never a guess): `route.perform@1` performs the landing under it (opens the pull request, or finds the one opened under it), and
  `route.state@1` says what became of it (a pass where it stands open or merged, the merge commit in its words; refused where it was
  abandoned, and only then; red where nothing was done; a state the plugin cannot read, its sign-in refused or its host unreachable,
  is broken). A repository that declares `delivery.route` lands through it (`04-delivery.md`): the perform is written as intended
  before it is sent, an uncertain one is reconciled by asking its state before any new attempt, a state that says nothing was done
  performs again at the next recheck, never at once, its state is asked at every recheck until the line holds the candidate (a merge
  it names is a hint; each recheck first fetches the line from `origin`, fast-forward only), an abandoned one ends the wait in the
  supervisor's decision while the recheck still reads the line, and `Landed` is written only where Copies finds the candidate on the
  line, never on the route's word.
- **Subscriptions.** A switched-on plugin's `subscribes` are kind names, read through a subscriber of its own (`plugin.<id>`) from
  its durable cursor; a delivery is a wake, never evidence.
- **Rows.** A switched-on plugin's `rows` entries are asked `rows.read@1` (answerer `plugin:<id>`, subject `plugin/<id>`, a minute), and the `rows` its answer
  carries are served through Views (the Studio's, `13-window.md`, bounded and refused whole past the bounds); a press on one is a `rows.press@1` request asked as the
  presser, with the row's own id and the verb.
- **Read and granted, served later:** `agents`, `servers` and `tools`. The two pull-request plugins become routes (`plugins/daoris-<host>/`
  at the repository's root, each a unit of its own, TypeScript run by the toolchain's Node, D388); the event
  relay ends; the in-app browser waits for a desktop browser window.

What the owner settled for plugins:

- A plugin's sign-in comes from slice S (D388, D389), in one of two ways: a secret the owner enters in the window through a masked field,
  handed only to a plugin whose manifest's `secrets` asks for it and which the owner granted; or a host CLI's own login (`gh`,
  `az`) that the manifest declares and the owner grants, which gives the plugin's process the profile variables that CLI needs. Never
  to an agent; a plugin keeps no copy of its own, and a sign-in refused by its host is said on that plugin's row.
- Daoris holds no knowledge of any particular plugin: everything a plugin offers is contributed through its manifest, and a missing
  capability extends the plugin framework, never a special case in the core.
- Daoris's own plugins are named `daoris-<name>` (`daoris-azure-devops`: the whole host integration, not only pull requests).
- For a workspace whose work is released (the work workspace), an ask is complete only when every repository's release has succeeded
  in the ask's order (schema owner, then API, then UI); a merged pull request is not done. Production release targets are confirmed
  with the owner before they are declared.

## Agents' talk (Work, Lines, Agents)

`ask { role, words }` is a request to a role; `say { words }` is a word. Roles that answer: `helper` (read-only, once),
`reader` (reviews), `panel` (a brainstorm: a holder of each agent kind cast to the panel answers the same words on its own as a
list of idea, reason, effort, risk and reversible; the supervisor's holder synthesises, ranks and marks the hard to reverse
unverified; one round). A builder may also publish a linked quest for another repository (`quest { repository, title, brief }`,
judged as `quest.publish`). Holders get no tools. An answer counts from another family. A thread is the read of an ask's
correlation, drawn as story rows.

## Slices

1. **The bus's core and the first path off polling.** Envelope, journal, router, timers and requests in the Kernel; a builder's
   ask to a role's holder travels as a request, Work's 250 ms polling of holders and answers deleted on that path. Proofs: a
   kill between a fact and its journal line is repaired; delivery is serial per subject and parallel across, and a fact whose
   handler had not returned comes again after a restart; a kill before a due time keeps it; an unanswered request ends
   `TimedOut` and moves up the chain (a holder's turn: the casting's `turnMinutes`, 30 unless it says, never past the question's
   deadline); a wait with neither a request nor a timer is refused; an answer given while nobody waits is never lost: asking again with the same
   asker, role, place and subject returns the same question, answered or not, until its asker writes `question.taken` (the
   receipt) once it has acted on the answer, so a look cancelled mid-wait or a restart reads the answer it missed (Delivery's,
   Intake's and Lines' asks take what they read; a supervision ask reads none, so the next one takes the last unread); a
   question's deadline and vacancy are timers, and a holder cast while a question is vacant takes it through a watch on
   `casting.json` (a touch, or an error of the watch, is one read on a bus timer two seconds later, read again a few times while
   the file cannot be read).
2. **Delivery and Lines off the look**, one obligation at a time; the Host's periodic look deleted with its last duty. Proofs: no look awaits a
   holder: Delivery's holder asks and its landing-conflict decision are work-unit questions the run waits on as facts, its act returning at
   once and the answer waking the run, so no stage bound cancels them and Lines never waits behind Delivery; the run's own fact names the
   question and is written before `question.taken`, so a kill between taking an answer and recording it loses nothing; a question is about
   one candidate (Delivery's) or one transient episode (Lines'), so a yes to one never passes the next, and the asker takes the one a new
   candidate, a turn that ended well or the end superseded, which withdraws it unanswered; a holder's question is asked whoever holds the
   role, its vacancy carrying it to the owner, never re-asked on a timer; the ask press returns at once, the intake's question keyed by the
   ask, its answer publishing the quests once (an answer heard again publishes nothing more) and its deadline falling back to one quest for
   the named repository, its receipt written by the actor that asked; the quests' lines start outside the bus's handler for the host's
   life, a start heard again is the line there is, and a quest the lines took whose line never began goes on at the next start; after five
   transient tries the build supervisor's answer is read (yes: another round; no or `TimedOut`: the owner), and a word said after them tries
   at once; Lines' retries, waits on an account's reset (a parked line opens at it, an account's change wakes the lines that wait on one, no
   recheck polls), tries after a failed open and a fault's look again (1, 4, 16 minutes, then every 16) are bus timers that a restart
   keeps, their due times read where the bus keeps them; a subject whose subscriber throws is one `stalled` row through the views. A run's
   other wakes (a submitted candidate, a broken answer's retry, a block looked at again) are its bus timers, one per run, which a restart
   finds rather than adds to; a run's act runs for the unit's life whoever woke it, and a cancellation that is not the unit's end is a block
   looked at again; the start judges each open run and line once.
3. **Plugins**: the unit, the manifest, install and grants, the process and wire, a stub plugin answering `route.perform` and
   subscribing, and Delivery's landing through a declared route. Proofs: a manifest that does not read is refused with its reason
   and nothing is installed; a plugin is off until the owner switches it on, and an agent's add or switch is refused; a changed
   surface is shown and not granted until the owner accepts its digest; the stub (the test assembly run as `stub <mode>`) answers a
   route request as a `Plugin` actor of a family of its own and hears a public kind; its crash ends its open request `Broken`; it
   cannot emit a core kind (its `delivery.wake@1` is journaled as `stub/delivery.wake@1`, its own actor's, whatever actor it names)
   nor end a request it was never sent; its data folder survives an update; Delivery lands through a route only where Copies finds
   the candidate on the line. After the first review: a start while its row is read neither hangs nor shows it idle; a variable of the
   Host's never reaches it; one that stops reading, writes a line without end or floods is ended `Broken` while the Host serves on; a
   frame the Host cannot act on is passed over; a request timed out lets its idle end come; a start ends `Broken` what an earlier host
   left open, and the ask again is answered; a host that died between a perform and its answer asks the key's state and never performs
   twice; the seat shows what a plugin declares and switches it on only with the digest shown, its row only as it was read; a relative
   command starts the program of its app folder, never one it wrote into its data; an install follows no link and keeps the installed
   app until the new copy is whole; the unit's own folder names are no plugin's id. Then the pull-request route for real, in four
   slices (D388):
   - **P1, the core's side** (Delivery, Copies, Kernel). Proofs: a run whose perform passed and whose line does not hold the
     candidate asks `route.state@1` under the same key at each recheck, once a round after 1, 4 and 16 minutes, then every 16, and
     open, merged (a hint: only Copies' proof lands it), broken (a sign-in refused among them) and timed out all leave it waiting; a pull
     request merged on its host is seen, since each recheck fetches the line from `origin` before reading the proof, fast-forward only,
     and a line here that diverged is never moved and is said as a `git` block; a route that refuses every perform and whose state says
     nothing was done is performed again only at each recheck; an abandoned state (refused) ends the wait in the supervisor's decision,
     whose yes sends the builder back and whose no stops the run with the route's words, the route is not asked again, the run's row
     needs the owner with the route's words, and its recheck still reads the line, so a change merged by hand lands it and withdraws the
     question; the call carries the push remote's address with its user-info, query and fragment left out, and Copies refuses, saying
     why, a repository with none, one that is a path on this machine (a `git` block, nothing pushed or performed) or one that keeps an
     `@`; every red Delivery writes reaches the builder (a gate's on the merge result, a landing conflict's, a decision's yes), Lines
     reading the run's `Red` facts alone; the stub answers a state apart from a perform under the same key.
   - **S, the sign-in** (built, D389), both of its ways. The store is a unit of its own (`Daoris.Secrets`) behind the Kernel's `ISecrets`
     (`Read`, and `Named`, the one rule a secret's name keeps: letters, digits, `-`, `_` and `.`): each name with its value and when it was
     set, in one file of the home (`secrets/secrets.bin`) encrypted at rest with DPAPI (CurrentUser), written whole beside it, flushed to
     the disk and moved over it. A store that will not read (cut short, another user's) stops nothing: the Host starts, every read finds
     no value (a plugin that asks is refused, saying it is not set or the store will not read), nothing writes over it, and the Secrets
     section is one row that says so in the catalogue's words with *Start over* (held, the owner's), which sets the file aside beside it
     (`secrets.bin.<when>.unread`), deletes nothing, and starts an empty store. The owner keeps a secret in the Studio's Secrets section
     (its side links it, as it links the accounts and the repositories) through a form whose value is a masked field (`FormSpec.Secret`:
     drawn hidden, which the browser's own eye shows to the owner typing, never echoed, emptied once sent, however the send ends; the
     name is trimmed, the value kept as typed); a secret's row is a small form that says only its name, when it was set (the row's
     `Since`, drawn in the reader's own time) and what it is granted to, whose masked field replaces the value, and *Forget* (held) takes
     it from the store; replace and forget are a secret's own row's alone, every press is the owner's alone, and no command-line verb
     takes a value. A plugin's manifest asks for one by `secrets: [{ name, for }]` (in the digest, a name the store could keep, and its
     row says "it reads the secret github-token (opening pull requests)"); what a secret is granted to is read from the plugins switched
     on with the surface granted, the one record of the owner's grant. The plugin asks `secret.read@1 { name }` over its stdio and is
     answered by the request's id, with the value or a refusal that says why (not asked for in its granted surface, or not set or the
     store will not read); never in its arguments, environment or the journal. A secret kept, replaced or forgotten ends each running
     plugin whose granted surface names it, which asks again at its next start. The plugins unit knows, in memory alone, each value it
     handed out and, at a plugin's start, each value its granted surface names (so a copy it kept is caught too), in every form it may be
     echoed in: as it is, URI-escaped (as .NET and as `encodeURIComponent` write it), JSON-escaped (as `JSON.stringify` and as .NET write
     it), and in base64 at each of the three byte offsets it can start at (`base64("user:" + value)` among them), cut to the six or more
     characters the value alone decides. It scrubs each to the marker `[secret <name>]` from whatever the plugin sends as free text (its
     answers' words, its rows, the subjects it emits, a method it names, its error stream, the line peer's log) before anything reads it,
     and masks a value cut across the end of one line of its error stream and the start of the next where each part is four characters
     or more. What the wire matches (a request's id, an outcome, a key, a kind, a secret's name) is never scrubbed, so a short value
     cannot break it. Not caught: a value cut into smaller pieces, across more lines or across a frame's fields, encoded another way, or
     named as a fact's kind; the scrub is the wall's guard against an echo, never against a plugin that means to leak what it holds.
     Copies cuts the user-info of any address in its refusals' words, git's among them, where it makes each refusal. Or `cli: ["gh"]`
     (or `az`), in the digest too, gives that plugin's made environment the profile the CLI finds the owner's login by, and nothing else
     of the Host's. An agent's environment is the Host's (`LaunchEnvironment`), which never holds a secret. Proofs: a secret set through
     the masked form is kept encrypted and kept across a start, its row says only its name, when and to what it is granted (the Host's
     own composition names the plugin switched on); a name is the store's and a value is needed and kept as typed; replace and forget
     are the owner's alone, on a secret's own row, and each change ends the running plugin that names it; a store of three bytes is one
     row whose *Start over* sets it aside, and the plugins built over it as the Host builds them start; a secret with no purpose, or
     whose name the store could not keep, is refused; secrets and `cli` change the digest and the row names them; a `cli` grant gives
     the profile, none withholds it; a refusal from git that quotes an address keeps no user-info; a value is scrubbed in every form
     above from a plugin's answer, error stream (cut across two lines among it), method and what it emits, whether handed now or kept from
     before, and a short value (`rq-`, `Pass`) leaves the wire reading; and the sweep: a known secret set through the window's press
     channel, a stub plugin granted it that echoes it in its rows, its route's answers, what it emits and its error stream, and a stub
     agent's line beside it that lands through that route, so the route's words reach the supervisor's prompt, after which no form of the
     value is in any file under the scratch folder (the store's encrypted), row, log, journal line, agent environment or prompt, and a
     secret it was not granted is refused it with why. Not built: a sign-in its host refused said on the plugin's row (P2, with the
     first plugin that meets one); a plugin's own tools served to agents (slice T).
   - **P2, `plugins/daoris-github`**: TypeScript run by the toolchain's Node, no build step and no packages; wire 1, perform (find or
     open the pull request from the pushed branch, keyed by `<run>/<commit>`) and state under the key; its token from S, a refused
     one said; tests with `node --test` against a fake GitHub in the test itself, run by the checks. The old work wire (`apiVersion`,
     `hooks` on `work/perform` and `work/state`, `steps`), its token file and `DAORIS_HOST_TOKEN` end.
   - **P3, `plugins/daoris-azure-devops`**: its pull-request core alone (find or open by key, state, a refused token) against a
     fake server; release stages, auto-complete and the browser stand-in are not in it.
4. **The panel and the linked quest** (a plugin's rows in the Studio are built: window slice 14). The builder's `ask` with role `panel`
   puts its words to every `panel` row cast at the line's place, one holder an agent kind (of one kind's rows the narrowest), as one
   question each standing at that row alone: a holder that cannot start, is refused or times out answers its question with why and never
   moves it up its line. One round has one deadline (the casting's turn, never past two thirds of the time left to the asker's deadline),
   and the synthesis has until the asker's deadline. A holder of a round (and only of a round: a role's question to a panel row is
   answered as any holder's) is told the form: `YES` and one JSON list of at most 8 `{idea, reason, effort, risk, reversible}`; a list
   that does not read is its question's `Broken` answer in the holder's own words, never guessed at, and why it does not read is said to
   the builder. The holders that answered nothing usable are left out and counted ("2 of 3 answered", each reason said). The proposals,
   numbered P1..Pn across the lists in turn and named by no maker, go to the supervisor role's holder with the rules (every id once in a
   group or left out with a reason, ranked, the hard to reverse marked unverified); its words are the builder's answer, and an id it never
   names is said after them (the call's row keeps the synthesiser's own words alone). With nobody holding the supervisor, or its answer not
   a yes, the builder reads the numbered list marked "not synthesised"; with nothing listed no synthesis is asked; with no panel cast the
   builder reads "no panel is cast here" at once, nothing is asked, and the call is `Refused` with that reason. A round, or any ask of the
   builder's, given up withdraws the questions it left open. The round is one call on the rail's Calls card, every question's request
   under it. The panel is cast as a row an agent (set-up and the desk replace only the row of the agent they cast), and Settings never
   offers it as a class of the risk policy. The builder's `quest {repository, title, brief}` names a repository the home knows, not the
   line's own, and a title no other quest has (each checked before anyone is asked; refused, the call is `Refused` with its reason); it is
   judged `quest.publish` (the seed classes it to the `supervisor` role: agents review agents, and a home's policy may make it the
   owner's), its actor the builder; a yes, or a pass, publishes it under the line's own ask, its brief carrying the ask's requirements, and
   taken for the lines in the same fact, so the start port starts its line now and a host that ends first starts it at its next start. Its
   correlation is its ask (a lane of the ask, as the intake's quests are); a correlation of the bus across the two lines is not built. The
   same quest asked again (from that line, for that repository, of that title) is the one there is, started again and asked of nobody; its
   call is written however it ends, with the requests its question opened. A piece the intake routes to a repository the owner did not
   name is the same act, its actor the holder that routed it (who never answers for it), each piece its own question, its deadline a day
   past the casting's vacancy so that one nobody holds reaches the owner with a day to answer: its party's yes publishes it, and the
   named repository's pieces publish at once; where every piece ends without a yes and nothing of the ask is published, the ask is its one
   quest for the named repository. Left by slice 2 and closed here: a run's id is its quest's, so a start heard again is the run there is;
   the owner's requirement is a question to the owner at once (`line.land`, the whole card, the line's session where to look), asked, and
   the landing judged, at the place of the run's repository (the Host gives its places to Answerers), and a role's requirement waits a day
   past its vacancy; a line's state is folded once a change, not on every look or row. Not yet: a per-row maker flag ("from another maker
   where the role's casting says so"; no case needs it yet). Rejected: the old answer-file box with its undo, assumptions, sources and
   confidence (the answer is the holder's last message, as every holder's); a supervisor standing in for an empty panel (the brainstorm
   would be one maker's); asking the panel again for a list that does not read (a holder runs once; its reason is shown).
