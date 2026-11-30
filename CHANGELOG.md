# Changelog

All notable changes to Daoris are recorded here. Entries are written under `## Unreleased` and stamped
with the version and date at release.

## Unreleased

- An install's update is no longer queued behind the sessions' heavy runs. The check of the staged build goes before every run that waits
  for a place in the machine's admission, so the build that would clear a jammed queue is admitted at the first place that frees; a wait
  for the place that runs out of its three minutes starts them again on its own and is said once (`update.retrying`), where it was
  refused `stop-bound` and ended. While it waits, the window and `daoris update` say how long so far and that it goes on by itself, and the
  log says each ten seconds how many places are held and how many runs wait behind it.
- A check's verdict that changes nothing no longer wakes its session for an empty turn. A verdict a session asked for, arriving after it
  submitted on a commit its run's own check covers, is kept on its record with a line saying it asks nothing, and goes with the
  next word that wakes it; a red on the commit it handed, or any verdict before it submitted, still wakes it.
- A repository's slots no longer stall its starts. A tree a check made in a slot's scratch is saved and removed with the slot's
  return instead of holding the slot stuck, and the preflight checks a red on main in a tree beside the session's, not inside it. A
  session coming back finds the slot that holds its branch. A start no slot can serve stands out of the order with its reason, and
  the starts behind it go on. Every start waiting for a slot shows in `daoris queue` and in the window's queues.
- The desktop process stops re-reading what did not change while sessions wait. On the install the main process used one to two cores
  with seventeen sessions mostly waiting; each look re-read and re-parsed files that had not changed, and each running session held two
  thread-pool threads blocked on its pipes. The CPU after the change is still to be measured on the install. A file a look reads again (the checks' asks and states, the session, landed and other branch lists, the
  verification slots, `driver.json`, a session's git access, the roles' staffing in the store) is now parsed once, read again only after
  its length or write time moved; a `PATH` folder is listed once and again where it changed; and a child's output is read on a thread of
  its own, never a pool thread held for as long as the child is quiet.
- A session that ended on a quest since closed no longer stays pending. Daoris's notices reaching it after (an overlap, a check's
  verdict) open nothing, the person's words and a request for work (a rebase) still do, and words whose tree and branch are gone,
  yours too, are set aside rather than held for the branch to come back (say them again once it is back), so the session reads its
  own end and can be archived. Its row shows no hold of a closed quest, and
  `daoris session table` gains the `closed` standing, where no command waits.
- After a recheck, the pass over the commits a session makes since now opens: the host admits the rule's pass from the tip a given pass
  read, where it refused every pass after the first. A pass the host will not open says the host's own reason, is said once, and is asked
  again three times at one tip before the gate waits for your press.
- A decision's number is taken once. `node tools/decision-number.mjs --reserve` gives the next number above main, every open branch and every
  reservation, and the merge tool refuses, before its merge and gates, a branch (merged, queued or a queue member) that carries a decision
  file of its own whose number the line already holds, even after main was merged in, naming the free number; `--plan` says what it would refuse.
- The logs and run records are held to a size budget beside their age, oldest removed first, and written at a detail level. The machine
  log (128 MB by default), the check logs and workflow verification attempts (128 MB) and the session frame tapes (128 MB) each lose their oldest when over, in the look's
  daily pass; at the new default `normal` level the per-look debug lines of the machine log are not written, a finished check's log is
  kept as its tail and verdict, and a tape holds 512 KiB, where `development` writes everything as before. A day of this machine's own
  log would have been 15% of its size. `daoris settings keep detail [<workspace>] development|normal|default` and `keep budget
  logs|checks|tapes <n>MB|default` change them.
- A session's state is also folded from its journal of witnessed facts, beside the stored status and acting on nothing yet: each start
  of Daoris begins a generation, a process whose driver went holds no lease while one a terminal's `drive --share` owns keeps its own,
  each tick of the watch audits the fold and logs each difference once, and a row of the session list (the window's and
  `daoris session list`, its `--json` too) says what the fold reads where it differs, `in shadow`: its state, holder and since. The
  service host's `session-life baseline` reads a store, read only, for its live sessions, the stuck ones, the fold's differences, the
  state moves no fact witnesses and what an append costs.
- A session's `check_run` no longer waits in a queue of its own that runs one check at a time. Every due check starts at once and
  waits its turn for the machine's one measured admission, in the same order as every other check (its quest's class, then when it was
  asked), so as many run at once as the free memory, the limit and the machine's places admit, and an urgent quest's check takes the
  next freed slot. A waiting check's state says what it waits for, and a check cut off by Daoris closing before it ran is asked again,
  never handed back as stopped.
- A new session tree no longer costs its dependencies' bytes: the dependency store places each file as a hard link to the entry's own
  (read-only, so a write in place fails and a clean unlinks one name), copying only the files at the folder's top and any a volume
  will not link. Disk space and the machine log (`home.over`, `home.duplicate`, `home.largest`) now name each place over its
  entry's budget, the largest files, and identical files held in more than one place, a file under two names of one record counting once.

- A `check_run` with no gate and no command runs the repository's required hand-back checks (its `daoris.gates.json` gates marked
  `handback`) one after another, else its heavy gates; one with nothing to run is answered when the driver takes it, saying what to run
  instead, rather than after hours waiting for a slot. A green one meets the hand-back checks it ran at its commit.
- An update is no longer refused for a path the home's table lacks. The table now names the memo folder (`data/memo`) and a session's
  start record (`run/sessions/*.agent`), a path still unnamed is said (the start's log, `daoris home`, the proof's `strays`) and never
  refuses, and a build is refused for a finding only where it would break the new build: an unreadable record or binding, a missing
  bound workflow, an account the new build no longer lists, and not one the running build reports of the home too. `daoris update` of a
  build asked for now says a refusal and its words; a close that does not take within five minutes is given up, and a cancel said
  meanwhile is read at once, so the desktop takes asks again instead of answering "Daoris is updating".
- An ask across repositories of one family lands its consumer part with the pin moved: once the consumer's own parts are on its ask branch and a repository it uses, which the ask gave a part, has landed, the consumer's branch takes its pin of that repository as a commit of its own, naming the commit that part landed on its line, before the ask's check and review; the ask's `parts` step says it waits for the pin, and a family's pin-move quest is no longer asked for a commit an open ask is landing.
- An ask or a quest can be given a class, urgent, high, normal or low, with `daoris priority <ask|quest> <class> --why "…"`, an urgent
  one with an end (`--until`, else a day) and at most two in a workspace at once; each change is kept on this machine with its why and
  who set it, and the id alone says the class standing. Checks waiting for the machine's check slots now go by their quest's class
  (its own, else its ask's), then by when their run first asked, which a run back at its checks keeps, so an urgent quest's check
  takes the next freed slot. A waiting check's line names its class and each check ahead of it with its class and who set it.
  Starts and resumes take the same order: by class, then a session going on before a new start, then by how long it has waited, so an
  urgent quest takes the next free place under the cap; a normal quest that has waited over two hours is ordered as high, and a low one
  over eight as normal, and its reason says "aged from normal". The landing line and the asks for a helper go by the same order, so
  an urgent quest's landing forms before an older normal one. `daoris priority <ask|quest> hold --why "…"` stands a quest's or an
  ask's queued starts, checks, landings and helper asks aside while what is running finishes and keeps its result, and `lift`
  returns them at their first arrival.
  `daoris queue` lists every item waiting in the machine's queues (the starts and resumes waiting for a place, and the checks waiting
  for a slot) with its place, its class and where that comes from, its stage, why it waits and each item ahead; the Overview's new
  queues card shows the same places in English and Chinese, and sets an item's class with one press and a why. A class, hold or lift a
  session sets from its terminal is the risk policy's act `priority.set`, which a workspace may hold for a role's or the owner's yes.
- A family member's gates build against the commits it pins, never a sibling checkout as it stands. `daoris family materialize` writes
  each pin of the repository's own `daoris.family.lock` as its producer's files at the pinned commit into `pinned/<producer>` (`--into`
  names another folder inside the repository), read from git's own files with no process. Wherever `family check` would refuse, or an
  object of a pin is missing, it writes nothing, and a write cut short leaves the old pin. A repository declares it, or a command of its own, as its gates' `regenerate`, which already runs before each
  gate. Both family commands now find the family file from a session's tree as from the member's own checkout.
- A product of several repositories can be declared as a family: `daoris.family.json` in the folder the members' checkouts share names
  the members in layers (lowest first) and any pairs it denies, and each consumer pins one full commit of each producer it `uses` in its own
  `daoris.family.lock`. `daoris family check`, run from a member, needs no service and starts no process: it refuses a cycle (with its
  path), a repository outside the family, an edge to an equal or higher layer, a denied pair, a pin with no `uses`, a second pin, a pin that
  is a branch, a tag or an abbreviated id, and a commit the producer's line does not hold; a `uses` with no pin is only warned. With no
  family file it says there is no family and passes.
- What a supervisor's act spends is read by the risk policy at its place. With nothing configured the policy passes money, a release
  and publishing outside, so a supervisor already granted `landing.approve`, `files.allow-share` or a re-cast naming the prepaid harness
  now takes it on that grant, where before an approval and a share were always the owner's and the re-cast also needed
  `vacancy.prepaid`. A row of the risk policy classing the act `owner` keeps it yours; a row naming a role keeps it that role's.
  A go-ahead stays yours where the policy classes its act yours, and a refusal says `policy-owner` in place of `high-risk` or `marked`.
- An agent process Daoris started that outlives its session is now named in the machine log (`agent.stray`: its id, agent, pin and age) and ended
  with its tree five minutes later (`agent.stray.stopped`), or at once where its pin has moved on. Only a process Daoris recorded as it started it is
  ever read; a process of another program at the same path is never touched, and a process started before the record was kept is not named.
- Each agent account has the person's on/off switch: `daoris agent account off <agent> <account>` (and `on`), or *Switch off* in Agents → the
  agent's page → Accounts. A switched-off account stays signed in and is read as before, shows as off in the window and in `daoris agent list`,
  and gets no session started on it and none moved to it; a session already on it goes on to its turn's end and is then moved to another
  ready account of its agent where there is one (a conversation at its turn's end, whatever the account has used, so one idle when you
  switch the account off is moved at the end of its next turn; a resumed session by the walk). The window
  says *off, by you* wherever it names the account, dims its usage, and says the next start passes it because it is off. It is
  the same record for Claude Code, Codex and every other agent, kept in `accounts.json` beside the account's name, and only your own press
  writes it (a session's terminal is refused), as a sign-in is yours.
- A place's Settings shows its risk as an act table (*Acts and who answers*, in English and 中文): per kind of act its class, where the rule comes from, who answers by the cast and the last seven days' passes and asks, `policy.change` locked, and the waits a change would open or release before you save it. `daoris settings risk` prints the same table and `daoris settings risk set <place> <act> none|role|owner` sets a row from your own terminal at the revision it read (an agent's `set` is a proposal; `propose` is gone); `why` names the rule each verdict stood on. The canon's rules 1 and 3 now read the risk policy.
- A gate's log held by another process for a moment no longer makes a check unknown: Daoris's own line in it is written shared and tried again, and where a gate would not start the
  check's answer now says why. A check whose asks are spent is no longer given up by ending its run: it waits, held, for `daoris workflow again`, from the person or the work's session.
- `daoris bus stats` now reads each consumer's handling time by kind (`handled`) and each day's share of the 128 MiB a day the bus log may
  put on disk, and the log says once when a day passes it. A check's start and a second opinion's asking carry deadlines measured on the
  install; the answers an author keeps to a second opinion's findings reach the bus's log as they are given, not only at the turn's end.
- A gate's timeout is learned on this machine from its green runs and no longer lives in the repository's `daoris.gates.json`: the Daoris home keeps each gate's recent green wall times and sets its timeout from the slowest of them with room to spare (never under five minutes), a pin you set with its reason stands over it, and a gate that has grown slower is said once in the next merge. A repository's Setup shows each gate's timeout and where it comes from, and `daoris settings checks <repository>` does the same from a terminal; both also set a gate's memory need and whether it runs alone, a test set's timeout, the tree baseline, the devkit version, the local inputs and the patterns file, which are kept on this machine and never written into the repository. A repository that still declares them keeps working: the home's value wins and the declaration's is read where the home has none.
- `daoris declaration split --dry-run` converts a repository's `daoris.gates.json` in scratch to the folder of small files the declaration is moving to (one file per gate
  with the test sets it runs, a small file per other concern) and the values that belong to one machine, then proves the folder resolves to the old file: each gate's
  commands, its expanded reach, the set holding each test file and the gates' order. A difference, a member nobody sorted and a test file held by two sets are named, exit 1.
  It writes only under `--out` (inside the repository, `_fixtures/declaration-split` by default), replacing only what an earlier dry run left there.
- The machine's room for Daoris's heavy work is measured, never a number. What a gate needs is learned from its own whole runs on this machine
  (its peak memory and cores, once it has run twice; until then the kind's declared cost), what your own work takes is measured as the
  machine's use outside Daoris with headroom from its swings in the last ten minutes, and a run starts while what is free now holds its
  need beyond that. The number of runs at once backs off when memory runs under what is kept, several runs saturate the processors or a
  run's tests time out, and grows back as they clear; projects and agents share it fairly, and an environment or the GPU is bounded per
  repository and per agent and judged by memory. `daoris settings reserve <gb>|auto` is now the floor (auto, the default, has none; it
  was a third of the memory), and the row says why the room is what it is: your share and its swing, the limit and its signal, and what
  a gate needs.
- A run's check asked again after a fix runs only the gates the fix's paths reach. Each gate that passed in the run's check before, on the
  same base and declaration, and that no path changed since reaches, is kept, and the check's words name it with the commit it passed at.
  A check that Daoris closing cut off goes on at the gate it reached when it is sent again, never starting over.
- The desktop's machine log now says why it stopped: `app.stopped` names the door (the person closing its window, an update's close
  with its build, the system shutting down, a terminal's signal, an unhandled failure) or says `unknown`, so a stop is no longer a
  line with a time and nothing else.
- `daoris sync` no longer writes a `CLAUDE.md` holding `@AGENTS.md`, at the root or in a room: Claude Code, codex and dsh each read `AGENTS.md` themselves
  where no `CLAUDE.md` exists (probed on Claude Code 2.1.329, codex 0.167.2 and dsh 0.2.1-rc.2). The next sync takes out the region it wrote and the
  file when that was all of it. A `CLAUDE.md` with text of its own keeps its region, since Claude Code reads that file and then not `AGENTS.md`;
  `sync` names it. `check` fails on a file holding only the old region until a sync removes it. Claude Code before 2.1.277 reads no `AGENTS.md`.
- A step's git reads (a workflow's run step, the opinion gate, a check) now go ahead of the machine's background reads when places are
  short, after the person's own; within each, the oldest goes first. Long git answers (a history walk, a tree's listing) can now be read
  in parts as git writes them, and stopping the read stops git; a read whose asker has paused now holds git back instead of
  buffering the rest of the answer in memory.
- A session opens sooner when several open at once: its git reads and its tree's write are placed ahead of the loop's own reads
  (four openings together took 86 s in a fixture beside the loop's reads and now 52 s, an opening's git ask waiting 0.4 s where it
  waited 4.5 s), and the tree's write no longer shares the two places a hook-running git has. Each step of an opening says in
  `session.opening` how long it waited for a place, as `<step>.queue`.
- Marking a quest done yourself, or any session marking it, now ends its workflow's run as a stop does: no step starts after it, a
  check under way is told to stop, the sessions waiting on the run end with it, and its tree and branch are kept. The run's end says
  which commits its branch holds that the line does not, so what was left is named and never landed by a run nobody owns.
- A run's check now holds its work to the gates a repository's merges are held to. A repository lists them once under `admission` in
  `daoris.gates.json` (the gates every change passes, and the checks a change's paths reach); the merge tool and the check read that one
  list, so a change the merge would have refused for its typecheck, its design checks or its census is held at the check, with the
  failing lines, and not found after it lands.
- The first step of the Daoris bus: the driver holding the home keeps a log of each second opinion asked, given, answered and
  delivered, and each check started and settled, with no reader yet, beside today's records and never failing them. `daoris bus
  stats` reads what it measures by the day: events by kind, how long each took, the log's writes, the rows' bytes beside the pages
  written to disk, and each look stage's time, from which the bus's budgets and deadlines are set. An entry a busy store refuses
  is tried again, in its order, before it is ever dropped.
- Every kind of entry on the bus is declared once, with who must act on it, by when, how many times it is tried again and what
  happens if nobody does, which always ends at your final notice, never a silent give-up. A value an entry cannot carry (a
  repository named with a space, a test class with arguments) is left out and counted in `daoris bus stats`, and the entry is kept.
  A driver that loses the home and takes it back no longer loses every later entry.
- The bus watches its own deadlines, still only looking: each entry someone must act on starts a timer that survives a restart,
  and past its deadline the bus records a stall for each retry and then what it would do, handing the step to whoever holds it
  before your final notice. `daoris bus stalls` lists what is overdue, since when, who should act, which retry and what would
  happen; `--compare` sets what today's views say beside each stall, so the bus's verdicts can be checked before it acts on any.
- A vacant step's loose ends are tied. How long Daoris lets one stand before giving it up is a setting you can change
  (`daoris settings vacancy <hours>`, or its row beside the checks setting), its toast now reads as something waiting on
  somebody, and a step that is served again leaves the Vacant list at once. A raise or lowering of a hold's class writes its
  line in the risk journal, and Daoris's give-up reads as its own only for a vacancy.

- A folder registered inside another repository is read as a folder everywhere: the clean-up no longer lists that repository's session branches as the folder's own or waits on you for each, and the folder's page draws Details, Files and Workflow alone, with no Branches, History, Changes or Integration tab.
- A second opinion no longer stalls at its landing after a restart. Findings a restart cut off before the working session answered
  them are read again once it answers, so a fix it commits gets its one recheck; a recheck whose first reviewer cannot run goes to
  the next declared reviewer that can, named in its line; and a run whose opinion holds on your answer (a dispute, or commits no
  other agent read) says so on its step, with the count, instead of reading as working.
- Every published build carries its own version: each publish (or stage) takes the next one above anything its install has carried, staged, tried or run (0.0.2, 0.0.3, …), where every build said 0.0.1. The window's System page, the machine log, `daoris --version` and the staged build's manifest name it, and `daoris update` says the version and commit the install's own application carries before what is staged.
- A brainstorm's passes get minutes that fit what it asks: a design pass twice the policy's, a question naming whole sources half
  as long again. Each pass is told its minutes and asked to give its answer so far early; a pass cut at its deadline keeps the last
  answer it gave, marked partial on its record and in the document, and the synthesis reads it with the others instead of losing it.

- A brainstorm's pass reads its packet as files instead of one large JSON: an index naming the question and each source's file,
  where it came from, its size, how many of the question's terms it holds and why it is in, and one Markdown file per source. A
  source the search matched by words alone that holds few of the question's terms is listed apart, so a pass opens only what it
  needs.

- `daoris settings risk` now also prints each act's class at the place it names (no approval, a role's yes, or the owner's), by
  the one risk policy that will decide every hold, and `daoris settings risk why <run> [<step>]` says, for each hold a run stood
  at, what that policy would have said beside what happened. The policy decides nothing yet: it is recorded beside today's holds so
  where the two differ can be counted before any hold moves to it.

- The window's colours suit its blue: the greys are near-neutral instead of warm, so the amber of what waits on you and the
  red of a failure are the only warm colours left; red is a crimson further from amber, green a little deeper, and a selected
  row, a live band and selected text share one blue field. A disabled button keeps its frame and greys its label instead of
  fading whole. The taskbar's count is amber with dark figures in either theme, since it counts what waits on you.

- The window counts only what waits on you. The bell, the taskbar button and the window's title, the places' numbers, *Notifications*' count and Overview's lines count the waits only you settle (a question, a go-ahead, a release, a sign-in, money, a terminal's press to confirm); what a role appointed to take it settles, such as the agents' own session branches' clean-up while a holder holds the steward, is listed apart under *With the agents* (交给智能体), on a plain edge and counted nowhere, and neither a toast nor `daoris notices` counts it. What the agents would take while no role is appointed to take it is counted as yours and says *no role takes this yet*, so nothing waits on nobody. Before, the window could say *Waiting for your word 37* where 34 were the agents' own clean-up.
- A run's check no longer fails on a generated file that is out of date: before its checks, it runs the commands the repository declares to regenerate such files (`regenerate` in `daoris.gates.json`) at the commit it checks, every time, where it used to run them only when it first set up its working copy. A regenerate that fails leaves the check unknown, naming the command and its output, and never sends the work back. A failed check now tells the session the failing step's own lines and where its log is, not only the exit code.
- The machine runs several run checks at once instead of one: by default (`auto`) another heavy run starts while the machine keeps 8 GB of free memory and commit for it, and 8 GB more for each run still in its first step, up to a quarter of its processors, and `daoris settings checks <n>|auto` (Settings → Agents and sessions, *Checks at once*) pins a number, never more than the machine's heavy-run admission holds. Checks, sessions' `run-heavy` runs and integrations' gated lines are judged together, so none starts unseen beside another. One repository's go side by side, each check in a verification tree of its own slot, unless its `daoris.gates.json` says `"heavySlots": 1` (or another count). A check that waits says why on its step: every slot running, memory (how much is free and needed), or every slot of its repository held. The web gate's host listens on a port of its own per checkout, so two checks of this repository no longer collide on 5196.
- `daoris workflow list` names each saved workflow version that still spells the former `human` step kind (read as a `task`), so you can see which versions keep the older reader in use.
- `daoris home account-ids --plan` and `--yes` name each process holding an account’s folder (a browser’s Claude native host, a session’s working folder) by name and id, never stopping one, and leave that account whole for the next `--yes`; the browser’s native-messaging manifest follows a moved account to its new folder instead of naming one that is gone.
- `daoris home purge --history --plan` lists, and `--yes` moves out, a home's history for a clean start: its sessions, quests, asks, runs, notices and the other records of work done, and the history tables of its stores (each store is copied whole first), into `purged/<UTC stamp>/` beside the install. Accounts, settings, roles, casts, workflows, plugins and sign-ins stay. It refuses while a desktop, a `daoris drive` or the service holds the home, and says how to close Daoris.
- A session's conversation shows its subagents and background tasks where they happened: a subagent is a row under the call that started it, with its task, how it stands, its calls, how long it ran and its closing words, and opens in place to its own turns; one it started opens in the conversation's place with a breadcrumb back. A background task is a row where it started and one where it ended, with its last lines, each a press to the other. *At work* no longer lists subagents.
- A tool call a subagent asks you to allow now says which subagent asked (*From subagent find expiry tests*), with *Open* to read that subagent where it works; a subagent started by another subagent stands right under it in the list of what runs now, and *Since you left* counts the ones other subagents started. `daoris session at-work` no longer prints subagents: they are in the session's conversation.
- A release the Azure DevOps plugin (4.2.0) follows says when its stage waits on someone: a pending approval reads as waiting on `approver`, a stage the step observes that nothing started as waiting on `deployer`, each with who holds it and the release's page, in the run's view, in *What needs you* and in Sessions' Needs you, where before the step showed working with nothing said. The approval stays yours, in Azure DevOps. A release the step did not find names the definition's newest releases and the build each carries.
- Paired acts in the window read as pairs in Chinese: the four notes in Notifications that said 显示 and 收起 now say 显示 and 隐藏, the curve editor's rows are 添加一行 and 移除, and a workspace's unwire is 解除接线 beside 接线 (it was 断开). The glossary names its pairs, and a test holds each to both languages.
- `daoris place line <repository>|--workspace <name>` takes the line policy's keys, `--commit`, `--batch`, `--order`, `--gates`, `--unreached`, `--reached` and `--integrate-line`, and `--no-policy` to withdraw it: the terminal's door to what the window's press edits beside the line, judged by the same rules, so a line's gates can be set to `declared` without the window. The keys merge into the policy the place already holds, and with no branch named the line stays as it is.
- `daoris tree clean --yes` removes the landed trees it listed: a branch delete waits for a session's start instead of giving up, a stale copy of a machine-local file Daoris made no longer keeps a tree, a workflow run's tree is released once the line holds its branch, and a read git said nothing of says so.
- A driven session that may change its repository's memory (a build, a design or a chat) is now told in its first brief that `memory_write` keeps a fact it confirmed for later sessions; until now none was, so the memory stayed empty. `tools/dev-metrics.mjs` counts memory reads, hits and writes beside the other figures.
- A repository's Details page shows this machine's tree pool slots and explains in English or Chinese when a slot is waiting to be restored.
- A self-update keeps the window's start arguments, including its debug port, so desktop tools can reconnect after the restart.
- SSH key import reads PuTTY v2/v3 and PEM RSA, EC and PKCS#8 keys, taking an encrypted key's passphrase once and explaining before it writes the unencrypted OpenSSH copy Daoris keeps. The original key stays unchanged.

- `daoris tree clean` releases a landed session's tree whose only extra is the index its repository declares in `daoris.json` and never commits (as `docs/index/`, which every checkout writes again), where it kept every such tree as holding uncommitted work; a tree with a real uncommitted edit still stays. A session you declined no longer keeps its tree as one still running or waiting: the clean-up judges it by what it holds.
- The Azure DevOps plugin (3.3.0) works through your signed-in session in Daoris's browser where no token is kept or Azure DevOps refuses the kept one, instead of failing `no-token`: the pull request and its auto-complete, its watch, the state a monitor reads and the release watch are all called from a tab of the plugin's own, and each answer's evidence ends `Way: the token.` or `Way: the browser.`. A sign-in that lapses is renewed once, then fails as `signed-out`. The pull-request step's agent is now told the step's options and sets auto-complete through `create-pull-request`. The plugin needs Node.js 22.
- A workflow ends the trees it set apart: a new *Close the tree* step after the landing, the pair of its first step *Open a tree* (in the shipped development workflows, and in the editor) removes each tree whose work the line holds and keeps one holding uncommitted work or commits nothing else holds, saying why; the look also ends the trees of a run that finished or whose record is gone. `daoris tree list` names each tree's run and why it stays.

- Whether an agent may open a repository or a room on its own is a switch you set, per workspace and repository, in *New repositories and rooms* on its Setup or with `daoris settings growth <workspace> [--repository <name>] mode|asked|off`: *as the mode says* (the default), *ask me*, which puts it on a Confirm card even in full access with a line saying so, or *off*, which refuses it in full access too, in words that name the row, kept in *Notifications* as refused. Only you change it: Ask Daoris, a lead and a driven session are all refused it, in every mode.
- An ask that no department owns is no longer pushed to the nearest repository: the intake says so, and the ask is held for Ask Daoris with that sentence, which names `repository create` and `place --room` as how Ask Daoris opens a department or a room for it, beside your own publish or close. The intake itself opens nothing.
- Ask Daoris knows when a request calls for a new place: it reads the registry's departments and the knowledge search, and says which it looked at and why none owns the work, then picks the department that owns it, a room in it, a new repository or a folder department (the earlier holds, and your own words go ahead of the table), asking you only a name, a workspace or a folder. It opens one with `daoris repository create` or `daoris place <repository> --room`: unasked in full access, said once and kept in Notifications, and on a Confirm card in restricted mode, which no grant of a family of acts removes.
- Opening a department or asking for a room is read before it is put to you: the Confirm card names every value (the name, workspace, the full folder, the line, the identity, that no git remote is made), each step in order and the first lines of each quest it asks, in English and 中文, and a press the plan would refuse is refused to its terminal in the plan's words with no card. What Ask Daoris opened or asked for is said once under its turn and under its row in Notifications, with the repository's page and its quest one press away.
- `daoris place <repository> --room <path> --purpose "…"` asks an adopted repository for a room: a folder with an `AGENTS.md` of its own, declared as a room. Daoris writes none of it: the press publishes one quest to that repository's own session, carrying the doctrine's room convention, the repository's own declaration and your reason, and the session makes the room on its branch, landed by the workspace's rule. It is your press like the rest of `place --apply`, and `--plan` writes nothing; a path outside the repository, a room already there, a repository not registered, held or not adopted refuse it.
- `daoris repository create <name> --purpose "…"` opens a new department: its folder beside the workspace's other repositories (or under `--under`), an empty history with one commit as the identity they commit as and no remote, its registration, its drive and its set-up quest, with `--work "…"` chaining your request behind that quest as one more quest to the same repository, published when the set-up is done and never after a decline. It is your press, confirmed in the window like `repository wire`; `--plan` says what it would do and writes nothing, a name already registered in any workspace, a folder that is not empty or no git identity refuse it, and a press that stopped goes on from its receipt, never deleting the folder.
- A review's *Accept* is one press on what you read: it names the review's revision, and work that moved after you read it is refused as moved rather than landed. At the terminal it is `daoris workflow accept <run> <node>`; `daoris tree land <session>` now only shows the plan (`--plan`), and the steward has no land act, so a supervisor no longer holds a steward's landing for its window.
- A plugin's commands, tools, views, storage and each point it speaks on can be switched on or off per place: `daoris plugin switch <id> <what> on|off --place repository:<id>` (or `workspace:<name>`, or `machine`, the default), the nearest place's word deciding and everything on until switched off. A plugin's interfaces you had switched off are converted once into this machine's switches. An older build reads only whether a plugin is on, so a plugin switched off in one place runs there under it.
- `daoris history clear --workspace <w> --yes` finishes a long history in one press: it sends the service a few units at a time, each answered within the client's bound, where one press naming months of runs stopped at `SERVICE_BUSY` with part cleared and needed several.
- The doctrine commands and the devkit fail where they used to go on or crash. `daoris sync` refuses damaged `daoris:import` markers in `CLAUDE.md` before it writes anything, where it wrote the files and stopped with the lock behind; a region written or removed keeps every line outside it as it was in a file of mixed line endings; `daoris upstream` writes nothing into a package installed in the repository's own `node_modules`, refuses a bare name that two files end, and says a deleted file is missing; `daoris analyze` refuses a `daoris.json` it cannot read; a harness named `constructor` is unknown. In the devkit, a declared gate that cannot start fails with its reason, `daoris.gates.json` that is no object or holds a fractional `graceDays` is refused naming the file, the history audit fails when git could not read an object, the version gate wants an entry for exactly the version, and the links gate follows `%20` links.
- An answer held for you under the answers-alone bound names the number your rule holds the line at, not "a third time": with the rule at 5 the note says up to 5 in a row. A note kept before this reads as it was written.
- Daoris's window mints a key for the service it starts and the service now refuses what only you may do (a review, a yes, a go-ahead's answer, your words on an ask) from anything without that key. The window's own presses carry it; a service the window did not start is used as before and says so. A terminal command that posts one of those straight to the service, such as `quest done`, is refused there until the terminal verbs ask the window to confirm.

- A memory entry whose cited record was replaced, which Daoris's own recheck proposes ending, is now on *What needs you*: a row naming the repository, the entry, the revision and why, with *Approve the end* and *Decline* in the row. It was written but listed nowhere, and while it waited Daoris wrote no other end for that entry.
- A quest its publisher marks `weight: exact` now starts on the *Exact build* role (Claude Code · `sonnet` at your account's default effort) in Agents → Roles, and its opening says whose order it ran on; design quests keep *Design* and the rest keep *Build*. Remove the role and exact work goes on under *Build*. Choose `sonnet[1m]` there if your account offers it (MODELROLE1i).
- `daoris.lock` is read only as a version-1 lock with an `entries` list: one of another version is refused (exit 1) and one with no list is named as damaged (exit 2), where either once read as version 1 or ended in a bare error. The lock and a sync's plan list their files by code unit, so a lock reads the same on every machine. A kept rule the lock still named as a file is recorded as the span it now is, so `check` no longer calls its migrated file missing.
- Where your rule asks the supervisor (`refer`), its decision shows where you look: the session's *Details* say which rule referred the point, what the supervisor chose (go on, or leave it to you), when, and where it stands, and its head carries a card with *Overrule* while the decision is held. When the supervisor makes a quest's *Try again*, the quest's line says so. `daoris sessions supervise <id>` prints a referred point with its count, its value, the rule and the course answered or waiting.
- *Accept* on a session's review is always answered. On a busy machine, where git is slow, the review says within a minute that the landing waits on its reads and goes on, and shows it when it has landed or why it did not; the landing is never dropped. A second press while one is under way says so and lands nothing twice. Each press is written to the machine log as `landing.pressed`, with what it came to.
- A verification pipeline's check set to `failed: ask` asks for the fix of a failed gate by itself, once, with no press of yours, and the place's *Your part* says so; one left at `wait` says its failure waits for your *Ask for a fix…*. A fix ask names the sessions whose landings carried the failed batch. This repository's gates declare the `paths` that reach them, so a batch verified by paths runs only those its changes reach.
- A workflow can hold a manual step for you, as a release pipeline's manual action: *Your task* waits for your *Done*, or, as an approval, for your *Approve* or *Reject*, each with a note if you like, on the run's view, on *What needs you* and with `daoris workflow done|approve|reject <run> <node>`. The run then takes the route for what you pressed (`done`, or `approved` and `rejected`).
- Work landed on a repository's line is verified by itself where its route for landed work names a verification pipeline and its gates are accepted: one run at a time per line, at the line's newest tip, judging what landed since the last verdict. A run that cannot be established holds the line until you press *Run again* or *Not now* (the next run then takes it in), and a failed or unknown verification is a row of *What needs you* naming its repository, its gate or why, and what it judged. *Verifications* says each run's batch, and Ask Daoris's help names `daoris workflow run --line <repository>`.
- A failed verification on *What needs you* offers *Ask for a fix…*, which asks the repository once for each failed gate with the gate's log attached, beside *Run again* and *Not now*. A verification that reaches gates by their `paths` runs only the gates its batch changed and says the rest were kept, and the history clear takes landed runs once a newer run on their line has a verdict.
- A repository's Workflow tab lists its verifications under *Verifications*, newest first: the branch and commit each judged, who asked it and when, its verdict (*verified*, *failed: gate*, *not known*, *waiting for* or *not now*) and each gate with its exit and time, with *Run again* and *Not now* on one that could not be established. `daoris workflow run --line <repository>` prints the same, with each gate's log.
- A session waiting on a go-ahead it asked says *Waiting on you* once at its foot, as the bell and *What needs you* count it, where it said *2 waiting on you* over its question and the go-ahead. *Open At work* beside a session's *Waiting on* opens *At work* at the request the line waits on, that row outlined.
- Git access has a Dangerous setting, *allow* or *deny*, on a repository's, a workspace's and this machine's page and in `daoris git access`. A force-push, a delete, a tag, a mirror and a prune are each judged at Daoris's door by that value, with no one waited on, and a push of several refs where one is refused moves none. A landing's grant now carries its own branch and commit alone.
- Git access alone says whether a session may push. A machine where you had switched `no-push` off is converted once: its Write becomes *allow* where you had not set it, so its sessions push as before. `no-push` no longer has a switch; publishing a package or creating a release is its own default, `no-publish`, switched alone. A push through a git identity you marked read only on its host is refused at Daoris's ssh door and at its HTTPS helper, the landing's included, and says so. A push your git access says to ask about is refused at once while Daoris is not running to ask you, instead of waiting.
- Each turn of a session's conversation opens with who its words are from and when they were taken: you, Daoris, the supervisor, a helper, another session on the channel or a second opinion. A helper's answer to a question you asked it from the session's page is drawn as that agent's answer under your question, a claim to check and never your words. Another session's message names its repository and agent, with *Open the channel* to read it where it was posted, its words folded here.
- Daoris's browser plays H.264, AAC and HEVC video.
- Sessions working together can now speak to one part of their own line of work. A lead and the lane part it published beside it address each other by session id in `channel_post`'s `to`, and only that part reads it (or the part that carries it on after a hand-over); a session outside the line is refused rather than reached. Work on no ask, such as a chat and the quests it published, has a channel of its own too. An ask's page shows the messages to one part each beneath its channel, read-only, with what each reached, and `daoris ask channel <id>` prints them under *To one part alone*.
- The steward's desk is kept across a restart: a request still open when Daoris stopped shows as *Interrupted when Daoris stopped*, never as waiting, and the desk's answered and declined requests keep their outcome.
- *At work*'s *Co-workers* lists the line's reviewer (*Codex, as reviewer*), the line waiting on it while it reads; `daoris session at-work <id>` prints it too. Ask Daoris knows what each of this machine's sessions waits on of others, so it can say it when asked.
- The window and Ask Daoris say *role* for a role's staffing everywhere: no screen, card or line says *actor* any more, in English or Chinese. The terminal's words for a found change of `driver.json` say *staffing* too. Nothing a role runs changes.
- The supervisor's rules can be set for a place: when a line's count reaches a number there (answers alone in a row, failed sessions,
  the service's tries, failures on one choice, a quiet or limited end, moves a day), Daoris waits for you, asks before the next move,
  waits for a reset or moves to another choice. `daoris role supervisor [--place …]` says them, `daoris role rules --place … --set
  <count>=<at>:<do>` changes them, and Ask Daoris proposes them for your Apply. A new home starts with today's numbers as rules, so
  nothing runs differently until you change one; an existing home keeps its numbers until it is converted. The failed sessions
  that park a quest are the failures rule's alone; on a home whose rules are set, a role policy's moves and *at most* are refused,
  naming `daoris role rules`, and a *Spread*
  preset writes its moves as rules for that role. `driver.json` no longer writes `strikes` it did not hold.
- **An adopted repository's page offers *Reconcile…* when the shared canon has moved.** Its place's page in Agents → Setup asks the doctrine tool's `daoris status --json` about its checkout and, where the canon is newer than the one it synced from, differs at the same version, or has moved past a file the repository keeps as its own, says so with the files a sync would change, add or remove. *Reconcile…*, once you confirm it, asks the repository's own session to decide each difference: adopt the canon's text, keep its own with a reason, or propose it upstream, on its own branch. Nothing is offered where nothing moved, and a lock a newer canon wrote is never reconciled back.
- The conversion (This machine → *Convert*, or `daoris convert`) now converts the roles' staffing too. Each of Build, Chat, Brainstorm, Intake and Ask Daoris that ran *as before* is written as the order it runs, at its account default, so nothing runs or spends differently, and an Intake or Ask Daoris that was off is written off; Second opinion, Partner and Helper keep their caller's rule. `driver.json`'s old staffing keys are taken out (Undo puts them back), and the changes found in the copy of them are cleared. Once converted, changing a role no longer writes `driver.json` at all. A new home starts with each of the five written: Build, Chat and Brainstorm on Claude Code, Intake and Ask Daoris off, and *Use the default* writes that order. `daoris settings actor export` and `import` are gone: `daoris role set` and `daoris role` set and say the roles.
- A role's agents are set one way: Agents → Roles' editor, `daoris role set <role> "<agent> [<model>|-] [<effort>|-]" …` (or `off` for Intake and Ask Daoris), or Ask Daoris's role proposal; the old staffing verbs are gone, and Ask Daoris no longer proposes them as settings. A role's *Clear order* is *Use the default*, which gives the role back its name, work, place and agents as Daoris ships them.
- `DAORIS_DRIVER_CONFIG` is no longer read: Daoris's standing choices are always the home's own `driver.json`, so a second set of choices is a second home (`DAORIS_HOME`). This Daoris's list of variables no longer shows it.
- *What needs you* counts each thing you are asked once. A session parked on a go-ahead it asked, or on its agent's ask to hand it over, is now that request's one row (holding work), not a parked row beside it, so the bell, Sessions' and Quests' numbers and *Notifications* count it once; a channel message you have not read stays a dot on the channel and is never counted.
- A session's head now says what its line waits on of others (*Waiting on Codex, as helper · asked*, or *Waiting on #q7 in core (docs lane)*), the same line *At work* shows, with *Open At work* beside it. *At work* gains *Co-workers*: each helper, partner and agent asked to go on with the line, where it stands (asked, starting, answered · taken, refused) and what Daoris saw of its delivery, with *Open* on the session that took it up; a part that could not be read is said, never shown as nobody. `daoris session at-work <id>` prints the same, as `waiting on:` and `co-workers:` lines and in its JSON.
- A session's conversation draws each message once. When its agent asks a helper, the call is a card saying whom it asked, the question, where the ask stands and where the answer will go; the answer folds into that card, and the turn that took it shows one line that brings you back to the card, rather than the answer a second time. *Open its conversation* on the card opens the helper's session. Under your words, a turn that ended after taking them now reads *taken · turn ended* instead of *answered*, since a turn's end is not an answer; words from before keep *answered* as they were.
- Every session Daoris runs (a build, a chat, Ask Daoris, a helper, an intake and the rest) now ends its first prompt with one standing block: where things are in its repository and workspace, the routing for a quest to another repository, your choices on this machine (the standing answer), its repository and workspace, and, after a move, the memory its line read. It replaces the routing line, the standing answer's preface and the instruction's separate code-map, look and index paragraphs. Ask Daoris, an intake and a brainstorm get the workspace's part only. A conversation that goes on is no longer told the routing again, since it is the same conversation. A session's record shows the block as *The agent was told Daoris's standing block*, and its *What it was handed* lists it as one section. A first prompt that would grow past 30,000 characters hands the block in a file instead and names it.
- Fixed: a copy of one of Daoris's own plugins that was older than the one the install ships, and whose files you had edited, was offered an update that replaced your edits. Installing or updating one of Daoris's own plugins now records the files it copied, so an older copy edited since is shown as *changed here*, with both versions, and neither the window nor `daoris plugin update` replaces it. A copy installed before this has no such record: its page says Daoris cannot tell whether it was changed and that an update replaces every file.
- **One command, `daoris`.** Everything is `daoris …` now, in one tree of groups: `daoris help` names them, and `daoris help <group>`
  one group. The doctrine commands (`check`, `sync`, `status` and the rest) are where they were; every other word has a group of its
  own (`daoris session say`, `daoris tree land`, `daoris place drive`, `daoris settings notify`, `daoris role`, `daoris gate run`,
  `daoris repository connect`, `daoris ask publish`, `daoris brainstorm … --kind meeting`, `daoris agent account …`), and each flag one
  name (`--agent`, `--account`, `--agents`). An install's `daoris` runs Daoris's desktop program, which needs no Node for its own
  groups. The old command names, their flags and their launcher are gone. `daoris status --machine` is gone: `daoris remote list`
  shows this machine's remotes.
- Fixed: on a place's page, the window growing or shrinking past the width where the Workflow chart takes a column of its own drew the chart again from nothing, so the step editor lost the step you had selected and closed its open drawer. The chart now keeps its place, and the editor keeps both.
- `daoris session say` takes its level one way, `--level ordinary|urgent|now`: `--now` is gone, and the usage no longer lists it.
- A session waiting on you is answered one way: through its box, its card or `daoris session say <id> "…"`. The terminal's `daoris session say` is gone, and an answer needs words: the card's *Carry on with this answer* waits for them, as the box does.
- **`daoris reconcile`: a canon update is decided in the repository, not imposed.** It prints, offline, a brief of every difference between the canon and the repository (what a sync would change or add, the files edited here, a keep the canon moved past, a set-up gap such as an `AGENTS.md` too long for one agent to read whole) for the repository's own session to adopt, keep with its reason, or propose upstream. A kept file is recorded in `daoris.json`'s `kept` with its reason and the canon file's digest it was judged against: `sync` and `sync --force` pass over it, `check` names it without calling it drift, and `status` reports it again only once that canon file moves. A core file cannot be kept absent. Outside the canon's own checkout, `daoris upstream` now prints a request's words for the repository that keeps the shared doctrine and writes nothing there.
- A session is told its line's course as Daoris counts it: a brief handed on a move, and a start whose quest failed here before, carry a short item (*Answers alone in a row: 2. Daoris waits for the person after 2.*, failed sessions, moves, hand-overs, each said *at least* or *cannot count* where part of its history is missing), and a go-on's words end with one line where the count of go-ons by answers alone moved or a count stands near where Daoris waits for you. The handed account shows it as *The line's course*. The supervisor's `sessions supervise <id>` print fences the same counts with their sources, the line's parts and its last ten go-ons; a reason may cite one as `count:answers-alone=2 (exact)`, and one naming a count it was not handed is refused.
- **Fixed: `daoris status` reported no update while the canon had moved.** It looked for one only when the canon's version changed, and the version stays the same through every 0.0.x build, so a repository missing a canon file heard nothing. `status` now compares the files whatever the versions say and names each one that would change or arrive. `sync` records the digest of the canon it wrote from in `daoris.lock`. When the lock's version is older, the files are behind and `status` says to run `sync`. When the version is the same but the canon differs, `status` says the two differ and that it cannot tell which is newer, names both digests, and does not offer `sync`, which run from an older daoris would put the older text back. Drift is still the disk against the lock.
- Every session Daoris runs on Claude Code (a build, a go-on, a hand-over, a helper, an intake and a chat in a repository, not only Ask Daoris) now has the Daoris connector's tools for knowledge, memory, quests and its line loaded with its first request, rather than as names it has to look up first. Claude Code's switch for this loads every MCP server the session has, the repository's own included. So the connector now lists each session only the tools it may call: a session in a repository gets a core set of 18 (knowledge, memory, quests, its line, the registry, asking a helper, the ask's channel and handbacks, about 28 KB of definitions) and its own kind's. A build gets its go-ahead, its question to you, a hand-over, a rule proposal, its answer to a second opinion and a set-up step's two (25 tools, about 39 KB); a chat the first four of those (22, about 34 KB); an intake the core set alone (16, about 26 KB); a helper its reading tools and its answer (12, about 11 KB). Ask Daoris still gets every tool it had (54, about 95 KB), where all 58 are about 102 KB. A tool a session is not listed is refused if it calls it. Codex sessions already had their tools at the start, and are listed the same sets.
- A session Daoris runs on Claude Code no longer picks up what your Claude account carries: it has its repository's skills and the skills Daoris hands it, without the skills, plugins and connectors you enabled on claude.ai, and its automatic memory is off (Daoris's memory store is its memory). Two accounts now start the same session the same way. This is set in the session's own settings, for that session alone: nothing in the account's folder is moved or written, and your own Claude Code outside Daoris keeps everything. Codex sessions are unchanged.
- Fixed: a finished session you were still talking to could lose its tree to the look's tidy, and your next words then had no way on but a new conversation that knew nothing of the session. The tidy now leaves a session's tree for an hour after you last spoke to it, and where a finished quest's session's tree is gone anyway, *Go on with Daoris's brief* is offered: your words go on in a new part of it, in a fresh tree, handed Daoris's brief of the session (TREEGONE2).
- A chat or build in a repository that declares no lanes (or is not driven here) is no longer told to work everything itself: "yourself" is kept to that repository's own rows, and every routing line now says that work another repository owns goes to it as a quest, and a question about this repository goes to a helper.
- **Fixed: Daoris's brief said nothing of a turn that only read.** When a conversation moves to another account or agent, each turn's line in the brief now also names the files the turn read or searched and the pages it opened (names only, never what they held), so the new part does not read everything again.
- This machine's page (Agents → Setup) has an *Old records* section: what the conversion still finds by part (*Workflows: nothing old here* once it is done), then each old shape Daoris still reads for an old record or an older build, said ended or kept until its condition holds, and the oldest build that can still write this home. Ask Daoris reads the same list.
- This home's old records convert on your press, through one door: `daoris convert --plan` (and *Convert…* in the window) lists what each area's part changes, today every saved workflow of steps, `handed` or an `accept` on a `land`, and every place still following the rules' Current, and what each becomes as a saved graph workflow; `--apply <digest>` makes it after your Confirm in Daoris's window, keeping one receipt, a place with work in progress keeping its rules until that work ends; a part that failed or was not read is pressed again, or left for a later plan with `--leave <part>`; and `--undo` takes the latest conversion back. *What needs you* counts the old records waiting, by part. It needs the running Daoris.
- A workflow is saved as a graph of steps now, and a list of steps is refused: the terminal's `workflow new --from`, `edit`, `apply`, `apply --as-graph` and `import`, the window's save and Ask Daoris's proposal each say so and write nothing, a `handed` step and a landing step with no method are refused when saved, and the editor's step picker no longer offers a `handed` or the steps a landing's method brings. A workflow already saved as steps, or with a `handed`, still opens, shows and runs as it did.
- One door adopts a repository: *Set up…* on the Agents place, with adoption ticked (`daoris place <repository> --preset keep --adoption`). The repository page's *Set up for agents* card and `daoris-driver setup` are gone, and Ask Daoris proposes the same *Set up…*. Adopting more repositories of a workspace than you ask at once writes the paced plan the driver works one at a time (`place --workspace <name> --adoption`, with `--pause`, `--resume` and `--stop`).
- Work that follows a saved workflow with a `land` step is landed by Daoris itself: your Accept (or a workflow with no review) writes your word and Daoris lands the work at its next pass, instead of the window landing it in place. The window says *accepted; landing* while it does, a tree with unfinished work is carried on and lands once its session has committed it, and the Access setup no longer takes a *Landing* choice: how work lands is its workflow's.

- A new place follows a saved workflow: a fresh install saves the Merge workflow once and every place without a choice of its own follows it. *Set up…* now chooses a saved copy of the workflow Daoris ships for the delivery you pick (it saves the copy first if the install has none), and a second opinion or your look ticked picks that copy's variant. A place that follows a saved workflow takes no landing rule, and `workflow new --from current:` is retired.
- A role's policy can also move a quest to another choice when its work fails again (`--on failed=next:2`, after that many failures on the one choice, the three strikes still park it) or when a run the watcher ended for its silence carries on (`--on quiet=next`); a daily budget of reported tokens (`budget.tokens`) passes a choice that has spent it, and a quest its policy holds for your yes waits in *What needs you* as its own row, answered by *Try again*, which says yes to one move. A part that moved says so on its opening note.
- A git go-ahead waits in *What needs you* and on its session's head and foot: *fix-ranking asks to push to origin*, with how long it has waited of its 15 minutes, answered *Allow* or *Refuse* there; one whose command stopped keeps your Allow for its identical retry. Git access is set on a repository's and a workspace's Setup (in its Git section) and in Settings → Driver's access card as well as Settings → Git. A landing whose repository's git access denies writes, or whose identity is read only on its host, now says so before its plugin starts, and the branch stands.
- `daoris git identity`, `git use … own`, a `git access` that loosens a class and `git answer` no longer refuse while Daoris runs: each is shown in Daoris's window, and runs there once you confirm it.
- A git remote Daoris holds says what serves it and offers what mends it: *github.com refused Work* with *Copy public key…* and the host's key page (or *Sign in again…* for an HTTPS identity); a push refused offers *Choose another identity…* and *Mark read only on the host*; a host's key to compare opens the identity's test; a repository whose own configuration names a client certificate, key, header or cookie file names that setting. The move off your own sign-ins is one row however many hosts it covers, counting the repositories, and holds work where a session of one of them runs or waits on you. Each door opens Settings → Git with the host filled, or the repository's git remote row.
- Git access is yours to set: Read and Write for a git remote may each be allowed, asked of you or denied for a repository, a workspace or this machine (Settings → Git shows the machine's; `daoris git access` sets any). Where it says *ask*, a session's push waits at the door, and `daoris git asks` and `git answer <ask> allow|refuse` list and answer it; an allow for a push whose command has stopped is kept for its identical retry for 15 minutes. Ask Daoris can point a repository's remote or a workspace's host at a git identity you already set up. An older build reading the same file ignores git access and enforces none of it.

- The canvas under the charts can now hold a large graph: it lays thousands of nodes out off the page's thread, draws only what is in view (a node is its full card, then a chip, then a dot as you zoom out), shows a grouped graph past a thousand nodes as one card per group that opens a group at a time, and offers find, a minimap (switch it in the size menu; it is remembered) and the grouped list for a reader. A graph's view is kept for you and restored if the graph is unchanged. The reference and code maps that use it follow.
- Settings → Git sets up who Daoris's git acts as on a code host: add an SSH key (a new one, or one key file you import) or an HTTPS sign-in (through your browser, or a pasted token Git Credential Manager keeps), test it, and choose a host's default, which identity a repository's remote or a workspace's host uses, and where Daoris's git may use your own git sign-ins. **Remotes stop until you answer:** Daoris's git no longer uses your own SSH keys, git configuration or stored sign-ins; a remote no git identity serves is held, and *What needs you* says so with *Set up identity…* and *Keep using my own sign-ins…*. A repository's Setup shows each git remote with the identity it resolves to.
- A role's policy can now move a quest to another choice when its service does not answer, and say what a limit does. In the terminal, `daoris role policy <role> --on transient=next:2` makes the quest's run try twice, then continue in a new part on the next choice, handed Daoris's brief, with the reason *its service did not answer*; `--on limit=wait` keeps the choice and waits for its accounts, and `ask` holds the quest until you say yes with *Try again*, which lets one move go. `--most` bounds a quest's moves in a day, and a hold that follows says so.
- A role's choices can be set to share new starts: in the terminal, `daoris role policy <role>` sets a rule (first that can run, or a spread by weight), a share, a daily budget of starts and the works each choice takes, and `daoris role <role>` says the policy and the next new start; Ask Daoris can propose one for you to apply. A role with no policy runs its choices in order, as before; moves on a limit or a failure are not set yet.
- A workflow's chart stands in a canvas you can move and zoom: in the editor, on a place's and a repository's Workflow, and in a run shown 36rem wide or more. Drag the empty ground, use the middle button or the wheel to move it; Ctrl+wheel or a pinch zooms about the pointer, and the window's own zoom (Ctrl+=, Ctrl+-, Ctrl+0) is left as it was. Shift+1 shows the whole workflow, Shift+2 zooms to the selected step and Shift+0 returns to 100%, each also in the size menu above the chart. A workflow wider than its space is drawn whole and pans rather than turning into a list, the keys still walk its steps with one Tab stop, and the view follows the step you move to. Narrower, and in a run in the side bar, the chart is placed as before. A rem now follows the window's zoom wherever a flowchart is placed.
- On a workflow's chart in the canvas, a step you press is outlined (in the editor, the one the inspector shows), and Ctrl or Shift on another step, or a Shift+drag box on the empty ground, chooses more than one, which Copy takes together; the empty ground releases a chart you only read. A line you drag from a decision's port is drawn to the pointer from inside the port, outlines the step that can take the way, pans the chart at its edge, and Escape gives it up. A step the checks refuse is outlined in the declined colour with a *To put right* tag beside it, where it clears everything, and its sentence is in the step's description and the list at the top of the editor rather than a line that moved the steps below it. The editor puts the step's inspector beside the chart by the window's text size, so at 200% the chart keeps its room and the inspector opens in a drawer.
- The agents' structure is drawn by place: a band for This Daoris, each workspace and each repository that sets something of its own, its roles stacked beside its name (above it from 36rem to 40rem), and the agents once each across a gap, joined to the roles that lean on them by the numbered choices alone, dashed where the last reading says a choice cannot run. It pans and zooms in the canvas like a workflow's chart, in Roles under Agents and on a place's Roles; a role placed in two places is drawn in both and chosen as one, and below 36rem it is the list it was.
- A plugin's page lists the tools it needs. *Check* finds each and reads its checks, and each check that does not pass has one press, *Set up* or *Sign in*, which opens a console you can see running only that check's command (a command of the plugin's own tools) and reads the checks again when it closes. Nothing runs at a look or an install, Daoris never signs in for you, and a tool not found says the plugin's own words for getting it. The Azure DevOps plugin words how to get `az` on each platform.
- Ask Daoris's change to the workflow draft open in the editor is drawn on its chart: each new step and way is marked *new*, each it removes *to remove* and each it changes *changed*, in words, with the agent and model that proposed it above the chart and every change listed. You take it whole or change by change, each change bringing what it needs and saying so, and leave the rest; a change your draft no longer fits is refused by name with *Ask again*, the others still takeable. Each take is one undo, nothing is saved until you press *Save*, and Ask Daoris is told what you took once every change is decided. Its card in Ask Daoris lists the changes, and *Open in the editor* takes you to the place's Workflow, settling nothing.
- The workflow editor composes on its flowchart. A ＋ on a way, in a *No further step* or the + key on a step adds a step from a searchable picker; choosing a step shows what happens next beside the chart, or in a drawer on a narrow window, where each outcome's target is a later step or *Back to* an earlier one and never a kind of way you name. A decision's outcome can also be dragged to a step or chosen on the chart with the keys. A step moves within its chain, is duplicated, copied and pasted, and removed alone or with *Remove and join*; every change is undone and redone with Ctrl+Z and Ctrl+Y or the Edit menu. An empty draft begins from a preset or a workflow saved here, and a new workflow's id is made from its name.
- Ask Daoris is told the workflow draft open in the editor beside your words, with what a step graph may hold on this machine, and proposes a change to it through `workflow_propose`'s new `draft`: the whole changed graph against that draft, judged as a save would judge it and shown as its changes, each with what it needs. It saves and chooses nothing: you take the changes into the draft and save it yourself. A draft larger than 48 KiB is refused whole, never cut.
- A role, and a plugin step's `title` and `about`, may be named in one language, or in any: `daoris role set <id> --name "…"` takes one text and `--name-in <tag>="…"` adds another language (`--zh` still works), Ask Daoris proposes a role the same way, and a name shows in your language, else its base language, else as written. The page offers every language it ships a catalogue for, and the checks that hold the catalogues hold each of them.

- The workflows Daoris ships are named for what they are, each ending in *workflow* (*Merge workflow*, *Automatic merge workflow*, *Documents workflow*, *Branch workflow*, *Hosted merge workflow*, *Integration workflow*, *No-press integration workflow*, *Release workflow*), apart from the delivery a place's set-up offers (*Merge after you accept*, *A branch to push*, *A pull request*, *Integrated into the line*); `daoris workflow defaults` and a copy's first name say them. A page that chooses a workflow can read the choice as a plan first: what it changes, what lowers your part, and what the place's kinds keep, and a choice made on a plan that has since moved is refused.
- `daoris place … --preset keep` plans a set-up that turns driving, a second opinion, your look or adoption on without touching how the place lands: it writes no landing rule and does not change the workflow the place follows, so a saved workflow survives it.
- A repository that chooses a saved workflow with an automatic `land` (such as a copy of *Merge automatically*) now lands each piece of work through that step: Daoris writes what it will deliver before merging, as it does under Current, so a Daoris stopped part way is settled at its next start, and the run's view reads the landing done and the line's step passed instead of waiting on *What the line holds*.
- `daoris` at a terminal waits for a slow service whose Daoris is running, as `daoris-driver` does: after the first two seconds it says one line on stderr and asks again each second, each ask up to ten seconds, for thirty in all, before saying nothing answered; a Daoris that is not running is still refused at once (SERVICEPROBE1b).
- A plugin step that decides may say which of its outcomes carry an output (`outputsOn` in its manifest step and its graph node): a reach with another outcome leaves it out, so the release workflow's `none` route, where Local release's `find` finds nothing pending, now ends after the line instead of being refused. A graph that feeds such an output to a step another outcome's route can start is refused when saved.
- A run's review step waiting on your Accept has *Ask for changes…* (and `daoris workflow changes <run> <node> "…"`): your words go to the work's session as its next turn, nothing lands, and what it commits is reviewed again. A workflow's `back` wire takes its step back to an earlier one once, and a run's view now says each decision's outcome, marks the routes not taken, and draws its `when` and `back` wires.
- A workflow's work step and second-opinion step may name the role that takes it (`"role": "<id>"` in the step's options): a run of that version starts its work on that role's choices and asks its second opinion with that role's, and a role that is missing, scoped elsewhere or does not take the step holds the run, saying why, rather than another role taking it.
- A merge landing rule may accept automatically (`daoris place landing merge --auto-accept`): a quest's done then merges its work into the line with no press, as a branch rule's lands its branch. Every landing under the rules first writes what it will deliver, so your Accept and the automatic landing of the same work land it once, and one Daoris stopped part way is settled, from what git and the landing record show, before the next begins, also from a terminal with no loop running.
- *Set up for agents* (and `daoris-driver setup`, Ask Daoris's set-up card and a workspace's set-up plan) now works on a repository that is not driven on this machine: its set-up quest alone is started, while the repository's other queued and newly arriving work stays held as before, until that quest ends. Driving it stays your own choice. It still needs its sessions in trees of their own.
- `daoris place <repository>… --preset <delivery> --plan` plans a repository's set-up at once: how its work lands (*Not driven*, *Merge after you accept*, *A branch to push*, *A pull request* or *Integrated into the line*), its second opinion and your look, a set-up quest to its own session and general driving, each said before and after, every refusal at once, what lowers your part, the queued work driving would release and each declaration you would accept. `--plan` writes nothing; the window's *Set up…* will show the same plan. `--apply [--accept <repository>:landed|integration,…]` applies it: through a running Daoris it waits for your Confirm on one card in the window, and each acceptance is made only if you name it. `daoris-driver setup <repository> --what-it-builds library|service|desktop|tooling` names the checks the set-up quest asks its session to declare.
- Once this build has started and confirmed on a home, an older Daoris run on that home reads the desktop's store but writes nothing in it, saying it was written by a newer Daoris: update it to write again. A start that is rolled back before it confirms leaves the store writable by the build before it.
- A branch landing rule, on a repository's or a workspace's Setup, has *Integrate into the line*: tick it to choose who asks, how each member lands, the batch, the order, the gates, what an unconfirmed failure does, where a conflict goes, an overlap and the line. Nothing is judged on the page: the driver's sentence for a policy it refuses stands under *Save*, and unticking withdraws it.
- A repository's *Accept the gates* now sends the declaration it showed you, and is refused (nothing accepted) if the line's tip no longer holds that one: read it again, then accept it, as an integration's acceptance already did.
- Workflows can now be saved, chosen and given kinds of task from Daoris's window, not only at the terminal: saving onto a workflow that is already saved says every place that chooses it (each new start there takes the newest version) and waits for your yes to those places, a version made on an older one is refused, and every choice says which repositories would integrate with no gates or could not start at all.
- `daoris brainstorm` takes `--source <path>`, repeated: each named repository document or code file goes into the packet whole (bounded as other sources are) ahead of the search's finds. The packet's search now asks by the question's terms, ranks designs, decisions and the code index above session records, and `brainstorm show` says why each source is in
- A start whose agent refuses the model a role's first choice names now goes on at once under the role's next choice, in the same start, instead of waiting for the next look; the account is not struck or cooled, and the new session's record says which model was refused.
- A repository's Branches has *Fetch origin…* where Daoris's git doors are installed: confirm and it fetches origin's branches into the `origin/…` branches here and nothing else (no tags, no submodules, your own branches and your last fetch's record untouched), removing and naming those origin no longer has. A repository whose origin is set to run another program or mirror is refused, and says why. From a terminal, `daoris git fetch <repository>` plans, and `--yes` fetches after your yes in the window.
- A repository's Changes tab lists the saved stashes and can apply one: *Apply* puts that stash back by its own id onto a checkout with no tracked change, however many were saved since, and keeps it. It is refused, with its reason, while tracked files are changed, a file is in conflict or an untracked file the stash holds already stands in the way; a conflict the stash leaves is resolved in the same tab. Dropping a stash is not offered.
- A repository's Changes tab can resolve a file a merge left in conflict: *Show conflicts* on its row lays ours and theirs side by side for each conflict, you take ours, theirs or both for every one, and the file is written with your choices; *Mark resolved* then adds it. The bytes it replaced and the file's stages are kept for thirty days, so *Undo* puts the file or the stages back where nothing has changed them since; a file that changed since it was shown, or one with a side deleted or in binary, is refused with its reason.
- A repository's Changes tab can switch branch and save to the stash. *Switch branch* moves the checkout to another local branch, never forced and never carrying a change across: it says why it will not (tracked files changed, the branch open in another tree, an operation in progress), and switching back is the same press. *Stash* saves the changed tracked files, and the untracked ones too when you tick *Include untracked files*; it says the stash is one list shared with every other tree of the repository, sessions' included, and names the stash it saved. Both stay behind *Daoris may change this checkout's files*.
- A branch of your own has *Edit history…* on its page: rebase it onto its line or another commit, or pick or revert a commit or an `A..B` range onto it, with no working tree touched. Daoris shows the commits it will take before you confirm, keeps the branch's old commit for recovery, and refuses, with nothing moved, a branch a tree has checked out, the line, a session's or a landing's branch, a merge, a root or signed commit, a conflict, a change that is already there, more than 50 commits, a rebase of commits already on a remote, and a repository whose git configuration would run a merge driver. From a terminal, `daoris git pick|revert|rebase <repository> <branch> …` says the plan, and `--yes` makes it after your yes in Daoris's window.
- A repository's Changes tab can commit what is staged: type a message and press *Commit*, or tick *Amend the last commit* to rewrite it (the old tip stays under *Kept for recovery*). It names the hooks your repository's git runs, which are never skipped, and who commits; a file a hook changed in the commit, or a message it rewrote, is said, and a hook that refuses leaves nothing committed.
- A repository's Changes tab can stage and unstage: *Stage* and *Unstage* on a file, *Show changes* to stage or unstage a hunk or only the lines you tick in it, and *Undo* beside the last act, which puts the index back as it was where nothing has changed it since; a refusal says why (the switch off, a session working in the checkout, a merge or rebase under way, git's own lock, a file changed since it was read).
- A branch of yours on a repository's Branches has *Rename…*: give the new name and confirm; the old tip stays under *Kept for recovery* and the new name starts a new reflog. If the rename stops after the branch moved but before its upstream settings did, the notice offers *Finish* and *Undo*, each allowed only while the branch and its settings stand as the rename left them. The same refusals as *Delete…* apply, and a name that is taken is refused. From a terminal, `daoris git branch <repository> <name> --rename <new-name>` plans, and `--yes` renames after your yes in the window.
- A branch of yours on a repository's Branches has *Delete…*: it names the commit and says its commits stay under *Kept for recovery*, and deletes only after you confirm; *Undo* makes the branch again, with its upstream settings, while its name is free. Daoris's own `daoris/` branches, a landing's, the line, one being brought together and one a working tree has checked out are refused with their reason, and a tag that carries a message is never deleted. From a terminal, `daoris git branch|tag <repository> <name> --delete` says what it would delete, and `--yes` deletes it after your yes in Daoris's window.
- A repository's Branches has *New branch or tag…*: name it, see the commit it will point at, and confirm; it makes a branch or a lightweight tag there, with an *Undo* that deletes it only while it still stands where it was made. A name that exists, a name git would not take or Daoris's own `daoris/` is refused with its reason, and nothing is written. From a terminal, `daoris git branch|tag <repository> <name> [<commit>]` says what it would make, and `--yes` makes it after your yes in Daoris's window.
- *What needs you* now lists a repository whose line commits an integration declaration you have not accepted, or one that changed since you did (integration goes on under the last accepted one), counts it on the Repositories badge, and opens that repository's Setup, where *Line and landing* is open on the Integration declaration to read and accept; the row never accepts it, and ends at the next look once you do (INTEGRATE1h, D215).
- A merge rule's Accept now waits while a session works in the repository's checkout (said, naming the session and the repository's page), and goes on at the next look once it ends; *Bring up to date* no longer waits for a session that has ended with its quest still open. A tidy that left a repository alone says which write held it.
- A repository's Setup → Reach has a switch, *Daoris may change this checkout's files*, off by default; turning it on shows a Changes tab beside Branches and History that lists what is staged, not staged, untracked and in conflict (a file staged and then removed is in both lists), read when the tab opens, when the window gains focus and on *Refresh*, with the time it was read. Turned on, the row says how many sessions already run in that checkout. Nothing in the repository is changed yet.
- Agents → Roles → Working roles says each role's last seven days under its row: how many starts, on which choice, and how many fell to a later choice and why (cooling, signed out, a model not offered); a role with no start has no line, and a log younger than seven days says the span it holds.
- Agents → Roles → Working roles suggests models for your roles at first run (*Use these choices*, or *Not now*): Build on Claude Code `sonnet` · high then `opus` · high, and Second opinion, Helper, Partner and Brainstorm on `opus` · high, from the project's model reference. It can spend more than your roles use now, nothing is applied until you press, and an agent this machine has not set up is left out. `daoris role suggested` says them and `--use` sets them.
- Daoris now writes a repository's checkout one write at a time, whichever window or terminal asks: *Bring up to date*'s pull, an integration's move of the line and a merge rule's Accept each wait their turn (said, and tried again at the next look or press) while another runs or a session is starting there, and a session starting in the checkout itself waits for them too. While a session works in the checkout itself, *Bring up to date* and an integration leave its line where it is, naming the session, and move it at the next look once that session's work is done. A session held so says what holds it (its branches brought up to date, its trees tidied, its line moved to an integration's work), and one checkout registered twice is held as one.
- Agents → Roles can be shown as a diagram (*Show as diagram*, and back *Show as list*): the places that set something of their own, the roles and the agents their choices name, in three columns, each line from a record (a role placed in a place, a role's choices numbered and dashed where the last reading says one cannot run, an appointment dashed while dormant). Choosing a place lights the role each work takes there and who staffs it; choosing an agent lights every role leaning on it; the chosen one's row stands beside the diagram with its own doors and editor, and each row's ⋯ offers *On the diagram*. Where the area is too narrow it is a list with its lines said in words, and past 24 nodes each workspace folds to one.
- Agents → Roles → Work names, read only, the connector tools each work may call when its row is opened (*May call*): the tools a partner or a second opinion is served, or every tool but those a building or helping session is refused.
- Agents → Roles → By repository gains *Add a role here* on each repository and each workspace: it opens Working roles' editor for a new role with that place filled, and *Save* sets it. Get started's Ask Daoris's agent step gains a door to Roles.
- Agents → Roles has three more sections: *Work* (each of the nine works with the role taking it and the rule standing, with where it was set), *Accounts* (each agent a choice names, its accounts, and the roles that lean on it) and *By repository* (each workspace's repositories, whether they take this machine's roles, and their line, landing, workflow, integration declaration and plugins), with filters by workspace, work, agent and name, *Needs a look*, and doors to each thing's own page; an agent's page says which roles use it. A section says when its read failed or this shell does not offer it.
- AI features now draws each role once, in one *Roles* card in place of *Actors* and *Role catalogue*: a role's row carries its work, place and order, its editor *Save* and *Off* (for intake and Ask Daoris) and *Clear order* (back to as before, a seeded role's only) beside *Back to the default*, its order moves up and down, and the changes found outside Daoris sit under it. A home whose `driver.json` is its own still sets each seeded role's order, and an older Daoris shell says the catalogue is not offered by it.
- A session reads another repository's memory through Lyntai's read-only view, so its reads move nothing of the owner's and an entry whose repository left the workspace is refused before it is read; `memory_write` may cite another repository's entry (`repository:entry@revision`), and once its owner ends that entry, the citing entry's end waits for your approval (KNOWCENTRAL2g).
- The Agents place has a second mode, *Roles*, beside *Agents*, switched at the head of its list; its five sections (*Working roles*, *Appointed roles*, *Work*, *Accounts*, *By repository*) open on the one you left, and *Appointed roles* says it comes later. Roles are no longer set under AI features, which keeps one line with a door to Agents → Roles, and Ask Daoris and the room name the new place.
- Each role is drawn once, in one *Roles* card in place of *Actors* and *Role catalogue*, now under Agents → Roles → Working roles: a role's row carries its work, place and order, its editor *Save* and *Off* (for intake and Ask Daoris) and *Clear order* (back to as before, a seeded role's only) beside *Back to the default*, its order moves up and down, and the changes found outside Daoris sit under it. A home whose `driver.json` is its own still sets each seeded role's order, and an older Daoris shell says the catalogue is not offered by it.
- *What needs you* now lists a session whose memory waits on you (an end or a replacement to approve, or the changes a stopped session left to keep or drop), counts it on the Sessions badge, and opens that session's page, where its Memory section decides; the answer to approving a replacement now says *replacement*, and a memory change whose receipt may have expired before a restart is held for you instead of being replayed (KNOWCENTRAL2e).

- A memory proposal from an intake, Ask Daoris or an agent you run yourself in a registered repository now reaches the entry's owner as a quest that says who proposed it (the intake's ask, *Ask Daoris*, or that repository); one placed in no repository is told so, and none of them can change another repository's memory (KNOWCENTRAL2e2).
- A session's correction of another repository's memory travels as a quest to its owner (`memory_propose`), joined by its repository's further proposals until taken; a decline reaches the proposer, and a session's page shows its memory changes, where you approve an end or keep or drop what a stopped session left (KNOWCENTRAL2e).

- Sessions now keep each repository's memory (Lyntai's engine, `memory.db` beside the index): `memory_write` and `memory_end` hold a change with the session's work until it is accepted, a read changes nothing, an end waits for your approval (`POST /api/memory/<id>/decide`), a stopped session's changes wait for your Keep or Drop, and an entry's cited records are rechecked hourly (KNOWCENTRAL2d).
- A session's box now says where a word goes and when before you speak (*To part 6, the head · at its turn's end*, *To this part, beside the head · after a running session here ends*), and a word held on a part beside the head has *Say it to the head instead*, which moves it in one step and says *not known whether it moved* where the answer was lost.
- A session's page has *Bring them together…*: tick the sessions beside it and it is asked to replay their work onto its branch; the page then shows *asked*, *replaying*, *checking* and *ready to accept*, with *Ask again* after a failed check and *Let them go* before it lands, and one *Accept them together* lands them all by branch, squash or merge, each member reading *brought into* and never landing that work a second time (LINESTOGETHER1d).
- A session's page now names the other sessions of its repository whose work meets its own (*Beside it in Lyntai: 2 sessions change `TASKS.md`*), each a door to that session's head, paths a quest declares told apart from paths changed, and a session whose tree could not be read said *not read here*; the repository's Integration tab lists the same read, read-only (LINESTOGETHER1c).
- A session in the list now opens on its head (续段), the part its line goes on in, unless a part waits on you or works; its parts strip says *Part 6 of 7 is the head · 1 beside it*, marks a part beside the head, and says no part is the head for an ask's sibling quests (LINESTOGETHER1a).
- A session's head now says where the work stands and what comes next on its facts line: *working*, *waits on you*, *n parts to land* or *landing* (integrating and landed stay the integration and landing facts), and *next: Accept…* (or *Answer*) is a door to that step (REVIEWFLOW1b). An ask's and a quest's page lead the same way from what they read (*waiting on you*, *working*, *next: Answer*), and a box beside a session's head offers *To the head*, carrying your unsent draft to the head's box without sending it (LINESTOGETHER1b).
- *Accept all* on a session now offers *Leave … out* per tree: a chat's parts that share one tree are left out together, the ask names every part it takes, and no part a kept later part grew from is offered it (REVIEWFLOW1d, D167).
- A working session's head now says how many work with it and when it was last heard (*3 working with it · last heard 1m ago*), giving way to *quiet* once Daoris marks it so, and a subagent in the *At work* view has a *Console* button while Daoris holds its output.
- A session has an *At work* view (分工) in its side bar, after *Workflow*: its parts with their own states and, for the part you are on, each subagent its agent started, what it is and whether it works, ended with its agent, was lost when its agent ended, or is not known to still run, read from Daoris's records and never from the conversation's text. It updates as the lineage moves, without the window asking. `daoris session at-work <session> [--json]` prints the same from a terminal; with no window running it reads every open subagent as not known whether it still runs. Where the window has heard nothing of a working session, its head says *nothing heard since the window opened at 14:02*.
- The *At work* view now says why a session that ran two or more subagents did not hand rows to lanes of its own, where that is so (*This repository is not driven here…*, *declares no lanes…*, or *its sessions run one at a time here…*), with a link to the guide's new *Lanes* section; it also shows the channel's newest three messages, each on the part that posted it, with *All messages* opening the session's channel; and an ask's page has an *At work* section above its quests: each line of work with its parts and subagents counted, opening its own view, and the quests the ask asked. `daoris ask at-work <ask> [--json]` prints the same from a terminal.
- A session's *Accept all* now stands where you read the changes, in the strip at the foot and at the Review view's foot as well as the head, in place of a part's own *Accept…*, and it appears even when the part you are on has no work beside a part that does (REVIEWFLOW1a).
- A session's lineage file (`sessions/<id>/lineage.jsonl`, kept on this machine) now records each process its agent ran, from its start to its end, which process wrote each line, and the subagents an agent on the protocol door started, with their names, tasks and how each ended: what the coming view of who is at work on a session reads, never the conversation's text.
- A knowledge search hit's `standing:` line now reads the one reading every session's connector shares, so a session never shows one reading's commit beside another's marks, and says `+ uncommitted unknown` where git did not answer instead of looking clean. The index is rebuilt once after the update (KNOWCENTRAL2a).
- A session's page no longer stops on an error while the agent's long last message streams in line by line: each line had left React an update to draw, and some fifty in a row stopped the window's page (PAGELOOP1).
- A workflow's *request* step asks another repository at its place in the flow: it publishes a quest once, waits on its done (or its taking), and a decline holds the run in *What needs you* until you *Ask again…* or *Go on without it…* with your words, on the run's Workflow view or `daoris-driver workflow ask-again|go-on`.
- Settings → Disk space has an *allowance*, the most Daoris may use in all (default 48 GB, also `daoris settings keep allowance <n>GB`): over it, Daoris lets go of what can be made again, oldest first, only where that brings it within, and never of what cannot be made again; and a finished session's page shows the record of its tree, its landing, commits and recovery ref, once the tree is let go.
- A repository's page has an *Integration* tab (`daoris integrate <repository>` in a terminal): the queue of work asked into its line, the candidate being tried with its steps and what holds it, what was handed back, superseded commits and what the line now holds, with *Drop* and *Check again* for the owner.
- A session's head says where its unit stands in its repository's integration (queued, being integrated, held, handed back, integrated), a workflow run's *integrate* step shows the same from the record, and `daoris integrate <repository> --request <branch>`, `--drop <request>` and `--recheck` now ask the running Daoris, whose window you confirm; *handed back* is 已打回 in Chinese.
- The Integration tab now lets you act on what waits for you: a candidate the line's rule held for your decide offers *Split*, *Hand back* and *Land*, and the line acts on your choice at its next look; the queue is numbered in its order, with *First* and *Last*; a superseded commit offers *Superseded* or *Rebase it*, which asks its session; and a landing waiting for your request offers *Request*. Each of these waits is a row in *What needs you*, counted on Repositories, that opens the tab. In a terminal, `daoris integrate <repository> --decide <candidate> split|hand-back|land` and `--order <request> first|last` ask the running Daoris, and `--plan <branch>` previews the branch onto the line (its commits, its files, each conflict and what would settle it) while writing nothing to the repository.
- Two workflow presets integrate or open a pull request through graphs: *Integrated into the line* (with a variant with no press) and *A pull request*, saved by `daoris workflow new <id> --from <preset>` and offered on a Workflow tab.
- A second opinion's reviewer and a brainstorm's voice are now held at Daoris's connector to the tools their rules hand them, on every agent: a reviewer reads and gives its opinion, a generator gives its answer and a synthesis its groups, and anything else is refused before it runs, also on Codex, which takes no handed rules. A session Daoris names whose record it cannot find or read is served the reads alone (FOUNDATION1r, D212).
- A repository whose landing rule carries `integrate` now has its landed work merged into its line by Daoris: the unit's request, its Accept or its done as the rule says, is taken through the declared gates and the line moved only to a candidate that passed, each step written to the machine log. A merge rule's Accept is merged the same way, with its message and its repository's hooks as before, and your checkout is only ever fast-forwarded to that merge (INTEGRATE1g, D215).
- Daoris's browser no longer opens when Daoris restarts, or when a session starts, just because that session's servers can drive it: it opens at your press, or when an agent first uses a page (BROWSERSTART1).
- A repository's Workflow tab has a *Verify…* door once its gates are accepted: it verifies a branch or a commit under them, as `daoris gate verify` does, and a check's verdict shows on the run's Workflow view as *verified*, *failed: gate*, *not known*, *waiting for* or *not now*, with *Run again* and *Not now* on one that could not be established.
- A change to the actors' staffing made outside Daoris (a hand edit of `driver.json`, an older Daoris) is no longer silently taken or lost: Settings → AI features → Actors lists it under *Changed outside Daoris*, to *Take it* or *Dismiss*, and a turn-off of Intake or Ask Daoris applies at once. `daoris settings actor found` does the same from the terminal.
- Ask Daoris is no longer offered *Ask another agent…*: a helper is asked only by a session that works in a repository, and every door says so in your language.
- Settings → Agent rules shows a rule change without a reload, and the status bar's index size keeps up while a repository's index is still filling.
- A session parked for you and then ended tells you once, not twice.
- Settings → AI features has a new *Role catalogue* card: add a role that takes a kind of work on this machine, in one workspace or in one repository, with its names in English and Chinese and its choices of agent, model and effort; change or remove one, or give a default role back its default. A Designer, taking design and decision work on Claude Code · opus · high, is suggested while no role takes it. A work whose role you removed waits, saying so, until a role takes it, and running work goes on. `daoris role` does the same from a terminal, and Ask Daoris can propose a change for you to apply (FOUNDATION1y-i).
- A conversation that ends while its account's limit holds it, when Daoris quits or its agent exits, is now shown as *limited*, as a session a limit ended is, instead of stopped or finished, and it still goes on by itself at the reset or on another account. Your own stop of it stays a stop (FOUNDATION1g).
- A driven session that finishes its quest with its work still uncommitted is now carried on in Daoris's own words to commit it, on every door: the protocol door, a native harness's session, and a closed quest's session resumed after it ended. You are no longer called in to finish a session's own work; a session still not clean after its carry-ons ends as it is, and says so (LANDBACK1).
- A driven Claude Code session's prompt, a quest's text or your words to it, is now handed over on its standard input instead of in its command line, where any process on the machine could read it. Chinese text and emoji arrive exactly as written (AGENTLYNTAI1s-i).
- A conversation that goes on to a new part when its account reaches its limit now keeps a record of the move in the desktop's store. A Daoris that quits during such a move has it taken up when Daoris comes back, never sending a word twice, and a move that stays stuck for ten minutes is said once on the conversation (FOUNDATION1f-ii).
- When a session goes on in a new part, the words you said to the old one, one said just as the new part opened among them, now go with it in one step, and the new part's conversation shows each of them on its own line, with its files, where it used to show them joined as one message or leave a late word behind on the old part. This holds for a quest's session carried on in a new one and for a conversation whose first account refused its model, which goes on in a replacement; a press sent twice there reaches the agent once (FOUNDATION1d-ii, D212).
- A subagent that a driven Claude Code or Codex session starts now only reads through Daoris's connector: it searches and reads knowledge, lists quests and may ask another repository with a plain quest, and anything else it calls (answering the quest, asking a helper, posting, proposing) is refused before it runs, saying nothing was done and that the request belongs in its result for its parent. The session itself calls everything as before. A call whose agent Daoris cannot verify is refused the same way, and says so rather than calling it a subagent; a session on an agent that writes neither harness's lineage, such as `dsh`, is refused every change through the connector (FABRIC-C2a, D173).

- A branch Daoris's landing made whose work the line will never hold, which *Clean up* keeps for ever because its files still differ, can now be withdrawn on your reason: `daoris tree remove <branch> --why "…"` (`--plan` says what it would do), or the window's own press. Its commits stay on a recovery ref, its record says why, and a branch that is checked out, held by the line or still carried by a pull request is refused (LANDRETIRE1, part 1).
- A branch Daoris's landing made that the line has not taken no longer sits unmerged in silence. *Clean up*'s list, in the terminal and on the Branches page, says how long it has stood and whether its quest is closed, with the withdraw door beside it (*Withdraw…* on Branches asks your reason once), *What needs you* names one whose quest is closed and which the line has not held for a day, and a session's review says when a branch was withdrawn, why, and where its commits stay (LANDRETIRE1, part 2).
- An agent you pin for one workspace, with no install or pin for the whole machine, now starts on that pin in that workspace, where before every start of it was refused as not installed (WSPINONLY1).
- A quest whose session ran on a later choice of Build's order, and stopped short, now goes on with that same choice: the same agent, model and effort, where before the session that carried it on started on the machine's first agent with the earlier session's model. Your words to such a session go on in its own conversation, the new session says the choice it runs as, and where that agent's accounts are cooling it waits for their reset. A brainstorm about a repository now runs each agent at the version that repository's workspace pins (FOUNDATION1j part ii, D212).

- For contributors: the merge queue now runs a red candidate's failing gate once more, as it was composed, holding every place of the machine's heavy-run admission, before it runs anything on the base or the prefixes (INTEGRATE1b, D215). A failure that fails again is judged as before. One that passes is a sighting, kept in `local/integration-sightings.jsonl` and never filed as a flake, and the candidate splits; the owner may set `local/integration-policy.json`'s `unconfirmed` to `hold` (held for a decide) or `land` (promoted on that tip alone). A confirm run whose admission is not shown is read as a split, saying why, so the runner needs `DAORIS_HOME` at its start: without it no red candidate is bisected and a broken base no longer stops the queue. `local/scope-runs.jsonl` keeps each confirm run's composition, admission evidence and wait.
- *Accept* no longer refuses a session whose tree holds uncommitted work or whose landing conflicts with the line. It carries the session on in Daoris's own words, with no card to confirm: it asks the session to commit what it holds by your repository's conventions, or to restore what it does not want and say which, and for a conflict to rebase in its own tree. Your Accept stays on the session, and its work lands once its tree is clean, by the repository's landing rule, with no second press. A session still not clean after two carry-ons waits in Review with the reason, never shown as landed, and a stop, a decline or a discard takes your Accept back. `daoris tree land` prints that the session was carried on and exits 0 (中文 and English in the window).

- A driven session that closes its quest done and ends its turn with uncommitted work in its tree, or with its own check still running, is no longer ended there. Daoris waits for the check, then carries the session on in its own words, with no card to confirm, to commit by your repository's conventions or restore what it does not want and say which; the record reads done once its tree is clean. After two such carry-ons the session ends as before, a note says so, and the work stays uncommitted in its tree for you to review (中文 and English in the window).

- A repository's Setup now shows its integration declaration (the `integration` object of its `daoris.gates.json`) beside its landed route: whether you accepted it, whether it changed since, or that it could not be read. Where it waits, the declaration is shown as written, and *Accept* accepts exactly the text you read (or says the line has since moved on, so you read it again); *Withdraw* takes the acceptance back. Until you accept one, its generated files, line rules and scratch are not used.

- A repository's declared output (`integration.scratch` in its `daoris.gates.json`) now goes with a landed session's tree only once you have accepted that declaration for the repository's integration, and only while it is still the one on the line: a list of files the tidy deletes is accepted as a command is. Until then such a tree is kept and its output named, as before the declaration was read, while `bin`, `obj` and `node_modules` still go; the checkout's working copy of the file is no longer read for it (INTEGRATE1d, D218). The same acceptance lets a landing write generated files again by their declared writers, as an accepted landed route already did, and settle a conflict on a line an `integration.merge` line rule declares by that rule's writer; a writer that fails refuses the landing as the conflict it was. The acceptance is the window's `INTEGRATION_GATES` press, the person's alone, which the Workflow tab will offer (D215).
- A Codex session's first turn is now more likely to have Daoris's knowledge connector among its tools: Daoris asks Codex's adapter to wait, up to 15 seconds, for the connector to start before it answers the session's opening or resumption, where before the first turn could start without it and only the next turn had it.
- For contributors: the merge tool can now answer as a repository's declared verification runner: `node tools/merge-branch.mjs --full --beside --daoris-verify` reads its commit, the file to answer in and the declaration of its gates from `DAORIS_VERIFY_*`, runs only the gates that declaration names (never the tree's own copy), and writes the answer by gate under the declared names, `busy` first when its gate tree is held (exit 75), or in its `commits` mode the commit check's problems for a range. It refuses a missing or malformed input in a sentence, and a variable left in a shell changes nothing without the flag (INTEGRATE1j part 1, D215).
- For contributors: the merge tool's declared runner now answers integration's other three modes. `plan` says which gates a run would run, keep on a pass that stands (naming its commit and tree) or defer, by the queue's own scoped choice, and runs nothing. `run` runs that plan and answers each gate with the composition it ran with, kept beside its log, and the failures read from it. `probe` repeats one failure of a run as its gate composed it, the failing test's whole class under the gate's run settings, and refuses where the composition at its commit would differ. `DAORIS_VERIFY_GATES` narrows a run or a plan to named gates. A run that started and did not finish, for example where `npm ci` failed, now answers that it did not finish rather than writing nothing (INTEGRATE1j part 2, D215).
- *Accept all* on a line of work no longer calls a part "redone" by a later one, or offers to leave it out, when the two conflict but the earlier part has work of its own beside the conflict: that is said as a conflict with the later part, naming the files, with no way to leave it out (leaving it out would lose its work), on the Accept ask, the parts strip and the terminal's plan, in English and 中文. A part the later one makes redundant is still named superseded (ACCEPTCONFLICT1, D167).
- For contributors: the CI between releases now clears a known-red finding from a passing verdict it kept instead of running, under the rules of a pass it ran: the kept verdict stands exactly on the run's tree, is of the same gate, and the run's own commit descends from where the finding was last seen failing. A test's finding needs a readable trx of the kept run listing the test passed, else it stays open and the run says so. The cleared entry records the kept verdict beside the clearing (CIFINDINGSKEEP1, D207).
- An update staged to install when idle now holds every start Daoris makes on its own while it waits for sessions to end, not only quests: a helper an agent asked for, a partner's piece, a second opinion's pass, a sent brainstorm or meeting, an automatic landing, a conversation's hand-over, the tidy of old branches and the wake of conversations waiting for an account. Each is said once as the update's wait, naming how to let work start meanwhile (`update --cancel`, or *Not now*), and starts as soon as the drain ends or is cancelled, so the close no longer cuts work it started late (DRAINHOLD1, D156).
- For contributors: the merge tool now refuses, before it resets, checks out or removes anything, to work through a scope tree, gate tree or pruned worktree that git binds to another checkout (a shared `core.worktree` under worktree-specific configuration), and says where to move the value; the prune keeps such a tree with the same sentence (GITWORKTREECONFIG1, D51).
- Daoris no longer removes, lands, brings up to date or replays a session's tree that git binds to another checkout. With worktree-specific configuration on (`extensions.worktreeConfig`), a `core.worktree` in a repository's shared git configuration makes git read every linked tree as that folder, so a reset or an index write run through such a tree acts on your checkout. Each of those presses, the clean-up's list and the look's tidy now keep the tree and say what git reports, which `core.worktree` binds it and in which file, that nothing was removed, reset or written, and to move the value into the owning checkout's own worktree configuration or unset it; a resumed session does not go on in such a tree either. Daoris never rewrites the configuration itself (GITWORKTREECONFIG1).
- Opening a session tree under that same configuration now refuses, saying what binds it, and takes back the tree and branch it just made, so no session starts in a tree whose git would act on your checkout (GITWORKTREECONFIG1).
- When an adopter's `AGENTS.md` is over the 32,768 bytes Codex reads, `daoris check` now says what to trim, not only that it is over: how many bytes over, the size of your own part against the generated doctrine region, and the region's three largest rules, so you can tell whether to shorten your brief or split a rule to the on-demand tier. It stays advisory and never fails `check` (CANONSIZE1, D28).
- A landing rule in `driver.json` can now carry `integrate`, this machine's half of merging a repository's line, and Daoris keeps it but does not merge by it yet (INTEGRATE1d, D215). A rule carrying it is refused in a sentence on a merge rule, beside a plugin or the rule's own `squash`; with `request: done` where `autoAccept` is off or `gates` is not `declared`; with `request: steward` without declared gates; and with `unconfirmed: land` where no landed route verifies the line. A file whose `integrate` is refused still lands as the branch rule it is. A Setup edit to a form that cannot carry it is refused instead of dropping it. `driver.json` also gains `integrationGates`, the integration declaration accepted for each repository by its blob.
- The Workflow tab now draws the integration as a step after the landing where a repository's landing rule carries `integrate`, saying who requests it, whether it runs the declared gates and what a conflict does, in English and 中文, and marks it declared only. Choosing a workflow whose graph integrates refuses a repository whose declarations cannot carry it, each case in its own sentence naming the Setup row, and Ask Daoris's workflow card says which repositories integrate with no gates (INTEGRATE1r, D215).
- The installed knowledge index now stays current with the checkouts it serves: a decision or other record merged into a registered repository becomes searchable within a minute, where it used to wait for a restart or a manual refresh, so a fresh chat finds the newest decisions. The repository list and the refresh answer now say when each repository was read and the commit it was at (KNOWCURRENT1, D24).
- While a staged update waits for running sessions to end, a terminal's take-back, stop or answer to a running session is no longer held until Daoris restarts: its Confirm in the window runs it, and a terminal can connect and send it. A press that would start more work, such as a conversation, a helper or a landing, or a setting that would let one start, still waits for the restart, or for *Not now*. Once the update is installing, every press waits as at a close, and work begun at that last moment keeps the update waiting instead of being cut off. A press the window says is confirmed always runs. The update's state now says since when it has been waiting (DRAINHOLD1).
- A confirmation held while an update waits for running sessions to end now says what it waits for (how many sessions and turns) and since when, and offers *Install later* (稍后安装) in place, which holds the update for that build so the confirmation can be pressed again. The publish's `--stage` now says that the install drains this way and how to stage the build *not now*.
- While a staged update waits for running sessions to end, a terminal's take-back, stop or answer to a running session is no longer held until Daoris restarts: its Confirm in the window runs it, and a terminal can connect and send it. A press that would start more work, such as a conversation, a helper or a landing, still waits for the restart, or for *Not now*; once the update is installing, every press waits as at a close. The update's state now says since when it has been waiting (DRAINHOLD1).
- A window whose page is blank, or broken past what the page's own error screen catches, can now be reloaded from the tray icon's menu (*Reload the page of every window*, in English or 中文). It opens the page again in every open window and leaves the service, the driver and every running session running; each reload is a line in the machine log.
- A session's tree made again on its branch after it was gone now carries the same read-only copies of your checkout's declared `local/` files and the same installed dependencies an opened tree does, so its checks run as they do in an opened tree. The record of the remake says what was copied and what was not, and the session's agent is told the same; a remake cut off while copying leaves the session's branch with its commits (TREELOCAL2, D216).
- A session's handback is now a record anyone on the work can read whole (HANDBACK1, D219). The note a session closes its quest with is
  kept naming that session, and `daoris session handback <session|quest>` and the connector's `handback_read` answer one quest's
  handback, open or closed, by the quest's id or the session's: its note, how it answered each requirement, when and by which session. A
  closing note that only points elsewhere, such as at the session's last message or a commit with nothing said of it, is refused, and the
  session is told to put the handback itself in the note.
- A driven session's tree guard now also refuses a shell command that writes outside the session's tree: a redirect, `tee`, `cp`, `mv` or `rm` in Bash, and their PowerShell counterparts, each target placed after any `cd` the command makes, get the same sentence an edit outside the tree gets. A command it cannot read, such as a target made by a variable, is left to the agent's own permission check as before (TREESHELL1).
- A session's tree now opens with the machine-local files its repository's gates read, copied read-only from your checkout, so a leak scan there runs with your private pattern list instead of its built-in patterns alone (TREELOCAL1, D216). The sensitive scan's `patternsFile` counts, as does any other file under `local/` that `daoris.gates.json` names in its new `localInputs`. Git ignores the copy, and it goes with the tree. The tree's opening names what was copied, and says why a declared file was not: your checkout lacks it, it is outside `local/` or git does not ignore it, or the copy failed.
- A landed session's tree whose only extra files are build and check output is now tidied with its landing instead of kept (TIDYOUTPUT1,
  D218). A repository declares its own output in `daoris.gates.json` under `integration.scratch`, and a project's `bin`, `obj` and
  `node_modules` count as output wherever they are; any other ignored file a session wrote there, a `local/` note among them, still keeps
  the tree and is named.
- A window whose page fails while drawing no longer goes blank. It says, in English or 中文, that this window's page stopped on an error, what the error was in one line, and that the sessions, the driver and everything else behind it go on, and offers *Reload the page*, which draws the page again without ending them. The machine log keeps the failure as a `page.error` line (PAGELOOP1).
- A driven session whose quest has closed now ends and frees its seat even when its agent scheduled its own next turn (RUNENDS1). The session no longer sends its go-on to a closed quest, and no longer waits for a turn its harness started that never says its end: a turn that is still speaking, running a command or waiting on your answer to a permission is never cut, and one that does nothing for five minutes with the quest closed is left, said in the session's record, in English and Chinese. Words you sent that had not yet reached it come back to wait for its next run, and none is sent after it ends. A session whose quest still waits is unchanged.
- A driven session's heavy test run and the merge queue's heavy gates now share one admission on the machine, so a session's focused test run beside a queued candidate no longer doubles the candidate's gate times into timeouts and unresolved flakes (HEAVYQUEUE1). `daoris gate run -- <command>` runs a long test command as such a run, and a driven session is told to use it; a run that has to wait says what it waits for (who holds the machine's heavy-run places, and for how long), never times out, and a session waiting shows *waiting for the machine to admit its heavy run* on its page.
- A terminal that finds the service busy now says so, instead of saying a variable is missing. The status door and a read are asked a second time after a second; the refusal names the address it tried, the bound, that it asked twice, and that `DAORIS_SERVICE_URL` is not the cause where the address came from the home's own record. A press that changes something is never asked again blindly, and says what to look at before you press it again (SERVICESTALL1).
- A landing's replay settles two more things the merge tool already settled, and says so in its words: a table the repository declares to merge by rows (`daoris.gates.json`'s `integration.merge`, `by: rows`) keeps a row each side added at the same line, and a heading or note label that a union-merged record joined to the line above is set apart by a blank line in a commit on top (INTEGRATE1c). The merge queue records a branch whose work the candidate already holds as contained, in the main line or in an earlier branch of the batch, instead of setting it aside as a merge it could not make.
- For contributors: a merge-queue wait whose request `--drop-batch` took off, while queued or while its candidate formed, now ends (exit 1) saying so and whether main holds the branch's tip anyway, and a wait whose request is in no record of the queue ends too, instead of starting a runner every few seconds for ever (QUEUEWAITEND1). Only the repository's main checkout previews, queues, drops, rechecks or runs the queue, and a tree's copy of the tool never runs it; the queue's gates no longer take the tool tests' variables or the tool's own switches from the process that started the runner (QUEUETESTLEAK1).
- For contributors: every gate, probe, re-run and rehearsal the merge tool starts, and the repository scripts it runs (generated records, `npm ci`), now gets the tool's start environment without any `DAORIS_*` name, git's repository-locating variables and the tool's `MERGE_BRANCH_*` switches, so a shell holding the install's home no longer reaches the gates of the runners it started; the machine's admission is still found from the home the tool read at its start (INTEGRATE1a, D215).
- Deleting the quest an ask published to a receiver you named no longer makes the driver publish the ask again to the repositories of its routing proposal. The ask stands with no quest and says so, for you to publish or close, and the delete's answer says what the ask now is (QUESTDELETE1).
- A session in a tree of its own is now told that git's stash is shared with the repository's checkout and every other tree, so it sets work aside with a commit on its tree's branch and never uses `git stash`; a session in the repository's own checkout is told nothing of it (STASHSHARE1).
- The usage report gains a *Driven sessions* section: each driven session's repository, adapter, models, turns, minutes, calls, tokens read anew, read from the cache, written and written out, and peak context, newest first, rolled up by repository and by adapter and model with the cache read per call; a session with no `turn.ended` is said so, never as zero (USAGECOST1).
- The machine log now records the models an actor ran and the choices it passed as lists of names instead of a program type's name, so the usage report can count models (LOGCOLLECTION1). A held quest's passed choice is logged when it first passes and when what was passed or why changes, not at every look: the install wrote 10,488 of these lines in one day.
- A connector tool called without an argument it requires is refused in plain words: the answer names the missing parameter, any name the call gave that the tool does not take, and every parameter the tool takes, so an agent corrects its call at once. The machine log keeps it as a `tool.refused` line, no longer an unhandled-exception error that the usage report counted as failed; an `ArgumentException` a tool's own code throws is still an error (CONNARGS1).
- Empty-tree cleanup skips directory links at every scan level, preserving links and empty folders outside its managed tree home (TREELEFTLINK1).
- Managed doctrine now requires documents and skills to have a portable source in their repository or their coordinator's managed store. Daoris includes a repository-owned Codex troubleshooting procedure.
- Merge-queue failure isolation preserves a .NET gate's existing filter, and requeueing an unchanged tip waits for its new result while retaining its previous hand-back (QUEUEFILTER1, QUEUEWAIT1).
- Conflicting current and legacy log folders no longer crash the desktop, browser, driver or service while their logger is being created (STARTLOG1). Logging is disabled for that process without choosing, writing or pruning either folder; other home-entry conflicts still report their normal refusal.
- Going on now with another agent, from a session waiting for an account's limit to reset, now asks that agent for its own choice (PRESSMODEL1,
  D163). The press carried the model of the part before to the new agent, which could refuse it, so the part ended before it began and
  the quest stayed held. It now asks the model Build lists for that agent, else the agent's own default; a model the agent refuses is asked
  again on its next choice and on its default; and a quest the old behaviour left held goes on by itself at the next look.

- A session cut off by an account's limit is no longer carried on by an agent its role does not list (WALKAGENT1, D206). The carry-on of
  such a quest took the machine's older single-agent setting instead of Build's choices, which could carry it to an agent outside its role
  with the prior agent's model. The carry-on now follows Build: it goes on with Build's first choice that can run,
  asking that choice's own model and effort, and where none can it waits for the earliest reset and resumes its own conversation then.

- A session held for an account's reset no longer reads *completed* (LIMITSWITCH3b, D137). Where Daoris holds a finished session's words
  for a cooling account, its rail row, its page's head and the terminal's `sessions` list say *waiting for a limit to reset* (正在等待额度重置)
  in place of the state it ended in, with its time and account on the line beside it; the record itself is unchanged, and a finished session
  with nothing held still reads completed.
- A keyed destination open can be retried without creating a second session, even after its waiting words are taken (FOUNDATION1 row d-i, D212).
  A deleted destination answers `gone`; its predecessor cannot resume while that destination stands.
  Unreadable successful replies stay held for recovery, including valid JSON with missing destination or transfer data (OPENANSWER1).
- A conversation you picked an account for keeps that pick even when its own conversation is lost (PICKLOST1, D212). Where its limit has
  ended it and the account you picked is cooling, Daoris now waits for that account instead of going on with another, and goes on there
  afresh once it is ready, still on the account you picked. A lost conversation you picked nothing for goes on with another account as before.
- A running session stays stoppable, and stays marked as running to other Daoris windows on this machine, when a second start of the same
  record ends beside it (SESSPROC1). A refused or abandoned run used to take the live process out of the running list and delete its
  marker as it ended, so *Stop* found nothing and another window could mark the record stopped while it ran.
- A word Daoris itself said to a finished session no longer waits days for that session's cooling account while another account is
  ready (LIMITSWITCH3, D137). A rebase request after a landing conflicted, on a session whose quest is closed or still open, goes on
  at once as a new part on the ready account, handed Daoris's brief and said as Daoris's words, not yours; when every account of its
  agent is at its limit it waits for the first of them and its row says which. A rebase request whose commit the line already holds,
  because the work landed another way, is dropped instead of waiting.
- A word you or Daoris says to a conversation or a session is written to its agent only once its record has confirmed it was marked as tried
  (FOUNDATION1 row p, D212). Where the record cannot confirm, because it was refused, would not answer or lost its answer, the word is no
  longer sent anyway: it waits on its record, and the conversation says so (*Messages you sent … never reached it … its record did not mark
  them attempted, so they wait there for the session's next go-on*, in English and Chinese), and it goes at the next go-on, once. A go-on
  that carries several words goes with only the ones the record names, so a word you took back in the moment it started no longer goes. And
  an answer a helper or a partner already handed, or a message Daoris already said, that its sender says again after it was taken is
  answered as already kept, so it no longer arrives a second time, for a week after it left.
- A conversation you picked an account for keeps that pick when Daoris moves it to a new part (PICKCARRY1, D212). Going on with Daoris's brief,
  a part opened after the conversation was lost, and a hand-over or limit move that lands on the same account of the same agent each carry the pick
  to the new part, so it too waits for that account while it cools instead of going on with another. A hand-over to another agent, and a
  conversation Daoris chose the account for, keep no pick, as before.
- *Go on with Daoris's brief* no longer fails on a conversation whose account is cooling while another account of its agent is ready
  (FOUNDATION1a-iii, D212). It opens the new part on the conversation's own account where that is ready, and on another account of
  the same agent where it is not, as the press you chose a new part over waiting is meant to; a conversation whose account you picked
  still waits for that account. A conversation a limit ended, whose agent's accounts all cool, now goes on by itself with its role's
  next choice on another agent where you allowed one, as one that was still running already did. A limit's move no longer counts a
  second start it never made.
- A conversation you picked an account for now waits for that account when it cools or reaches its limit, instead of going on elsewhere
  (FOUNDATION1a-ii, D212). Picking an account when you start a conversation, from the terminal, or when you hand one over, is now
  remembered on this machine: where another account of the agent is ready, the conversation still waits for the one you picked, says
  when it resets, and goes on in its own conversation then. A conversation whose account Daoris chose, whether you named an agent or
  an agent asked for it, and one started before this change, go on on another account as they did.
- A word you say while Daoris waits to try again after the provider failed is no longer lost when the next try meets the account's limit
  (AGENTERRORS1b2, D210). It no longer reads *it may have read what you added; say it again*: it goes on with the conversation once the
  limit lifts, in its own conversation on its own account, or in the new part another account opens, handed with Daoris's brief, and
  arrives once. The words of the turn that failed are not sent again.
- Deleting a conversation, or clearing a closed quest's history, now takes every file Daoris kept of a session (SESSFILES1, D153). Three
  were left behind on this machine, however small: the box of a move a limit made, and an agent's ask to hand a session over with its
  state. A workspace's clear takes them too once their session is gone and nothing has touched them for an hour, and counts them in
  what it freed. Nothing running is touched.
- Words you write to a session that is still winding up, and that Daoris's desktop holds until the session ends, no longer land twice when
  the desktop restarts in between and the sender says them again (FOUNDATION1b, D137, D188). A held word now keeps the key its sender gave
  it, its level, its files and its display choice across the restart, so the repeat is answered with the word already kept, and a word
  forwarded to the conversation its session went on in goes there at the level it was said at.

- In 中文, the supervisor's and the steward's appointing screens and refusals now say 角色 for a role, as Settings already did, where they said 职责
  (FOUNDATION1u, D212). Where a terminal Daoris started is said to be for an appointed role, it says 任命的角色. English is unchanged.
- A partner's session is now drawn as a partner (FOUNDATION1, D203): its row and page are titled *Partner* (搭档) where they used to say
  *Helper*, since the partner's record also serves another session. Nothing else about it changes: like a helper, a partner takes one turn,
  shows no message box and offers no act that takes words.
- Words you write to a finished session whose account is cooling no longer wait days for that account's reset while another account
  is ready (LIMITSWITCH1, D137). For work that is open or taken, they go on at once as a new part of the same session on the ready
  account, handed Daoris's brief, as work cut off by a limit already did, and arrive once. Only when every account is at its limit do
  they wait, until the first of them is ready again. Such a session's row and page now say *Waiting for a limit to reset: it resumes by
  itself at {time}, on {account}*, in English and 中文, instead of only that it completed.
- A conversation, and a closed quest's session, whose account is cooling now go on at once on another ready account too (LIMITSWITCH2,
  D137): the words you write to it open a new part of it there, handed Daoris's brief, and arrive once; only when every account of its
  agent is at its limit do they wait, until the first of them is ready again, and its row says which. Ask Daoris keeps waiting for its
  own account, and a conversation whose account is signed out, refused or gone still waits for your press. The move a conversation makes
  after its account's limit now chooses its account once, so it no longer counts a start it never made against another account.
- A session's page now draws its whole line as one conversation (SWITCHCTX1c-i, D167). After a move or a hand-over, the parts the
  one you are on continues are drawn above it, oldest first and read-only, so the new part no longer opens empty under a brief as if it
  were a new session. The three nearest are drawn and a press (*Show the part before*, *Show 2 earlier parts*) draws up to three more; a
  part running alongside stays in the *Parts* strip; pressing a part there attends it, scrolls to it and hides the parts after it. One
  line closes the old part and one opens the new, and the account's opening line sits folded under it. Moves and hand-overs now read as
  a new part of the same session, saying what the new part was handed (Daoris's brief or record, not the agent's own turns), in English and 中文.
- A second opinion, a helper, a partner and a brainstorm now run on the model you gave their actor (MODELROLE1e). Set it in the
  terminal with `daoris role set opinion|helper|partner|brainstorm "<agent> <model> <effort>"`; the page's editors for them are
  still to come. The rule you set for second opinions, helpers and partners and the agents a brainstorm names still decide who may
  answer and in what order, so another maker's agent still reads first, and the same agent on a stronger model reads as *the same
  agent, fresh: opus*, never as an independent reading. A model an account does not offer is passed for that account and the agent's
  next choice is tried; if its agent refuses the model when it starts, the second opinion, helper or partner asks again on another
  account or choice and answers once. A brainstorm's voices are planned once, and a voice that cannot run is dropped, never replaced.
  Where Build or Chat has an order of its own, Daoris's offer to hand a session over names that order's next choice on another agent
  (*Build's next choice is 2: Codex · gpt-5*), and an agent's ask to hand over under *on* goes to the same one; nothing is handed over
  without your press under *ask* or *on*.
- When the provider behind a chat or an Ask Daoris conversation fails for a moment, such as `API Error: 529 Overloaded`, Daoris now
  tries again in the same conversation instead of ending the turn as an error (AGENTERRORS1b). The turn stays one turn: Daoris waits
  1, 2, 4, 8 and 16 minutes before its tries and says so once, and the agent's work and your words are never sent twice. A word you
  say while it waits goes at once, in one prompt with Daoris's note that the provider failed. If the provider keeps failing after
  five tries, the turn ends saying so, and your next word is a turn of the same conversation. A limit met on a try moves the
  conversation or waits for the account as a limit does, without sending again words a try already carried.
- The steward's desk is built and the steward is still not offered (STEWARDROLE1c, D209). Nothing you use changes until its
  activation. Once it is, any session or terminal can ask the steward for one of its acts with
  `daoris steward request <act> <target> "<why>"`, and needs no key to do so. A request grants nothing: the steward reads it
  as the asker's words and either makes the act itself, which closes the request, or declines it with a reason. One asker may have
  ten requests waiting and the desk a hundred. *Notifications* shows the desk under the steward's line: each request, its words as
  written, and whether it waits, was done or was declined, with the steward's reason.
- A chat or Ask Daoris conversation whose agent refuses its model on one account now opens on the next account or choice in the same
  press, instead of running at the account's default model (MODELROLE1d2). Your first words, and anything you type while it moves,
  reach the new conversation once, and the window follows it. If nothing can run the model, your words wait on the conversation that
  did not start. Going on with such a conversation later starts it afresh by your Chat or Ask Daoris order; one you started on an
  agent you picked never goes on with another agent. A conversation moved by its usage curve now goes only to an account that offers its model.
- A second opinion's findings on a chat's work now go back into that conversation (CHATFLOW1e). They arrive as their own turn,
  shown as *Another agent's findings*, only once a turn has ended, so they never cut into one. A word you sent after asking for
  them goes first, and the findings are then yours to read rather than queued behind it. A chat that has ended goes on with them
  in its own conversation. Its answers are read at that turn's end, and a fix is read again once. Where a word of yours reached that
  turn, its answers are yours to judge and nothing is read again. Accept still lands nothing until you press it.
- A terminal's change that waits for your Confirm and rests on a plan now has *Look at it now* on its card (CONFIRMWAIT1c): a land
  opens its session's review, a set-up its repository's page, a sweep or a bring-up-to-date its workspace's Branches, and a history
  clear the workspace, quest or ask it clears. You see what it would act on as it stands now before you confirm a change asked hours
  ago. The card keeps waiting meanwhile.
- A Build choice whose model Claude Code refuses on one account now runs on another account on its pipe door too (MODELROLE1c3).
  Daoris remembers the refusal for a day, and the session it ended is not counted as a failure and sends no notice. Words you said to
  a session refused that way go on at the next look, on another account. A session that never started because its agent did not
  offer its model now reads *not started* in the session list and on its header, never as a failure, and says which agent, model
  and account. A teammate's copy of it names no account.
- A session that asks its own repository for work is now told how a repository asks itself (SELFASK1). Before, the refusal said
  only to use its backlog, so a chat ran its rows one sub-agent at a time in its own tree. Where the repository declares lanes, the
  refusal names them and how to address one as a quest, each a session of its own. Where it declares none, it says a
  `daoris.lanes.json` with a steward lane is what lets the repository hand its own work out, and the `registry` tool's row for that
  repository says the same.
- A session's agent may now ask Daoris's own agents for help without waiting for your yes (HELPERDEFAULT1). Where you set no
  helpers rule for a repository or its workspace, a helper it asks for starts at once if it is one of the agents Daoris has set up and
  signed in on this machine; one it names that is not is refused, and the session reads why. A rule you set still wins: *Ask me* still
  waits for your yes and *Not offered* still offers none. To keep a workspace on *Ask me*, set it on its Setup or run
  `daoris place helpers --workspace <name> --mode ask`.
- A session's own git now reads its tree with long paths, as Daoris's own git does (TREELONG1). Before, a committed file whose path
  passed Windows' 260 characters in a session's tree, deeper than your checkout, showed as deleted in the session's `git status`,
  and an agent's `git add -A` could commit the deletion. It is handed always, as Daoris's own git calls always pass it, and the start
  reads no git configuration for it.
- The steward's acts are built and the steward is still not offered (STEWARDROLE1b, D209). Nothing you use changes until its
  activation. Once it is, the steward you appoint under Settings → This Daoris → *Roles* can drive a repository or stop driving it,
  give its sessions trees of their own, hold or resume it, stop a quest's session, finish one that waits with nothing said to it, and
  try again a quest it stopped itself. It never accepts or closes a quest. It drives only a repository whose landing does not push and
  whose sessions open trees of their own, and Daoris never starts a session in your checkout because of its act. Each act is recorded
  as the steward's, never as yours, and listed in *Notifications* with your own press that reverses it. A quest it stopped shows in
  *What needs you* as *Stopped by the steward* until a *Try again*, its or yours. `daoris steward` is its verb, run only in its
  tab.
- The steward's door is built and no role is offered yet (STEWARDROLE1a-i, D209). Nothing you use changes until the steward's
  activation. Once a role is offered, *Appoint…* opens a tab of Daoris's terminal panel that runs Daoris's own pinned Claude Code,
  checked against the bytes its install verified, never the `claude` on your PATH. It starts on a configuration Daoris writes, with
  no hooks, plugins or instruction files, and signed out until you sign in once in that tab. While that tab is open, a second
  *Appoint…* asks whether to add the role to it or give it a terminal of its own. Turning one role off leaves the other answering,
  and closing the tab ends every role it held. `daoris role brief` prints what each role does and never does, and a role's
  tab runs only its roles' verbs and the reads they need. The holder key's variable is now `DAORIS_ROLE_KEY`.
- A terminal's change that waits for your Confirm in Daoris's window now still waits after Daoris closes or restarts for an update
  (CONFIRMWAIT1a-ii). Daoris keeps it on this machine and, when it starts again, checks it as if it were asked again. Its card then
  names what sent it as the record says. One that cannot be brought back is said once in *Done and failed*, with how many. A
  change that carries a key, such as wiring a workspace to a remote, says on its card that it does not wait across a restart.
  Confirming while Daoris is about to restart does nothing, and the card says the change still waits.
- A terminal's change that waits for your Confirm is checked more closely before it runs (CONFIRMWAIT1, Codex's read of the
  design). Confirming refuses it with its reason if any of these moved while it waited:
  - the commits it would land, sweep, hand off or bring up to date, even when there are as many as before;
  - the tree it would discard, even when named by its folder;
  - the pause it would release;
  - where its repository's name points;
  - the bytes of the files a terminal attached.

  The terminal names the change's request at once, before Daoris has checked it. It can read or take back the change for as long as
  the change waits, even after Daoris restarts or `run/` is cleared. If Daoris cannot keep your answer, nothing is done, and the card
  says so and still waits.
- A chat's *Accept…* now waits for the second opinion its repository's rules name (CHATFLOW1d). The first press asks it and says
  so; press Accept again once it settles, and a notice tells you when it has. A press made while a turn is running, or while another
  window holds the conversation, says so and lands nothing, and a commit made while the work was being judged is never landed under
  that judgement. Words you send while Accept is landing wait and go once it answers. Where the rules ask for a look, a chat's review
  says no conversation can set one up, and *Accept without the look…* lands its work at the commit it stands at, with your words;
  `daoris tree land <session> --without-look "<words>"` does the same (CHATFLOW1d2). Both say why in your language.
- A chat that works in a tree of its own now runs its repository's workflow (CHATFLOW1c). Its session's *Workflow* view draws the
  run: your turn to talk, the commits beyond the line waiting for you to accept them, and its work landed at the commit its tree
  stands at. A hand-over goes on in the same run. Its checks are shown and marked *not yet enforced for a conversation*, and its
  second opinion reads *not asked for a conversation's work in this build yet*, since Accept lands it with none for now. A
  conversation whose repository chooses a named workflow says so once when its tree opens, and Accept follows that workflow's
  landing. If the workflow could not be bound, Accept says why and lands nothing. A repository whose workflow is a graph runs none
  for a conversation yet, as before. `daoris workflow run` prints the same.
- A session's *Workflow* view now says in your language why no workflow runs for it (CHATFLOW1a, CHATFLOW1b). Before, it showed
  the driver's English sentence, in Chinese too. A chat in your checkout says its changes are yours to commit, and that a
  conversation with a tree of its own is how work gets a workflow. A chat in a tree of its own says this build reads no workflow
  for a conversation's work yet. Ask Daoris, a reviewer, a helper, a partner and a teammate's session each say why they run none.
  Where the service did not answer, *Try again* reads again. A chat that took a quest shows that quest's run, after a hand-over too.
  `daoris workflow run` prints the same sentences in English.
- A terminal's change that waits for your Confirm in Daoris's window no longer ends by itself (CONFIRMWAIT1a-i). Its card says it
  waits until you answer and whether a terminal still waits on it; there is no two minutes, and no ten. When you confirm it, Daoris
  first checks that what it rests on has not moved while it waited (the session, the setting, the branch, the plan it would act on);
  if something moved, nothing is done and the card says why. If Daoris cannot check just now, it keeps waiting and you can confirm
  again. Ten may wait at once, and the terminal that sent one can take it back with `daoris press withdraw <id>`. A change taken
  back after you saw its card appears in *Done and failed*.
- A terminal's change that waits for your Confirm in Daoris's window now names its request at once (CONFIRMWAIT1b). The line says
  the request's id, that `daoris press result <id>` says how it ended, and that `daoris press withdraw <id>` takes it back.
  `--wait <minutes>`, 0 to 30, says how long a verb waits for your answer, and `--no-wait` returns once it is asked. Ctrl+C still
  takes nothing back. The window's half follows: until it lands, a request still ends unanswered after its two minutes, and
  `withdraw <id>` says that this Daoris cannot take one back yet. Then the new `withdraw <id>` takes back a request that still
  waits, never one you already confirmed. A request still waiting when the verb stops ends the verb with exit 1, and `result <id>`
  keeps it for up to thirty days.
- When a driven session's provider fails for a moment, such as `API Error: 529 Overloaded`, Daoris now tries again in the same
  conversation, after 1, 2, 4, 8 and 16 minutes, and says so once (AGENTERRORS1a). Before, the run failed, counted against the
  quest, and went on in a new session that lost its conversation. A word you say while it waits goes at once. If the provider keeps
  failing after five tries, the session waits for your words, which go on in the same conversation; it counts no failure against the
  quest and cools no account. This covers sessions on the protocol door; conversations and other doors follow.
- A session held after its provider kept failing now offers *Try again*, which goes on in the same conversation, and a later run
  that keeps failing is held again (AGENTERRORS1a2). While Daoris waits to try again, the session's head says when. A word you
  added during a turn that the provider then refused, and a failure while the session opens, are tried again the same way, instead
  of leaving the session waiting on you or failing it.
- While Daoris waits to try again after a provider failure, a word you say waits for the next try instead of going on its own, and
  a word the agent may already have read is never sent again, even when the connection drops (AGENTERRORS1, Codex's read of D210).
  Five tries stay five when queued words take a try's turn over. A session resumed after another repository answered it, and your
  word to a finished quest's session, are tried again too. A limit or a refused sign-in met as a session reopens now cools or marks
  its account, as one met in a turn does. The conversation keeps your own quotations of the provider's error as written.
- When a repository's own git hook refuses the merge commit as you accept a session's work, Daoris now says so (HOOKMERGE1). It
  says that the hook refused it and nothing conflicted, and quotes what the hook printed. Before, it said only that git would not
  merge. Daoris still runs the repository's hooks and never skips them. Change what the hook refuses, or merge the branch yourself.
- The README is now the landing page on GitHub and on npm, which shows it as the `daoris` package's page (GITHUBDOCS1). It opens
  on what Daoris is: a quickstart, what is in the box, the packages, the status and the rules a coding agent most often gets wrong,
  with every link working off GitHub. The full reference of commands and the manifest moved to `docs/guide/README.md`. `llms.txt`
  and `context7.json` point coding agents at the adopter documents and carry the same rules. The package now ships its changelog
  and names its keywords and repository.
- The window is on the desktop kit's Shenora 0.24 (SHENORA024), from 0.22. Nothing you see changes.
- The window no longer stops answering while the session list works out where each session's work went (NOBLOCK1). That
  look, a repository's heavy-run slot, a conversation's first words, Ask Daoris's proposals and the tools list now show what
  the window already had at once, and fill in when the work is done. Typing is no longer held up by them.
- A finished session's tree now goes an hour after Daoris keeps its record, rather than after 14 days (KEEPSIZE1b). The record keeps
  the tree's commits and their subjects, the files they changed, how it landed, and the names of the scratch files it left. The
  commits stay reachable on a recovery ref wherever the line itself does not hold them, a squashed landing's included. A session's
  own scratch goes with its tree. A tree whose record could not be kept yet waits for it, past its days. *Keep each folder whole*
  now keeps a finished tree for its days, its record kept all the same. *Free up space…* says which folders have their record kept,
  which wait for it, and which came from before this version. Before a finished tree's folder goes, Daoris checks
  again that its commits are still held, and keeps it where they are not. The *Disk space* card says how many folders wait for their
  record, or for the registry to name their repository's checkout, and *Free up space…* lists each folder with what holds its commits.
- Trees set aside before Daoris's folder layout moved are now removed at their days, like the rest (KEEPSIZE1a). Until now they
  stayed under the old place for good. The *Disk space* card counts them under *Set-aside trees* rather than *Everything else*, and
  *Free space* and `trees list` name them.
- Ask Daoris: the first words you send after *New chat* now go to the new conversation (HELPNEWCHAT1). Before, they could go back into
  the conversation you had just finished, and pressing *New chat* again could stay on *opening Ask Daoris…*. While the finished
  conversation winds up, your words wait as the new one opening, then open it. The machine's look at its sessions also no longer
  counts or reads trees that were tidied away.
- A session's *To the top* and *Back to bottom* are now arrows alone, so they no longer cover the messages under them. Their
  names show when you point at them, and a screen reader says them.
- A conversation whose agent has no account left now goes on with the next choice you set for it on another agent (LIMITGOON2).
  When every account of its agent is at its limit, a Chat or Ask Daoris conversation goes on with Daoris's summary of it and your
  waiting words, and says once which agent it went on with. It never moves to an agent you did not choose for it. A conversation on
  an agent you picked yourself, or with no other choice that can run, waits for its agent's accounts and says why. Ask Daoris's
  conversation goes on in the same workspace.
- A session whose landing replayed its commits onto the line now leaves *To review* and *What needs you* once its work is on the
  line (REVIEWLANDED1). That includes a landing on a branch you merged and deleted. Its tree is tidied without `--force`, and its
  commits stay at a recovery ref. A session that made new commits after its landing shows only those as work to land, and
  `trees remove` names them.
- For contributors: a branch now lands through a merge queue (CISCOPE1e). Commit the records on the branch, then run
  `node tools/merge-branch.mjs <branch> --preview` to read the merge, then `<branch> --message <file>` to queue the tip you
  read. A runner in the background merges up to eight queued branches in a worktree of its own. It runs only the checks and
  suites they reach, and moves `main` forward only when they pass and the checkout is clean. A branch that breaks something is
  found by the failure itself, run after each branch in turn, and handed back with why. A check that fails on `main` itself
  stops the queue until a commit fixes it or `--queue --recheck` finds it gone. `--queue` shows where everything stands.
- The supervisor's scope and overrule window are built, and the supervisor is still not offered (SUPERVISOR1e, D208). Once it is,
  a workspace's Setup has its own *Supervisor* row, appointing one for every repository of the workspace, one added later included;
  a repository's own supervisor wins over its workspace's, and its row says when the workspace's covers it. When you appoint one you
  choose how long its answers wait for your overrule, from 1 to 60 minutes; five unless you choose another.
- The supervisor's bounds are built, and the supervisor is still not offered (SUPERVISOR1b, D208). A session's agent can mark a
  question as yours alone (a sign-in, access, spending, deleting, a document that asks you, or your own taste): the supervisor never
  answers it, even if the mark comes after it chose, and the question card says *Asked of you alone*. The supervisor can leave a
  question to you, and the card then says why, with its reasons and their sources, above the answers. It never answers a third time
  in a row with nobody between, counted with helpers' answers as one line.
- The supervisor's door is built and not offered yet (SUPERVISOR1a-ii, D208). A repository's Setup → Driving has a *Supervisor*
  row that says it is not offered yet; once it is, *Appoint…* asks you once, then opens the supervisor's terminal as a tab of Daoris's
  own terminal panel with a key no page, clipboard or file ever holds, and *Notifications* says each appointment with *Turn off*. An
  appointment lasts until Daoris restarts. `daoris session supervise` is the supervisor's verb, run only in that tab.
- Groundwork for the supervisor, a role you will appoint to answer a session's question on your behalf (SUPERVISOR1a-i, D208). A
  session that goes on with no words of yours, a helper's answer or Daoris's alone, now says whose words they are, never *your answer*.
  Nothing is offered yet and nothing you see changes: its answer can only be kept as the supervisor's, never as yours. Your own
  words to a parked session now take back any supervisor's answer waiting on it.
- For contributors: the CI's watch now runs on a schedule (CISCOPE1d). Every night it runs every gate whole, the rehearsals
  included, and it catches up a missed night at its next start. Each `Process` half is run whole at least once a day. Failures
  it finds are kept as known red, by test, until a later commit passes them. The install's stage now also needs a finished
  background run on that commit's exact tree, a clean checkout and no overdue daily run, and it names `--ci --stage <commit>`
  where any is missing. `--ci --night` runs the night by hand. Each stage is recorded, and a stage says what it brings since
  the last one.
- Intake, Ask Daoris and Chat now run their choices (MODELROLE1d). On Settings → AI features the *Intake* and *Ask Daoris* cards are
  rows of *Actors*, each with its own editor, and Chat has one too; *Off* turns Intake or Ask Daoris off. A new conversation, a new
  Ask Daoris and an intake take the first of their choices that can run, and open on that choice's model and effort; with none, the
  press says each choice and why. A model you set from a conversation's composer is kept, and set again when the conversation goes
  on. An intake whose account refuses its model before starting lets its ask go, and the next look answers it on another account.
  `daoris role set intake|ask-daoris` now set Intake's or Ask Daoris's order.
- The CI between releases no longer runs a driver or modules `Process` half when every class in it already passed and nothing
  changed since reaches any of them (CISCOPE1b). The half passes on those classes, and the run and its status say so. It still
  runs whole when its last run failed outside a test, when that run's results were missing, or when the classes the run found
  differ from the ones the census expects. The daily sweep and the stage's check are unchanged.
- For contributors: every merge and every CI run now checks the census of test units, `node tools/test-map.mjs check`
  (CISCOPE1c). It maps each test class, test file, spec and rehearsal to what it can see. It fails on a lane-table fixture row
  that its readers contradict, a suite-wide file that is not listed, and a skip that names no open row.
  `tools/test-failures.mjs` reads a failed run's report by test, exception and source line.
- A session that carries on work another maker's agent left uncommitted in its tree is now told that maker's Co-Authored-By
  trailer too (MAKERTRAIL2). It names the model that agent reported, or *model unreported*, so a commit holding that work
  credits both makers. A carry-on with the same maker is told nothing more.
- A Build choice whose model one of the agent's accounts does not offer now runs on another account that does
  (MODELROLE1c2). Where none of them does, the next choice runs. Daoris remembers the refusal for a day and does not try that
  account with that model again until then. A session that never started because of it is not counted as a failure and sends no
  notice. A session that ran a later choice wears a *choice 2* chip on its header, and *your pick* where you picked the agent.
  Its conversation opens by saying which choices were passed and why. The Agents page's *Model and effort* now says that an
  account's own model is used where an actor runs at the account default.
- Work landed on the line as a squash, together with another session's work, is now recognised as each session's own
  (SQUASHSEEN1). Those sessions are no longer told to rebase onto work the line already holds. Each one's page offers *Discard
  branch…* in place of *Accept…*, saying a squash carried its work, and its tree is tidied as a landed one is. A session with
  work the line truly lacks is still asked to rebase.
- A conversation that waits for an account's limit now says so at its top and above its box, and in Ask Daoris: when it goes on by
  itself, and on which account (LIMITRESUME1d2). Beside it, *Go on now with…* goes on now with another agent or account (in Ask
  Daoris, a new conversation from this one), *Stop waiting* lets it go on only when you next write, and *Try now* offers the account
  again. A quest's session that waits for a limit says when it goes on in its row and on the quest's page, and *What needs you* says
  when Daoris could not keep an account's cool-off.
- When a session's agent asks you a question, each answer it offers is now a row you choose (QUESTIONUI1a). Each row says what
  the agent will do on it, and the one it recommends says why. Nothing is chosen for you. Choose one with the mouse or the arrow
  keys, add your own words if you like, and send it with the box's *Send* or Enter. *Clear choice* sends your words alone. The
  waiting card at the top works the same way once *Answer and carry on…* is open. An answer still waits while the question's
  go-aheads are open.
- A quest's session that waits for an account's limit now says so under its header: when it goes on by itself, and on which account,
  whether it goes on in its own conversation or in a new session with Daoris's brief, and when a reset did not lift the limit
  (LIMITRESUME1d). Beside it, *Go on now with…* hands it to another agent or account now, *Pause quest…* holds it, and *Try now*
  offers the account again. The terminal's `daoris session list` lists such a session as *limited*.
- Conversations an update closes now come back (LIMITRESUME1i). A conversation stopped mid-turn, or with words waiting, goes on
  in its own conversation once the new version starts, and Daoris tells it that it restarted for an update. An idle
  conversation says it goes on at your next word. A session *Update now* stopped is not counted as a failure, and it goes on in
  its own conversation. A conversation that never took a turn is left as it was, and `help resume` says it never took a turn.
  Closing Daoris yourself is unchanged.
- Settings → AI features has a new *Actors* card: one row for each kind of work Daoris starts (Build, Intake, Second opinion,
  Helper, Partner, Brainstorm, Ask Daoris, Chat), showing its order of agents and models (MODELROLE1c). Build can be edited
  there. Its order holds up to four choices, each an agent with its model and effort in the agent's own words, or the account
  default. A new quest starts on the first choice that can run. Where none can, the quest waits and says why for each choice.
  On the protocol door the model and effort are set before the session's first turn. A model the agent does not take runs at
  the account default, and *Details* says it was not carried. Changing Build's agent, here, with `daoris role set build` or
  through Ask Daoris's proposal, no longer moves Chat or Brainstorm: they keep the agent they ran on. `daoris role`
  shows and sets each role's order from a terminal. Until you set an order, every actor starts exactly as before.
- An intake, a second opinion or a helper cut off by an account's limit now runs again by itself (LIMITRESUME1h). An ask whose
  intake hit a limit is answered after the account is ready again, rather than left unanswered, and raises no *Ended* notice. A
  second opinion is asked again after the reset, without waiting for your *Try again*. A helper that a session waits on is run again
  on another account or after the reset, and its session keeps waiting rather than coming back to you. A helper the session no
  longer waits on is not run again, and its timeline says when that account is ready.
- A quest's session cut off by an account's limit now goes on in its own conversation once that account is ready again, told by
  Daoris that the limit lifted, instead of starting a new session with a summary (LIMITRESUME1b). Where another account is free
  first, it goes on there at once with your waiting words. While every account waits, the session says when it goes on, and a
  limit is never counted as a failure, even when its cool-off could not be saved.

- A session cut off by an account's limit now reads *limited*, quietly, wherever its state is shown, not *failed* in red
  (LIMITRESUME1a). It no longer raises an *Ended* notice. Its quest's work says once in *Done and failed* that it waits for an
  account to be ready again, or that it went on in a new session.
- A conversation whose every account is at its limit now waits instead of failing each word you send (LIMITRESUME1c). It says
  when the first account is ready again. What you say meanwhile waits with it. When an account is ready it goes on by itself:
  in its own conversation if its own account reset first, with your waiting words. If another account frees first, it goes on
  there with Daoris's summary and your words. An ended conversation whose words waited for its account's reset now goes on at
  that reset. This holds for Ask Daoris and for a repository's conversations.
- A session's *Details* now says which actor started it (Build, Chat, Ask Daoris, a second opinion…), what model and effort it
  asked for, and the model its agent reported running, in the agent's own words (MODELROLE1b). Where the agent named none, it says
  *not reported*. The parts fold's newest line names the same model, and a brainstorm's result names the models its voices
  ran. Nothing about how a session starts has changed. Sessions from before this version, and from another machine, read
  *not recorded*.

- Driven sessions and repository conversations now receive commit attribution instructions for their own maker and running
  model (MAKERTRAIL1). Claude keeps its harness's automatic trailer. The merge check accepts supported makers' trailers and
  names the expected makers when attribution is missing or unrecognized.

- A conversation whose account reaches its limit now goes on in the same conversation on your next account (LIMITGOON1). The
  words the refused turn held are passed on with Daoris's summary of the conversation so far, and the conversation says once where it
  went on. In Ask Daoris it stays one conversation, both before and after the move, rather than leaving your words in the history.
  A teammate's conversation, and one you ended, are unchanged.

- A model Claude refuses in a conversation's model menu now says why, as Claude said it, not *Internal error* (MODELROLE1a).
  Claude and Codex turns on the protocol door now record which models they spent their tokens on, the tool's own helper model
  included, in the usage history.
- A session waiting on you can always be answered from its waiting card (PARKANSWER1). *Answer and carry on…* is there even
  where the box at the foot answers it too, with the answers its question offers as presses. If the answer is not taken, the
  card says why and keeps your words. A session you cannot answer here, such as a teammate's, says where it is answered.
- What waits on you at the foot of a session's conversation takes less height and you can resize it (WAITPANEL1). Drag its top
  edge, or focus the edge and use the arrow keys, Home and End; a double-click puts it back. Your height is kept for next time, it
  starts at 240 px, and the conversation above always keeps room to read. *To the top* and *Back to bottom* now sit just above the
  panel, never under it.
- A repository set up from its page now reads as adopted once its set-up reaches its line, with no reload (SETUPSTATE1). A set-up
  that landed on a branch for review, merged on the remote and then pulled outside Daoris, was not registered until Daoris
  started again. Now Daoris notices the line move, registers the repository from it at its next look, and tells every open
  window.
- A session whose model's provider refused its turn no longer stops to ask you about it (APIREFUSAL1). It used to show the
  provider's *API Error* under *What needs you* as though it were a question. Now the run fails, saying the provider refused it
  and keeping the provider's words and request id, and the work goes on as after any failed run.
- A hand-over you said yes to that Daoris could not take no longer reads as refused (HANDOVERSAID1). The session's timeline now
  says it was not taken, gives the reason in words (its quest closed, the agent unavailable, its tree gone), and says whether the
  session goes on with its own agent. An agent's ask that could not be taken anyway, such as one for a closed quest, is refused
  when it is asked, so you are not asked to say yes. A hand-over you ask for at a terminal or in the window says so on the timeline.

- Finishing or declining a parked session now releases its tree's lock (TREELOCK2). The tidy also clears stale session locks
  at both tree locations. `trees remove --force` can remove a tree locked by an ended session and keeps trees a running or
  parked session still holds.

- Leaving Review now stops the git it started (GITAPP1a-iii). Before, git read on to its end after you left, however long it took.
  Now a review nobody looks at runs on for ten seconds, so coming straight back still joins it. After that Daoris stops its git and
  waits for it to end. Two windows on one session's review now share one read, which stops once neither waits. Closing a window
  stops its reads too. A git that does not end when stopped is said in the machine log as `git.unended`.
- Review asks git its questions about a session's line and base side by side, rather than one after another (GITAPP1a-ii). Its
  diffs, its status and the reads that can run a repository's own programs (a textconv, a filter, a merge driver) still run one
  at a time, in the order they did, so what Review shows is unchanged. `review.read` now says how deep the read went and how many
  of its starts went unused.
- `daoris git review <session>` reads a session's review from a terminal, as its Review page reads it (GITAPP1a-i). It
  says the files and their base, the uncommitted ones, the line and the branch; `--json` writes them without their patches. With
  `--time` it lists every git the read started: which read it was, whose (the review, its untracked files, a landing's review or
  the Accept offer), and how long it waited to start, took to start and ran. Each Review read now writes a `review.read` line to
  the machine log, with its time and its counts and no path. What Review shows is unchanged.
- A session waiting on its own helper is no longer stuck out of sight when Daoris cannot bring it back to you (HELPERWAIT1c). Where
  the helper ended with no answer and the service refused to move the session back to you, it is now a row in *What needs you*:
  *its helper did not answer*, with the service's reason. *Open* takes you to the session, which keeps its tree until you look. A
  service that could not be reached is still tried again at each look, and shows no row.
- A session tree opened before the install's folders were rearranged is landed, removed and tidied again (TREEPLACE1). Such
  trees stay in the install's `data/trees/` while new ones open in `work/trees/`. *Accept*, `trees land` and `trees remove`
  refused them as not a session tree, and the tidy kept them after their work was on the line. Both places now hold Daoris's
  own trees, and a folder outside both is still refused.
- Opening Review no longer writes to a session tree's git index (REVIEWLOCK1). Before, Review could hold the index's lock just
  as the session's agent tried to stage or commit there, and the agent's git then failed. Review's reads, and every status
  Daoris asks of a tree, now leave the index alone.
- No working session is ended for running long any more (SESSWATCH1a, D200). A driven session, an intake and a resumed answer
  run until they finish. A session that says nothing for ten minutes, with nothing it runs using the machine, is marked
  *quiet · 10 min* on its row and head. At thirty minutes it is a row in *What needs you*: *quiet, nothing running*, or *busy,
  nothing heard* where something it runs keeps the machine busy. Daoris ends nothing quiet by itself. The row offers *End and carry
  on* (your stop, released at once: the work goes on in a new part in the same tree, your waiting words go with it, and no strike
  counts), *Hand over…*, *Stop…* and *Leave it running*. A busy row never offers *End and carry on*. A quest's own session can now
  be handed over from its page. A finished run whose leftover process held its output is ended a minute after it exited, as it
  finished. `daoris drive --once` and `--until-idle` say a quiet session on the console, and `--quiet-end <minutes>` ends
  and carries on one of that run unheard that long. Sessions are no longer limited by time: the timeout's verb, Ask Daoris's
  `timeout` door and `settings_timeout` are gone. A `timeoutMinutes` in `driver.json` is kept for an older
  Daoris, and `driver list` says so. A reviewer's, a helper's and a partner's pass keep their own minutes, no longer cut by it.

- You can ask another agent to write one piece of a driven session's work (COAGENT1b, D199). A session's head has a *Pieces*
  section (分项). *Ask another agent to work on a piece…* takes the piece, the paths it is about and the agent. The terminal's
  twin is `daoris session partner <id> "<piece>" --agent <name> [--paths <path>…]`. The partner (搭档) works in a clone
  of its own from the commit the session stands at, and changes nothing in the session's tree. Daoris keeps what it wrote as
  one commit at `refs/daoris/pieces/<id>`, and its answer comes back to the session naming the merge that takes it in. The
  section lists each piece with where it stands, its commit and its files, those beyond its paths among them. A working piece
  has a door to its partner's page and *Stop…*, which keeps what it wrote; `sessions partner <piece> --stop` is the terminal's.
  `sessions partner <id> --list` lists the pieces. The head says *Partners: Codex, 1 piece working*, and a partner's own head
  names the session it works for. No agent is admitted as a partner until its confinement is measured on this machine. Until
  then each piece is refused, and says so.
- A session waiting on you says in one line where its question is and how long it has waited, above its answers (PARKWORDS1).
  What it holds meanwhile and where your answer goes are under *While it waits*, one press away.
- Each start of the Daoris window now writes one `start.stages` line to the machine log, read in Settings → Logs (STARTFAST1). It
  says when each stage of the start came, in milliseconds from the program's start: the home, the driver, the terminal's pipe, the
  local service, the window shown, the page's browser, the page's first data and the splash lifted, and what lifted it. What
  starts, and in what order, is unchanged.
- The Daoris window starts sooner and its splash comes down with the first screen's data (STARTFAST1b). The local service now
  starts beside the window's browser engine, not after it. The splash lifts once the first screen's own lists have answered,
  instead of waiting until every list on the page went quiet, or ten seconds. The first look's following of each repository's
  line, its tidy of session branches and Ask Daoris's facts start once the first screen has its data, or after 30 seconds. The
  window's held wait on confirmations is no longer written to the machine log as a failed request.
- Every agent Daoris starts now runs inside a job that belongs to the Daoris process that started it (TERMTRUST1a part (i), D201).
  This covers sessions, carry-ons, conversations, helpers, reviewers, brainstorm passes, workflow nodes and partners, and also a
  plugin's processes. Each one starts through Daoris's own small launcher, so even its first child process starts inside that
  job. A stop still ends the agent and everything it started, and closing Daoris still leaves none running. Each start adds about
  a tenth of a second. A start that cannot be contained (in a development build that has no launcher) runs as before. Each start
  is noted in the machine log as `agent.contained`. Nothing else changes until a later release lets you trust this machine's
  terminal.
- A session that asks a helper and ends its turn so the helper can read now waits on that helper, not on you (HELPERWAIT1).
  It no longer shows in *What needs you*; it shows under *Resumes later* as awaiting its helper, keeps its working tree, and goes
  on by itself with the helper's answer. If the helper ends with no answer, the session comes to you with the reason. A session
  waiting on your answer keeps waiting for it: once you answer, it goes on with your answer and its helper's together.
- A session waiting on its helper now keeps its working tree until it reaches you, even when bringing it back to you failed
  (HELPERWAIT1b). Before, the tidy could take that tree as soon as the helper's ask was refused. A question to you that Daoris could
  not read now stays with the session waiting on your answer. A helper's answer whose handing got no clear reply is checked at the
  next look and never handed twice.
- Settings → This Daoris has a **Standing confirmation** row under *A terminal* (TERMTRUST1a, D201). Once offered, it lets a terminal
  outside the agents Daoris runs stop a session, finish one that waits on you, and hold or resume a repository without a card in the
  window, each use said on what it acted on and counted in *Notifications*, where it can be turned off. This build does not offer it
  yet: it waits for Daoris to hold every agent it runs apart from your terminals, so every press still asks as before.
- A folder under Daoris's account homes that no agent or plugin names is no longer taken for an agent (POOLSTRAY1). An earlier
  start could leave such a folder, and its subfolders were folded in as accounts. Such a folder is now noted once in the machine
  log and otherwise left alone. If an earlier fold already wrote one into the account order, the next change of the accounts
  removes it and notes that in the machine log.
- Daoris's git can act as SSH git identities of its own, set up from the terminal (GITAUTH1c, D198).
  `daoris git identity add-ssh <host> --label <label>` makes a key in a folder only your account can read, or imports
  the one key file you name with `--import`. It says the public key to add on the host.
  `git identity test` shows the host's keys beside the ones the host publishes, and trusts one only where you name its
  fingerprint with `--trust-host`. `git default` and `git use` choose which identity a host, a workspace or a repository's
  remote uses, or your own git sign-ins. A remote no identity serves keeps working as before.
  A commit carries the identity's name and email where the repository names no author of its own. While Daoris's window is
  open, an import, a trusted host key, choosing your own sign-ins and a removal are refused until Settings → Git can confirm
  them; close the window to make them from the terminal.

- Ask Daoris's trees fact no longer reads every kept session tree whole each time (TREELOOK1). A tree where nothing its read
  rests on has moved is asked for its status alone, and its edits are always read fresh. Four trees are read at once. A
  repository with about 145 kept trees answered in minutes before. With nothing moved it now answers in about twenty seconds
  on a loaded machine. A first read, and a tree with new commits, is still read whole.
- The CI between releases no longer runs the family and deployment rehearsals (CIFAST1). They are owed for a stage, so a run
  waits about as long as the driver's git tests. `node tools/merge-branch.mjs --ci --stage <commit>` runs them on the commit
  to stage. `publish:desktop --from-gated` still refuses a commit whose rehearsals have not passed, and names that command.
- Main is verified between releases, so a release waits only for what changed since the last run (CI1).
  `node tools/merge-branch.mjs --ci` gates main's tip in the gate tree, running only the gates its verdicts lack.
  `--ci --watch` does that each time main moves, and `--ci --stop` ends the watch. Each run's status is
  `local/scratch/ci-<sha7>/status.json`. `publish:desktop --stage --from-gated <commit>` stages a commit the CI passed, and
  holds the gate tree through its build.
- The CI runs only the `Process` test classes a change reaches, and keeps the rest's verdicts (PROCREACH1). A half whose kept
  verdicts are more than a day old runs whole again, and a stage refuses it until it has.
  `node tools/process-reach.mjs census` lists each class's reach.
- An agent's page now shows its accounts as Daoris's accounts, one set that every workspace's work may run on (D197). Adding an
  account asks only its name, and says the account joined Daoris's accounts; nothing asks which workspaces it may run work in. The
  rows no longer say *Runs for*, and their ⋯ no longer offers a default or a list to add to or take from. *How accounts are used*
  orders every account, up and down, with one set of settings for every workspace, and the *Workspaces* fold is gone. Where Daoris
  folded an older machine's or workspace's lists into the set, what changed is said above the accounts until you press *Got it*.
  Your own sign-in's row is its name and its ⓘ alone: Daoris never asks it, signs it in or out, or changes it. The start dialog lists
  the accounts in their order with no *Not in … list* group, *What needs you* no longer offers to let an account run a workspace,
  a folder held on your own sign-in's file says to trust it with the tool itself at your terminal, with no *Trust this folder*, and a
  workspace's page lists Daoris's accounts in their order. A start that takes the order's first says so, the next start's line
  speaks of the order and of Daoris's accounts rather than of a list or *here*, and *This machine's list* is said nowhere. In
  English and 中文.
- A helper now reads the work in progress. When a session, or you with *Ask another agent…*, asks another agent a question, the
  helper's copy holds what the session has not committed yet (changed, new and deleted files, never the ones the repository
  ignores), read once the session's turn has ended; until then the ask says it *waits for this session's turn to end*. The answer
  names the state of the work it read and says the work may have moved since. Where the work cannot be copied whole (an unfinished
  merge, a link out of its folder, a submodule, an unreadable file, or too much of it), no helper is started and the ask says why.
  Nothing the helper does in its copy comes back. A second opinion still reads the committed work only. In English and 中文.
- A start on an agent with one Daoris account no longer asks that account's usage first, which ran the agent once more and took
  about two seconds, though it could not change where the start ran; nor does a conversation going on in your own sign-in. With two
  accounts or more a start still asks one it has no recent reading of, since the reading can choose between them. The account's
  usage is still read when you press *Read again* on the agent or on that account.
- The window zooms as a code editor's does. Ctrl+wheel, Ctrl+= (or Ctrl++), Ctrl+- and Ctrl+0, and View's *Zoom in*, *Zoom out*
  and *Reset zoom*, make the content larger or smaller in steps from 50% to 200%, while the title bar, its menus and window
  buttons, the bar of places on the left and the status bar keep their size. The level shows for a moment over the content as it
  changes, and stays on the status bar's right end while it is not 100%; pressing it goes back to 100%. Daoris keeps the level
  for this machine, in every Daoris window, across restarts. The Map keeps its own Ctrl+wheel. Before, Ctrl+wheel scaled the
  whole window, the title bar included, and said no level. In English and 中文.
- Ask Daoris now keeps the asks and quests each conversation published. Under the conversation's head, *Published from this
  conversation* says what stands (open, taken, done, declined, and what waits on you first); opened, each ask lists the quests it
  became, a taken quest names its session's state, and each row opens its record on Quests in one press. Their states move as the
  quests do, with nothing asked again on a timer, and the list is kept across a restart. What an Apply did is now said in the
  conversation as Daoris's word, naming what it published, never as yours; *Not now* is still yours. A *Go there* card is drawn
  again when its quest is taken, so its press no longer answers that the plan changed. In English and 中文.
- Every git Daoris starts now passes Daoris's own git doors, which the install carries in `app/bin/`: an ssh door and a door for
  HTTP and HTTPS remotes, each using the sign-ins git already has. A session's push is refused at the door whatever form it takes,
  on Claude and on Codex alike, with one line; a landing still pushes and opens its pull request. Under the doors `git remote -v`
  shows an HTTP or HTTPS remote as `daoris::` followed by its address, and a session is told what that means and to name a tool
  such as `gh` or `az` with its repository. Where the install's folder holds a space, a repository that names its own ssh command
  (`core.sshCommand`) would pass the door by, so Daoris does not reach that remote, and *What needs you* says so until the setting
  is removed. Each refusal at a door is written to the machine log. In English and 中文.
- A git remote that refuses the sign-in git has on your machine is now said once and left alone. When Daoris's fetch of a
  repository's line is refused (the key or the credential refused, a push refused, a host whose key ssh does not know or whose key
  changed), Daoris holds that remote: no look, press, start or pull request's moment tries it again, and *What needs you* shows one row
  for each host and reason, naming the repositories, with *Try again*. Changing the remote's address, or the git Daoris runs, tries it
  again too. A session started on a held repository is told not to fetch, pull or push it, and to work from the line it has. A host
  that cannot be reached at all holds nothing, and is tried again as before. Nothing Daoris starts asks for a sign-in any more: git
  never prompts, and Git Credential Manager no longer opens a window for a session's HTTPS fetch or push, so a missing credential
  fails at once. What git says is cut of any token, password or key before Daoris keeps or shows it. In English and 中文.
- Work that follows a workflow saved as a graph now lands. Its second opinion, your look and a plugin's steps start as its graph
  reaches them, and *Accept…*, `daoris tree land` and the automatic landing land its work only where Daoris has judged the
  graph at that very commit, and only that commit, a merge included: a commit made after the judgement lands nothing. Where the graph
  still waits, the landing says on what, in the words the run's *Workflow* view uses; where Daoris has not judged the commit yet, your
  press asks for that judgement and waits up to twenty seconds for it. `daoris workflow list` and `use` no longer say a graph
  version does not run. A graph that closes its quests still waits for a later build to start.
- A session waiting on you now says what it asks in its box, under its last message: its question in its own words, each answer it
  offers as a button beside what it will do on it (the one it recommends marked), the go-aheads it waits on with *Approve* and
  *Refuse*, how long it has waited, and what it holds meanwhile. Your words in the box go with the answer you press, or alone as your
  answer; where it waits on a go-ahead and a question both, the go-ahead comes first and its answer waits for the question's, so the
  session goes on once with both. Sessions ask through Daoris's new `question_ask` tool; one that asked only in its message is
  answered in words as before. In English and 中文.
- In Ask Daoris, a card that suggests a screen, such as the one that takes you to a quest it published, now reads *Go there* and
  *Dismiss*. *Dismiss* only takes the card out of the conversation: Ask Daoris is told nothing, and the quest is left as it is. It
  was *Not now*, which Ask Daoris was told as your answer. A card about a quest a session has taken says it is taken. In English
  and 中文.
- The terminal and Ask Daoris now treat an agent's accounts as one set for every workspace (D197). `daoris agent account order`
  puts the accounts you name first and keeps the rest after them, and `--clear` returns to the accounts' ids' order without clearing
  how they are used; `profile use` sets how the whole set is used. `profile default`, `profile join`, `--workspace` on `order` and
  `use`, and `login --join` or `--join-machine` are refused, saying why, with nothing changed. `daoris agent login` and `settings`
  with no account named use the first account of the order. `daoris agent list` shows the order for every workspace, your own
  sign-in apart from Daoris's accounts, and what the move to one set changed until you press *Got it*. Ask Daoris no longer
  proposes a default account or a workspace's accounts, and a proposal it made before for a workspace's list is refused when
  applied, asking it to propose again.
- A machine that left a workspace you share through a remote, or whose Daoris store was deleted, no longer keeps its workflows from
  closing their quests. The workspace's *Setup*, under *Remote and reach*, now lists *Machines not declared*: each machine the remote
  counts that has not said it knows a workflow that closes its quests. *Retire* takes one out of what the remote counts, and the
  workspace's next bind goes through. A retired machine that syncs again is counted again. `daoris remote sync status` names the
  machines too. In English and 中文.
- A number on the activity bar now means one thing, what waits on you there, as the title bar's bell and the taskbar count it:
  Sessions counts what waits in a session (a question, work to review, a held call or answer, a helper's or hand-over ask), Quests
  what an ask or a quest waits on, Repositories a branch to clean up, Agents a rule proposal or an account, Settings a disk below
  its floor; together they make the bell's number. Work under way is a small still blue dot instead of a number: Sessions while the
  driver's sessions run, Quests while a quest is taken, said in words in the place's tip. Sessions no longer counts the sessions
  the driver runs (the status bar still does), nor Quests every outstanding quest. What is unread is said *N unread* in a quiet
  ink, no longer in the colour of what waits on you. In English and 中文.
- A step of a run that follows a workflow saved as a graph can now be passed over or stopped by you: *Pass over…* and *Stop…*
  under the step in the side bar's *Workflow* view, and `daoris workflow skip <run> <node> "…"` and `workflow stop <run>
  <node>` at a terminal, which Daoris's window confirms. A skip keeps your words, so a go-ahead nobody will raise no longer strands
  the run; a stop ends the run once nothing else of it can move. Your word is kept on the run and applied at Daoris's next look,
  said there until then. In English and 中文.
- Every start now reads an agent's accounts as one set (D197), even where a file an older Daoris wrote still names a workspace's own
  list or default: each workspace's work starts in the one order, an account no list held carries work, and a start that waits no
  longer names accounts outside a list for you to add. *What needs you* shows every signed-out account of Daoris's that no waiting
  start already names, and no longer offers to let an account into a list. A new account's sign-in ends by saying it joined Daoris's
  accounts and goes last in the order. A sign-in in the window that names no account is refused, as before.
- An update that stopped part way is now put back only while nothing else acts on Daoris's home: a terminal's `daoris-driver`
  command changing it is waited for, up to thirty seconds. If it still holds the home, Daoris does not start on a half-replaced
  application; it says which command held the home and asks you to start it again once that has finished.
- A run bound to a workflow version saved as a graph is now drawn from what Daoris has judged of it, in the side bar's *Workflow* view
  and `daoris workflow run`, where it was said not to run: each node of its graph where it stands, on the quest or the branch it
  watches, a fork and its join drawn as the graph holds them, its branches said to be its graph's and not the landing rule's, a second
  opinion or a look not begun yet said so, every landing door still holding it said, and a look your chain or ask added drawn beside it.
  What a kind of task would ask of you now reads a workflow whose newest version is a graph. In English and 中文.
- A workflow that closes its quests now applies in a workspace you share through a remote, once every machine of it runs a Daoris
  that knows it: each sync says so to the remote, and the remote answers which machines have not. Until all have, a quest there
  closes by its done as before, and its session's start says which machine is older.
- A repository already set up for agents that keeps no index of where things are is now asked for one: *Set up for agents*
  (or `daoris-driver setup <repository>`) asks *Give this repository an index of where things are*, naming a generator in
  the repository's own Node, .NET or Python toolchain and adding its two commands to the repository's rules beside the
  doctrine tool's. Its session lists the indexes it keeps already and leaves each whole, writes the generator, its check
  and its folder, and declares it. A workspace's set-up plan asks each repository for its index once its set-up has landed,
  one at a time with the set-ups. A stack the press does not know is refused, saying how to ask by hand. In English and 中文.
- A workflow version saved as a graph now says which checks its sessions run: its `claimed` node's `checks` (`light` or
  `heavy-at-end`) is taken by every session of a run bound to it, its first included, in place of the repository's choice, and its
  `callMinutes` sets how long one call may run under *Light* before the session is told (20 by default). A value written another
  way is read as none.
- The Workflow tab and the side bar's *Workflow* view now draw the workflow and its run as a flowchart wherever the pane holds a
  step: its steps top to bottom under *Before it lands* and *After it lands*, each step's move to the next said at its foot, a
  failure or a go-ahead's refusal drawn as a dashed path to what follows it, the step a run stands at lit and those it has not
  reached dashed. At the side bar's narrowest it is the list you knew, and *Show as list* chooses the list at any width. Any
  flowchart past 24 steps now folds what is done and what is far from where the work stands, with *Show whole* to open it all and
  *Fold again*. In English and 中文.
- A quest whose workflow closes it now says on its own page, under *Close*, when you closed it done before the workflow's end and
  which steps that stopped, or when its close was found closed only in part: which quest was lost to another machine's take, and
  that its close waits again, with its stop offered in *What needs you*. In English and 中文.
- Daoris now keeps a free-space floor: when a disk it writes to falls below it, Daoris frees early what it can make again (the
  package folders of trees set aside, downloaded versions nothing uses unless you keep them until you remove them, and its browser's
  cache once while it is closed) and, if that is not enough, says so in *What needs you* with how much it freed and what *Free up
  space…* could free. By default the floor is the smaller of 10% of the disk and 20 GB; set a size, a share or none on the *Disk
  space* card's *Free space* row, or with `daoris settings keep floor <n>GB|<n>%|off|default`. The card says the floor, shows the
  free space in the warn colour below it, and names the disk a kind is on where it is not Daoris's own. In English and 中文.
- Ask Daoris can now propose a verification pipeline, as its whole graph, and choose a workflow already saved here for a route
  (the default, a kind of task, or the work that lands) without saving a new version. Its card says what the change asks less of
  you under *Asks less of you*, and nothing changes until you press Apply; a landed route's gates still wait for your own *Accept the
  gates* on the Workflow tab. In English and 中文.
- A run is now bound to its workflow inside its first start, before its quest is taken, rather than once its session had opened:
  a named workflow's first session follows its version from the start, told its landing and taking its checks, and its quest is not
  bound to Current's closure graph. A start held after that keeps its run bound to what was chosen then, so a choice you change
  later applies to the next run. A start whose run cannot be bound waits, saying why, and is tried again at the next look.
- A run bound to a workflow version saved as a graph is now followed by that graph, on a record of the run's own: its claim, its
  go-ahead (answered only by your answers to what the run's own sessions asked) and its landing are observed as the run goes, and a
  plugin's observed step is told the run's branch, or after the landing the landed branch at the landing's commit. Your repository's
  landing cycle no longer runs on such a run's branches; a branch two runs worked, or any branch of its repository while the service's
  quests cannot be read, is left to neither and said. The run's opinion and look, and a plugin's performed step, wait for a later build
  whose landing doors read the run.
- More of `daoris-driver`, run while Daoris is open on the same home, hands its press to Daoris instead of acting beside it:
  `quest pause|resume|abandon` and `ask --pause|--resume|--abandon`, `history clear`, `quest clear` and `ask --clear`,
  `help rename|pin|unpin|delete`, `opinion ask|stop|anyway|myself`, `setup <repository>`, `ask channel <id> "…"` and
  `plugins approve|withdraw`. Daoris's window asks you to confirm each, every window shows it at once, and the terminal prints the
  words it printed before. Their lists and readings (`history`, `help list`, `opinion show`, `setup --plan`, an abandon's or a
  clear's list) are read from Daoris too. With Daoris closed they act as before; a Daoris that is open and does not answer refuses
  the press, and nothing is done.
- The plugin kit now makes a plugin that does a step of the work: `daoris plugin new <id> --point work/perform` (or the
  `work/perform` box under *Make a plugin* on Settings → Plugins) writes a performer whose only parts to write are the work itself,
  what became of an attempt, and removing what it made. The kit's half keeps a journal so a resent attempt never does the work twice,
  answers what became of each attempt, and removes each thing once. Beside its wire test, a contract test checks that over the wire
  with `node --test`, and `daoris plugin try <folder> --cycle <fixture>` drives it through the driver: a duplicate delivery,
  a failure, a timeout, a restart, a new revision and a cleanup asked twice. Every test and trial runs it in a stand-in world, so
  nothing reaches its platform, and a plugin that does not take that world is sent no attempt. `examples/plugins/local-preview` is one
  filled in. The three work points have their own descriptions under *Make a plugin* and on a plugin's page, in English and 中文.
- An agent's accounts signed in for Daoris are now one set that serves every workspace (D197). When Daoris comes up, and at the
  next change of its accounts' settings, a workspace's own list or default and this machine's list are folded into one order of
  every account, with one set of use settings; nothing signed in is dropped, and an agent whose machine named one account alone is
  used *One by one, in order* so its starts still begin there. What changed is kept beside the accounts until you mark it seen. A
  new account goes last in the order whatever its id. On the bridge the order and use act on the set, and a workspace, a list to
  join or a default is refused, saying the order decides where starts begin; the page's screens for them follow. A conversation
  that began in your own sign-in goes on there.
- `daoris plugin` is run by Daoris's own driver program now, as `daoris-driver plugin` with the same words. An add, an update with
  `--yes`, a remove and an enable or disable go through Daoris's window while it runs, and alone otherwise; from a session's own
  terminal they are refused, since each plugin press is yours. Each says what it said before, but for these: it says *agent* where it
  said *harness*; an add whose manifest does not read is said as the window says it, and an add from a folder inside your `DAORIS_HOME`, or
  one holding it, is refused with nothing copied; a remove of a plugin whose folder something holds is refused and takes nothing; and a change refused
  because `plugins.json` does not read is said with its code.
- Daoris no longer asks your own sign-in anything (D197): *Read again*, on an agent's page or for every agent, reads Daoris's
  accounts alone, neither your own sign-in's state nor its usage, since asking ran the agent where it might refresh your token beside
  your own terminal's. *Read again* still ends your own sign-in's cool-off. `daoris agent trust <agent> <folder>` with no account named
  now trusts the folder for each of Daoris's accounts, each in its own file, and with none is refused; it never writes your own
  sign-in's file. A conversation going on in your own sign-in that is held for a folder's trust says to trust it with the tool itself,
  at your terminal, and Daoris refuses to grant it there.
- You may now set an age for finished work's records: on the *Disk space* card's *Conversations and records* row (*Change…*), with
  `daoris settings keep history <days>|never|default`, or through Ask Daoris's proposal you apply. Between 30 and 3,650 days; by default
  none, and nothing clears your history by itself, as before. With an age set, once a day each workspace's finished work whose last
  move is older is cleared from this machine as *Clear history…* clears it: work that is open, running, waits on you, still has a tree
  or branch here or has not reached the remote stays, and is said. The card shows the age and the last clear; the machine log's
  `history.cleared` says `rule`. In English and 中文.
- *Done and failed* in *Notifications* now also lists, in your language, a meeting or a brainstorm that stopped because something
  failed, an ask for a helper refused because the session that asked it left this machine, a reopen that reached no session here or
  whose session's tree is gone, and a plugin that stopped after exiting three times within an hour.
- The *Disk space* card on Settings → This Daoris has *Free up space…*. It first lists, removing nothing, what each rule would take now
  (trees set aside past their days, their package folders once due, downloads unused past their days, machine log days past their days)
  and what could go early on your word: trees set aside before their date (saying which hold files of their own), unused downloads
  still within their days, the browser's caches, what an earlier build left and a failed update's folder. One press removes what the
  rules take; each early group has its own press, which says first what it removes. Each item is checked again just before it goes,
  and one that changed since the list is kept and said. The browser's caches are cleared only while Daoris's browser is closed, and
  its sign-ins stay. The card then shows the run as it goes and what it removed and kept. `daoris space free` lists the same at
  a terminal, and with `--yes` removes it: confirmed in Daoris's window when Daoris is running, refused from a session's own terminal.
  In English and 中文.
- `daoris notices` prints what came to you from a terminal, changing nothing: what waits for your confirmation (by its act
  and session), what needs you by group, unread messages by ask, and *Done and failed*, as Daoris's *Notifications* holds them;
  `--json` prints the same as one JSON document. Without a running Daoris it reads the notices kept on this machine and says that the
  rest is the running Daoris's to read.
- `daoris tree land <session>` whose work conflicts with what the line changed now asks the session itself to rebase in its
  own tree, as an automatic landing does, and says so; run it again once the session has. Where the session cannot be reached, it
  says why and prints the words to pass on.
- *Notifications* now has *Messages*: each ask with something new since you last read it, a teammate's ask among them. Each shows
  how many, the newest message's first line and who wrote it. Each conversation that answered you is listed there too. *Open* goes
  to the ask's channel or the conversation, *Mark read* reads it, and *Mark all read* reads them all. An agent's or a teammate's
  urgent message to everyone shows a toast once, in the window you are looking at. An ordinary message, or one to a single
  repository, is only counted. Nothing an agent says ever reaches the desktop's notifications. The unread counts on an ask's row and
  on the rail no longer include your own posts or Daoris's lines. Reading a teammate's ask now clears it. Answers are kept with
  notifications switched off too. Overview's summary has a *Messages* line, and the bell shows a dot while anything there is
  unread. In English and 中文.
- You can now set how long Daoris keeps three kinds of thing, from *Change…* on their rows of Settings → This Daoris → *Disk space*:
  trees set aside (1 to 90 days, or each folder kept whole), downloaded versions nothing uses (0 to 365 days, or until you remove
  them) and the machine log (7 to 30 days). *The default* takes a rule back. A value outside its bounds is refused under the editor,
  and nothing is written. `daoris settings keep` says each rule and sets one at a terminal, and Ask Daoris can propose one for you to
  apply. The machine log is now trimmed once a day to your days as well as at each start. In English and 中文.
- The driver's own report lines no longer pop up as English messages in the window. What is news among them now waits in
  *Notifications* → *Done and failed* in the window's language: a session that could not be handed over to another agent, or an
  agent's ask to hand one over that was dropped, refused or could not be carried out; a quest handed to another agent that went back
  to this machine's agent; a session stopped because another machine took its quest first or your reopen took it back; a meeting or
  a brainstorm cut short because the driver running it stopped; and a session left running when Daoris last stopped. A meeting or a
  brainstorm you stopped yourself is not said back. Everything else the driver reports, such as a look that could not read something
  and tries again, is in Settings → Logs and in the headless driver's console only. In English and 中文.
- Settings → This Daoris has a *Disk space* card after *Folders*: the free space on Daoris's drive, then each kind of thing Daoris
  keeps (trees set aside, downloaded versions, the browser's cache, the machine log, conversations and records, trees in use,
  sign-ins, what an earlier build left, and everything else) with its size and when it was counted, the rule that keeps it, when it
  next goes and when it was last cleaned. A size is counted when you press *Count* or *Measure again*, and once a day by Daoris's own
  look while it keeps trees set aside or downloads, never by opening the page. `daoris space` says the same at a terminal, `--measure` counting first. It removes and changes nothing.
  Sizes of a gigabyte or more are now said in GB everywhere. In English and 中文.
- A go-ahead that nothing on its ask can use any more is now marked *stale go-ahead* (过时的放行) in *What needs you* and on its ask's
  page, with how long since its sessions stopped and its quests closed. It is listed under *Waiting for your word* and offers only
  *Refuse…*. Where two or more are stale, *Refuse all …* refuses them together with one reason you give, each on its own ask. A
  refusal of a stale go-ahead sends no session on and starts nothing.
- Daoris's system notifications, shown while Daoris is behind another program, now speak the window's language: a window in 中文
  raises them in 中文. A terminal's request for your confirmation is named by what it asks to do, never by its route or a value it
  carries. A session that parks, ends or answers you, a quest parked on its failed sessions and a start waiting for an account are
  said in the window's words, an ending by its state in plain words, and what the session wrote as it wrote it; the notices inside
  the window are worded the same way. A tool call a session holds for your answer is now announced as a parked session is.
  Settings → Driver's switch, now *Announce what needs you or ended*, says what it turns on and off, and that a terminal's request
  is announced either way.
- A version of an agent or a tool that Daoris downloaded and nothing uses now goes by itself seven days after Daoris first finds it
  unused; a pin, Tools' use or a setting naming it again starts the count anew. A version a running session was handed stays while
  that session runs. Settings → This Daoris → *Clear unused downloads…* says the rule and, beside each unused version, the day it
  goes. Tools' *Delete* of a version now takes the same care: a version a running session was handed, or one a program holds, is
  refused and left whole, where a failed delete could leave part of it. In English and 中文.
- A terminal's request waiting at the service for your confirmation now reaches every Daoris window the moment it is asked, answered
  or expires, where each window used to check every five seconds. With two windows open it is announced once, in the window you are
  using, and a window you open or reload while one waits no longer announces it again; the bell still counts it.
- An agent's ask to hand its session over to another agent now waits in *What needs you*, in *Notifications*, with *Hand over to
  {agent}* and *Not now*, and the bell and the taskbar count it. Before, it was shown only on its session's page. Once the session's
  turn has ended, the ask is listed under *Holding work*, since the session goes on only when you answer. In English and 中文.
- *Notifications* now keeps *Done and failed*: each session that ended without you asking, and each terminal request that ran out
  of time unanswered, newest first, with how long ago. What you have not seen yet is marked, and the bell shows a dot. Once a notice
  is in view in the window in front, it counts as read in every Daoris window. *Open* goes to its session, *Dismiss* removes it and
  *Mark all read* reads them all. Notices are kept for a week, at most 200. They are kept with notifications switched off too. When a
  headless driver is driving, what it ended is listed here and said in the window you are looking at. Overview's summary has a
  *Done and failed* line. In English and 中文.
- What you say to a session while its quest waits on another repository's answer now reaches the session that carries the quest on
  once the answer comes. It is quoted beneath the answer and shown in that session's conversation. Your answer to a session that
  stopped to ask you after such a wait now goes on at the driver's next look; before, it could wait for good. The session is told
  which go-aheads it asked still wait, and that it may not do those acts yet.
- With two Daoris windows open, one per workspace, each window's taskbar button and title now show that window's own workspace's
  count, where before only the first window opened showed one. Clicking a Daoris notification brings forward the window whose
  workspace holds the session or quest it is about, or the window you used last, and only that window opens the session.
- `daoris agent which <agent> [--workspace <name>] [--json]` says which program a session would run the agent as: the command your
  `driver.json` names for it, its pin, or the one on `PATH`. It also says when a pinned version is not installed. When Daoris writes
  an account's name, a cool-off or the agents' wiring while another of its processes writes the same file, it now waits for that
  write rather than writing over it.
- With two windows open on different workspaces, a window's *Notifications* bell, its taskbar count and Sessions' mark no longer
  count another workspace's work: sessions to review, second opinions, a helper's ask, a held tool call or answer, a quest parked on
  its failed sessions, a work's clean-up. Each counts and lists its own workspace's, and what is the whole machine's in both.
- A terminal's request for your confirmation no longer lies across the top of every page. The title bar has a bell, *Notifications*
  (通知): pressed, it opens a view in the right side bar (or the panel, where you move it) with each request waiting for your
  confirmation, then *What needs you*. A request says in plain words what it asks: the session by its name, repository and short id,
  the words it would say, each file by its whole path, and every other value under *It also carries*; the route and the raw values are
  under *Details*. Its two minutes start only once its card is in view in the window in front. While one waits unseen, the bell turns
  to the warning colour with the number of requests, a notice with *Open* stays in the corner until you open the view, and, with Daoris
  behind other windows, its taskbar button flashes. Overview now opens with a line per group (each opening *Notifications* there)
  instead of every row, and its icon carries no count. View → *Notifications* and the palette open it too. In English and 中文.
- A conversation whose account is over its usage curve no longer offers to go on with another agent while another account of the
  same agent has room: Daoris moves it to that account at its turn's end instead. The offer still appears with switching off, or
  where no account of the agent has room.
- A plugin whose performed step creates something (a preview deployment, say) can now name it with its answer, by a schema its
  manifest's `resources` declares. Daoris keeps what it named with the work. Once the work ends, it asks the plugin to remove each
  temporary one through `work/cleanup`, and a result stays. The same request and key are sent again until the plugin answers. Something
  made by an attempt the work had already moved past is asked for at once. For a branch's work, `daoris work state` names each one
  still waiting, and `--entries` lists them all with what became of them. Its cleanup stays pending while one is still owed or an
  attempt's outcome is unsettled. A removal that keeps failing is said as
  blocked after seven days, with the plugin's words.
- A quest published with no ask can now be given its own kind of task and workflow before it starts, with `daoris-driver quest
  workflow <id> --kind <kind>` and/or `--workflow <id>|current` (`--clear` takes it off); the latest stands, and its work follows it
  from its first start, as an ask's choice is followed. A quest's later steps follow it too, unless one has its own. Only you set it,
  and a quest an ask published still follows its ask's choice. Every machine of a shared workspace, and its deployment, need this
  version before one is made: an older one refuses a quest that carries it.
- A workflow whose work you reopened, once its agent makes it ready again, now says that its next step waits for you to go on with
  it on the new work or abandon it, with a button to that step's page. Before, it said the work waited for your done, which that
  workflow does not take. In English and 中文.
- The knowledge server now reads a `docs/` or `.claude/` folder made after it started at the next search, and hears an edit to a
  declared room's `AGENTS.md`. Before, both waited up to five minutes.
- When you said *record the answer again* or *stop* on a quest's close and Daoris could not take it, because the quest's submission
  was reopened or replaced since and the close's work had already moved on, the work's page now says so, naming the quest, in English
  and Chinese. Before, it was said only in the driver's log.
- A session's tree that Daoris set aside after its work landed now drops its installed packages an hour later: each `node_modules`
  beside a `package.json` the repository tracks, which `npm ci` makes again. The rest of the folder (your files, `bin/`, `obj/`, a
  `.env`, what the session wrote) still waits its fourteen days, and a folder anything was written in after it was set aside keeps
  everything. `daoris work state` and `trees list` name what went, and the look's report says it. A file copied into a folder set
  aside now keeps it as well as one written there. Folders set aside before this version keep their packages until their days.
- A press from a terminal that you Confirm after its time has run out is now refused, and nothing runs. Before, a Confirm taken while
  the machine was slow to end it could still run it, and a window saying its card was shown after ten minutes gave it two more. Its
  card has gone by then, so the refusal is said in a notice in the corner. The notification behind the window no longer names the
  press's code (such as `SESSION_INPUT`); it says which terminal sent it.
- A *What needs you* row for a `daoris/…` branch Daoris has no record of now opens the session it was made for, where you can
  discard it, if that session is still listed. Otherwise it opens the workspace's Branches as before.
- `daoris workflow apply <id> --as-graph` saves a workflow's newest version of steps as its next version, a graph, one holding
  checks, stages or a group included. The graph is judged as any graph you save: two checks of one plugin are refused, naming both,
  and nothing is written. The steps version stays as it was, and a go-ahead is said, since in the graph it holds what follows it until
  your yes or your skip.
- A quest whose submission you reopened now says so on its page, under *Reopened*: when, your words as you wrote them (or that
  you gave none), that it waits for its agent to make it ready again, and the session that submitted it, which is told. Before,
  it read as a quest whose agent had not yet said it was ready. A submission also names the session that made it. In English and
  中文; a service from before these shows neither.
- `daoris driver` hands every word to Daoris's own driver program now: its workflows (`workflow list|show|new|edit|apply|import|export|use|kind`),
  `work-cycle`, `brainstorms` and a landing's `--cycle|--no-cycle` too, each saying what it said before. A cycle or a graph whose
  option holds a number by its own text, keys that are numbers out of their order, or letters outside ASCII is now set as written,
  where `daoris driver` refused it; and a verb the family does not have is said with the program's usage.
- A running session's page now shows *Who it worked with* once. It used to add another copy of that line each time the session's
  record changed, and kept the copies after you moved to another session.
- `daoris tool` hands every verb to Daoris's own driver program, as `daoris tool` with the same words, as `daoris driver`
  does. What each verb says is as before, but for these: a delete refused, and a file named for a tool that is not there, are said
  as the window's Tools place says them, with their code, and exit 2; and a file you name is asked its version before it is written,
  with Daoris closed too. A download, an update or a managed use no longer holds your home while it fetches: it waits for the home
  only to make the version and switch to it, saying so if another act holds it for long, and Ctrl+C leaves nothing behind. Two
  downloads of one version at once each finish, one keeping the other's.
- `daoris agent rules`, `daoris agent trust` and `daoris agent settings` are run by Daoris's own driver program now, as
  `daoris-driver agent` with the same words; the rest of `daoris agent` is as it was. Each says what it said before, but for these:
  the rules and their proposals are always your `DAORIS_HOME`'s, so with a wiring file named in `DAORIS_HARNESS_CONFIG` a rule or
  your yes to a proposal still goes to that home, through Daoris's window while it runs; a rules file that does not read is said
  as the window says it; and a change refused because a file does not read is said with its code, and exits 2.
- A press from a terminal that waits for your Confirm in Daoris's window is now said where you look. It is a row of *What
  needs you*, counted in the badge and on the taskbar, whose *Confirm or refuse…* opens its card. While no Daoris window is in
  front, a notification says it too. Its two minutes now count from when a window in front of you shows its card, and a
  press nobody is shown is refused after ten minutes. In English and 中文.
- Where you accept a session's work and its push is held back because its quest was taken back or submitted again while the press
  waited, the review no longer reads it as an ordinary landing. It says the push was held back and no plugin was told, that the
  branch stands, and that you hand it off from the review once you have looked at the quest. Accept… on a session's page says
  the same. In English and 中文.
- Where work accepted automatically has its push held back by its landing's gate, such as a second opinion or a review it now
  waits for, the conversation says the gate held it and that the branch is handed on once the gate lets it go. Before, it said
  its quest was held or taken back, naming the gate only in the sentence beneath. In English and 中文.
- A plugin's steps, and what they create, are now shown where its other declarations are: its page and an offer's page list each
  step with what it takes, gives and is reached on, in English and 中文; `daoris plugin list` and `plugin add` name each step with
  how it is reached; and an update says each step that changes, whole, so a step changed without a new version still shows.
- A session that moved to another agent now reads as one session on its page. Its *Parts* say which agent each part was handed
  over or moved from, and why, such as *moved on from part 2 on codex: its own conversation was lost*. Each part's row says what it
  spent, in tokens over its turns, or that its turns did not report them. Where a line of work ran on more than one agent, the
  head says which agent it is on now. In English and 中文.
- A landing rule in `driver.json` that does not read, such as one holding only `tidy` with no `form`, is now named at Setup: a
  repository's *How work lands* says its own such rule, or its workspace's where it lands by the default merge, and a workspace's
  *Defaults* says its own, each saying that work there lands as though it set none, in English and 中文. `daoris place list`
  already named it.
- Where a workflow closes its own quests, the page now says when you closed the quest before the workflow's end, naming the steps
  that stopped, and when a close went through only in part because another machine won one quest's take. In that case its close
  step would otherwise close that quest over the other machine's take, so *What needs you* offers *Stop its close*. Both are said
  in English and Chinese.
- A session's work now lands on its line's current tip. Where the line moved since the session's tree began, Accept, and the
  automatic landing at done, replay the work onto the line first, as they already did where the line held some of it: a branch
  made for it grows from the line's tip, a merge merges the replay, and the session's tree follows what landed. The review says so
  before the press (*The line moved since this work began…*). Where the replay conflicts, nothing lands: your press offers the
  words that ask the session to rebase, and an automatic landing says them to the session itself, which rebases in its own tree,
  reruns its tests and commits, and its work lands at the next look. A conflict only in files the repository marks
  `linguist-generated` in its `.gitattributes` takes the line's copy of them instead, and the landing names them. In English and
  中文.
- A repository can now declare the command that writes each generated folder, as `generated` in its `daoris.gates.json`
  (`{ "paths": "docs/index", "run": "node tools/orient-index.mjs" }`). Where a landing's replay took the line's copy of a generated
  file and you accepted that declaration for the repository's landed route, the landing runs the command in its replay and commits
  what it wrote on top, so the landed files read as the work's tree; without your acceptance, or with a command only the session's
  own work declares, nothing runs and the line's copy stays. This repository's merge tool reads the same declaration.
- A landing whose replay conflicts only in the repository's backlog (`documents.backlog` in its `daoris.json`, else `TASKS.md`)
  now lands instead of sending the session to rebase: the backlog is merged against the commit both sides grew from, keeping a row
  one side added and dropping one a side removed, as this repository's merge tool already merges it, and the landing says so. A row
  both sides edited, or a backlog conflict beside one in any other file, is still the session's to rebase. The backlog is the one
  the line declares; a session's own work cannot name another.
- Wiring or unwiring a workspace, at Settings or with `daoris remote add|remove`, now changes only that workspace's entry in
  `remotes.json`: anything else you wrote there stays as written, in its order and with its line endings, and a workspace wired
  again keeps its entry's other keys. Settings now refuses to wire a workspace over a `remotes.json` that does not read, saying
  so, instead of writing its one entry over it and losing every other workspace's key, as `daoris remote` already did.
- A driven session that commits its work and then fails before it takes its quest, such as when its connector cannot start, is
  no longer followed by a session that builds the same work again in a new tree. The next session carries the quest on in that
  tree: it is told what was committed and said, takes the quest and finishes from there, and its first line says it carried that
  work on (接续……已提交的工作). A quest that keeps failing so still parks for you after its third failure, with the work in its tree.
- Codex signs in through your browser again, as ChatGPT's desktop app does, so a ChatGPT workspace that turns device codes off can
  add its account: *Add an account…* on Agents → Codex and `daoris agent login codex` open the page, and the device code stays
  beside it (*Use a device code*, or `--device-code` at a terminal). Either way can be switched to while the other waits, which
  stops the first. Where the ports Codex waits on for the browser (1455, else 1457) are both held, by another program or by a range
  Windows reserves, the sign-in says so before it starts and offers the device code; a sign-in Codex refuses shows Codex's own
  line, with the other way offered, in English and 中文.
- A driven session whose background command ends just before its turn does, before its agent was told, is no longer shown as
  waiting for you (等你处理): it stays working until its agent is woken with the ending, or Daoris tells it after a minute's
  quiet, and goes on with its quest. A session that `daoris drive` starts from a terminal now waits on its own background
  work as the app's sessions do.
- A terminal that is not run as administrator can now press into a Daoris that is, such as `daoris session say`. Where
  the running Daoris's pipe does refuse a terminal, it says so (*Its pipe belongs to another Windows account or elevation.*)
  rather than that the pipe did not answer within 5 seconds.
- Several sessions starting at once no longer leave one without its quest tools: a session's connector waits while another
  host is using Daoris's database, where it could exit at its start with *database is locked*. Posting on an ask's channel and
  registering a repository wait the same way.
- A quest's session that was cut off is carried on after you go on with its step, or after it submitted its work, instead of
  sitting as "taken here after the session ended, by a chat or by work outside Daoris": Daoris now judges that by when the quest
  was taken, not by when it last changed.
- `daoris driver` hands its standing choices to Daoris's own driver program, as `daoris-driver driver` with the same words: the
  one your install carries, or the build `DAORIS_DRIVER_PROGRAM` names. A `daoris` with neither, such as a checkout's, says so and
  does nothing. What each choice says is as before; a refusal is said on the error stream, and a refusal the window's route would
  make carries its code here too. `daoris quest retry <quest>` with Daoris closed now judges the quest as the window's *Try again*
  does, and refuses one that is neither parked nor held by your stop. From a terminal Daoris started for a session, a change no
  window confirms is refused: it is yours to make in the window or your own terminal. The window's terminal no longer passes a
  session's marker to the shells it opens.
- A conversation whose agent has lost it goes on by itself in a new conversation in the same folder, handed Daoris's record of it
  and then your words, and says so on both. A conversation its agent could still go on with never moves without you: your words
  wait, and beside *Start a conversation with these words* there is *Go on with Daoris's brief*, which goes on in a new part of the
  same session with that record. The same holds for a session whose quest has closed and for Ask Daoris's conversations. Handing a
  conversation over yourself first asks its agent for a short closing note, which the new conversation is given.
- Ask Daoris in restricted mode reads your checkouts through one tool Daoris checks at every read, on Codex as on Claude Code: a
  file (up to 200 KB, saying when it is cut), a folder's entries, `git status` and `git branch --list`, never outside the
  checkout and never what git ignores. Each checkout its repository lets agents outside read is on by default; turn one off under
  Settings → AI features → *Configured access* → *Reading checkouts*, and the next read of it is refused.
- A plugin's line on stderr longer than 8 KB is shown under `plugin:<id>` clipped to its start and ending ` …`, and the lines
  after it as before, so a plugin that writes without a line end can no longer grow Daoris's memory.
- An agent's page in Agents says what would lapse where its next start goes to an account for its week's last day: *its
  weekly window resets at … with 40% of it unused, as read at …*, as the start's own first line says it, in English and 中文.
- Settings → This Daoris can clear downloads: *Clear unused downloads…* on the *Downloads* row lists every version the agents and
  tools downloaded, with its size and what keeps it (a pin on this machine or a workspace, Tools running it, a setting naming a
  file in it, or a download within the last hour), and one press removes those nothing uses. A version a program is running from
  is kept and said, and the next use downloads a removed version again.
- A repository's and a workspace's Workflow tab now begins with where work there goes: the default, each kind of task, and the
  work that lands on the line, each wired to the workflow it follows and saying what chose it. A workflow can be made a
  verification workflow of checks (marked `verification` in the file you import), which only the route for landed work names:
  choose it on a repository's Setup, under *Line and landing*, or with `daoris workflow use <id> --repository <name>
  --landed`, which shows the `daoris.gates.json` at the line's tip and accepts it. An edit of that file asks you again, with
  *Accept the gates* on the Workflow tab. This version keeps the route and does not run the checks yet. A run's Workflow view
  says which route chose its workflow, and `daoris workflow show` prints the routes before the steps.
- A review's *Accept* or hand button that waits for another landing or push of the same work names the session it waits behind
  (*Waiting behind 0fda18aa…*, 排在 0fda18aa 之后…), and `daoris tree land` and `trees hand` name that session and its
  branch. A landing that does not say who it is, from an older Daoris, is still said only as *Waiting its turn…*.
- On Windows, where the git `PATH` finds is Git for Windows' `cmd\git.exe` launcher, `daoris-devkit` now starts the git
  behind it directly, with the environment the launcher would have given it: one process a git where it made two. Its
  staged scan, which starts a git per staged file, took about half as long on 201 staged files.
- On Windows, the `daoris` command's own children start Git for Windows' git directly where Daoris's git is the system's,
  as the desktop's do: one process where there were two, with the environment the `cmd\git.exe` launcher would have given
  it. A git you named as a file, or a managed version, starts as it is.
- A repository's Setup says which checks its driven sessions run, beside its heavy gates, and `daoris place checks` sets
  the same choice from a terminal. *Light* has sessions run the gates the repository does not mark heavy and the checks their
  change reaches, filtered; its heavy gates are left out of every session. Each session is told so when it starts,
  `daoris gate run` refuses its tree, and on Claude Code each heavy gate's declared command is refused too; an agent
  that takes no rules from Daoris is told them instead. *Heavy at end* has sessions run them once, at their end. Nothing set
  runs as before.
- A named workflow keeps which checks its sessions run: its `work` step takes `checks` (`light` or `heavy-at-end`), and
  `daoris workflow new <id> --from current:<repository>` copies the repository's choice onto it, so a workflow saved from
  a light repository's Current stays light. A session following that workflow takes its version's choice, not the repository's;
  it reaches a run's later sessions now, and its first once a run is bound before its quest is taken. Every workflow saved
  before keeps its version.
- Under *Light*, a session whose tool call or background task runs past 20 minutes is told so once, in its conversation, as
  Daoris's urgent word: what ran and for how long, and that a suite run whole is left to verification. Its row in the list says
  *past its bound: told* beside the call's time. Daoris never ends the call; *Stop* stays yours.
- `daoris ask channel` shows which messages are urgent and, under each message you posted, how far it got in each
  repository it went to: waiting, held, sent, taken, read, partly handed, answered or never reached, as the ask page shows it.
  Your post is still urgent by default. `--ordinary` posts it for each session to read when its turn ends instead.
- Agents no longer go on answering each other with nobody between. A piece of work goes on by another agent's answers alone (a
  helper's answer, a second opinion's findings) at most twice in a row; the third waits for you, in the session's head and foot and
  in *What needs you*, which the badge counts, with *Go on with this answer* and *Not now*. Going on counts as your word, so the
  next two answers go on alone again; *Not now* keeps the answer, which then goes on only with your own words. An answer taken
  while the agent is working, and your own words or Daoris's, never count.
- `daoris profile use` and `daoris agent list` say the next start's fourth step as the driver takes it: within a week's last
  day, the account whose unused room under its curve would lapse the most per hour to its reset. An agent whose sessions do
  not say their use no longer lists that step, and the note shown before any account has said its use no longer claims a
  reset learned from a limit ranks anything.
- The desktop's machine log keeps every line when a second launch writes beside the running Daoris, where before their lines
  could overwrite each other's in the day's file. An error that ends the desktop's application is written there before the log closes.
- Settings → Driver lists the plugins installed here under *Installed plugins*: whether each is on, whether each of its servers is
  approved for Ask Daoris and which writes you accepted, and *Open*, which takes you to the plugin's page, where you change them.
- A recovery ref a branch or a tag of yours holds is now kept for 30 days from when Daoris made it, where before they counted from
  its commit's date, so one made for older work could go at the next tidy. Recovery refs made before this version still count
  from their commit's date.

- A usage curve that breaks a rule is refused naming its row, as the curve's editor shows it (*`weekly`'s row 2 has used
  20%…*, 第 2 行), on the Accounts screen, in `profile use --curve` and in Ask Daoris, where it said *point*.
- A driven session whose own conversation cannot be resumed moves to a new session by itself only where waiting would not help.
  A refusal from its agent still carries it on, handed what Daoris kept of it, but a conversation open in another client of its
  agent now waits for you until you say more. Claude Code ending before it reopens a conversation is tried once more first, in a
  conversation as in a driven session, and said apart from a conversation the agent no longer has. A session whose agent is no
  longer installed waits for you to hand it to another, and one whose run could not start ends failed with your words still on
  it. Each move to a new session is said on both sessions, with how much context the old one held and the brief's size.
- A machine fact Daoris could not judge in time, such as the help room's under load, is logged once as late, no longer a
  second time as an error.
- Ask Daoris no longer suggests setting a line for a repository you imported but Daoris does not drive: its *no line*
  starter, like the setup guide, counts only the repositories Daoris drives.
- The desktop window no longer starts out looking like a browser while Daoris's driver is still coming up. Sessions, the
  machine's Settings and the place you last had open stay where they are, and the status bar says the driver is *Starting*,
  where before the window moved to Overview, hid them and said Settings was a browser's.
- A session that goes on from another (a hand-over, a move onto another account, a carry-on, a fallback) can read what its
  brief left out: Daoris's connector gains `line_read`, which pages the earlier parts' words, messages, tool calls, plans and notes
  from this machine's records, a bounded page at a time, and the brief's note of what it left out names it. It changes nothing,
  reads only the session's own line and never crosses the network.
- *What needs you* lists a piece of work only where you can do something about it: work nothing records, or a session's
  tree that only the session branches list on its workspace's Branches can remove, and its Open goes there. Such a row is
  named by the session that worked in the tree, never by the tree's folder path, and says why once in the page's language.
  A branch the clean-up kept says why in your language on its session's page, and says it will try again only where it will.
- A finished session's tree that holds a repository inside a folder the project ignores, such as a test's scratch, is now tidied
  away like the rest of its ignored files, moved aside for 14 days, instead of waiting in *What needs you* as a cleanup nobody
  could do. A tree holding a repository the project does not ignore still waits for you.
- A repository moved to another workspace takes its knowledge with it: the workspace it moved to counts and searches its
  entries at once, rather than after the index is next read. Where the Overview finds the index empty, it offers *Refresh
  the index* there.
- A piece of work you asked for has one name. A session's page heads it with the ask's short title, as its row in Sessions does,
  and a quest an ask becomes takes the ask's short title where none other was given, instead of the ask's words cut short.
- In Chinese, why a quest is sitting is now said in Chinese for every reason the driver gives: the concurrency cap (with its
  number), a session or an earlier quest holding the repository or the tree, a question it waits on, a second opinion, a
  repository not registered or not adopted, and a reopened source. The status bar says the recall tier in the page's language
  too, with what it means in its tip.
- A session waiting on its own background work, such as a long test run, now ends within about a minute once its quest closes,
  is declined or asks another repository, instead of working on until the session timeout. It is recorded completed where its
  quest reached done, its conversation says the work still running ended with it, and that work ends with its process.
- A session running a long tool call, a shell command above all, says it in a few words: its row in Sessions and its page's head
  each show the call's first 40 characters or so, the same call in both, and hovering shows it whole. The row keeps room for
  its kind, its tree and when it moved, and the head's facts stay on one line.
- The Sessions icon counts the sessions Daoris is running for you, and the status bar shows the same number; neither counts
  a conversation you hold yourself, Ask Daoris's included. Something in Sessions waiting on you is a dot in the waiting colour
  beside the count, and hovering the icon says both in words. The window's title keeps to the count *What needs you* shows,
  and the chip beside the browser's button names the browser in Chinese too.
- Agents on one ask now tell each other things without stopping each other. A message an agent posts on the ask's channel is
  ordinary unless it says it is urgent: an ordinary one waits for a natural point, beside what the session is told anyway when its
  turn ends, its next part, or its own read of the channel, and an urgent one reaches a working session at its next step (three of a
  part's posts at most). Every answer an agent gets from Daoris's tools says when messages wait for it. A helper's answer arrives as
  the next turn, or at the next step where the agent asked for it urgently. On the ask's channel and a session's panel, each message
  says what it reached in each repository: waiting, held, taken, read, answered, or never reached once the ask's work ended, and
  *Send to its session* sends one on.
- A change Daoris could not make is said where you pressed it, no longer in a corner toast. Turning Ask Daoris's full access on
  asks once, waits for the driver with *Waiting…*, and says a refusal inside the ask so you can press again; a switch back is said
  under its chip. A refused change to a session pause is said under that row on Setup and in Settings → Driver, with its choice
  still open, and an ask's review choice or *Apply* says its refusal beside the press, keeping what you typed.
- A heavy run is seen running and waiting. A session running its repository's heavy gates says which gate of how many and for
  how long, on its rail line and its head, and its *Details* lists the gates; a session waiting for another's heavy run says
  whom it waits behind, a link to that session, in a neutral colour, never in *What needs you*. A repository's *Details* has a
  *Heavy run* row naming who holds it and who waits, and `daoris gate run --look` says the same in a terminal.
- The Quests list shows one row for one piece of work: an ask that became a single quest is that quest's row, named by the
  ask's short title with the ask on its second line (its page opens from the row's right-click menu), and the Asks group
  keeps only asks still waiting on something of their own. A published ask no longer wears the finished colour.
- How many sessions Daoris starts at once on this machine is set in Settings → Driver, beside the strike limit and the
  cool-off, and `daoris settings cap <n>` sets the same number while Daoris runs. It counts the sessions Daoris starts, never
  a conversation you hold yourself.
- Restricted Ask Daoris can change five ordinary settings itself where you grant them: Settings → AI features → Ask Daoris's
  access → *Configured access* → Chosen settings lets you choose notifications, a repository's or a workspace's session
  language, how long a session may run, how many run at once, and the cool-off, each on its own. It changes them with no
  Apply, through the same checks as Settings, on every agent, Codex included; each change is kept in the machine log, and any
  other setting is still proposed for your Apply. The browser's row now shows its plugin's approval as it stands, and its
  *Manage* opens the plugin's page, the one place it is changed. On an agent that takes no permission rules, the browser and
  scoped checkout reads say they are unavailable until Daoris serves a tool that can hold them.
- A session started under full access says so: its head wears a *Full access* warning chip, and its *Details* list each pause
  (permission prompts, intake routing, landing, go-aheads, questions) as it was when the session started. A session started with
  any pause on wears nothing new.
- Nothing in the window says it is empty before Daoris knows. While the sessions, quests or usage are still being read, the status
  bar's count, Overview's quest tiles and an agent's *Usage* show placeholders, not *0 sessions*, *nothing is waiting* or *nothing
  measured yet*. A read that failed says why, and no longer says an ask or a session is gone. When Daoris reads a list again whole,
  *What needs you* and the session, quest and ask lists keep what they showed, dimmed, until it lands.
- Editing a work cycle on Setup no longer starts its plugin steps again where the edit leaves them be. A step you did not touch,
  and nothing it waits on, keeps what it reached, a skip you made and a step it already started; only the step you edited, and
  what follows from it, runs again. Work reached before this release is kept until the first edit after it.

- A session that goes on in a new part, on another agent, on another account or after it was cut off, is handed everything it
  took: every word you said, once, what each turn did, where the work stands and the last check that failed, not just its last
  words. A handed-over conversation opens with *Daoris's brief of the session it continues*, folded. A session's Parts strip
  says how each part began: carried on, retried or handed over.
- A named workflow's version saved as a graph lands its work once: it holds one landing, and at most one second opinion and one
  look. `daoris workflow apply` and `import` refuse one that does not, saying which, and a stored one reads as unreadable with
  the same words. Your look no longer has to be wired after the second opinion: Daoris already holds its set-up while an agent
  reads the opinion, so the look can stand beside it, and both still come before the landing.
- A session's page puts its conversation higher: the lines above it, its details, how the work ran, the folded parts, who it
  worked with, the channel, where the work stands and how it came to be, now sit 8 px apart instead of 16, and so do the page's
  head above them and the conversation below. On a half-width or narrower window the page's head keeps *Stop…* beside the title
  as its square button (its name in its tip), and how the work ran stays one line, its stops cut short with the whole line in
  their tip. A typical session's conversation starts within the top 200 px at every width.
- Your limit of sessions at once counts what the driver starts: a quest's session, an ask's intake, a helper, a second opinion and
  a brainstorm's or a meeting's pass. A conversation you hold, an Ask Daoris conversation or a chat, takes no place under it, idle
  or working, so conversations left open between turns no longer hold quests back. Ask Daoris says so when it describes the limit.
- A session's agent can ask to hand its session over to another agent, with a note of where the work stands that the next agent
  reads as its claim, after what Daoris kept of the session. Each repository's or workspace's *Hand-over* row on its Setup, and
  `daoris settings handover`, say what such an ask does: by default it waits at the foot of the session's page with *Hand over to …*
  and *Not now* (or `daoris session hand-over <id> --approve|--decline`); set to take it, the session goes on with the next
  agent in your order once its turn ends, never in the middle of one; set to refuse, the session's timeline says so. A session that
  was itself just handed over cannot ask again before a turn of its own.
- A landed branch's page draws how it landed as a flowchart, folded under *How it landed* above its commits until you open it:
  its tries to land, three alike in a row folded into one you can open, the landing with who accepted it, each later session that
  moved it on, the push, its pull request's latest answer, where its work ended, its clean-up and what is kept for recovery. The
  work's milestone on a session's page and a run's landing step open it. `daoris trace` now names the session a landing was
  made for, each session that moved it on, and the units of work it carries, and finds the landing from any of those sessions.
- Where a piece of work stands reads in one line on a session's record, folded: *Ended · clean-up pending · recovery kept
  until 10 Nov*, which says *blocked* and *held for you* when something waits on you, and opens in place to four facts, the end,
  the result, the clean-up and the recovery, each marked by its own colour: reached and kept in green, a clean-up that waits in
  grey, a blocked entry in red, and a recovery with nothing kept with no mark. A plugin step's attempt held for you stays its
  own row under them. A tidied branch's row says *blocked* and *held for you* in the same line.
- What you say to a session or a conversation while it works is kept on its record before it waits, so a restart of Daoris never
  loses it: once Daoris is back, the same session goes on with your words in the order you said them. A word Daoris had already
  written to the agent when it went away may have reached it, so it is never sent again: its place says *It may have read this; its
  answer was not kept*, with *Say it again* under your own words. Under words the agent took, the conversation shows when they were
  sent, taken and answered, each only where Daoris saw it.
- A driven session never runs without its own tree. Before a session goes on in its tree (your words, an answer, a carry-on
  or a further part), Daoris checks git still has that tree. If the folder was removed and the session's branch is still there,
  Daoris makes the tree again in the same place on that branch, and the session's conversation says so. If the branch is gone
  as well, the session does not start anywhere else. It waits for you, and its conversation says what went and how to go on;
  your words stay waiting on it. Before this, a session whose tree was gone could start with its shell in the repository's own
  checkout, or in a fresh tree without its commits.
- A session's Timeline draws its states as a flowchart, the one it is in lit and going on drawn as a guarded move; a session page draws its parts as a flowchart in the parts strip's place, the strip its list, and Accept's plan as a dashed node of where they would land.
- Signing an account in says where it is and for how long: *Starting*, *Waiting on your browser*, *Checking who signed in*
  and *Joining the lists*, each with its time, the one now counting. Codex's device code shows under the browser's step with
  when it expires, and the link and the code are there again when you come back to the page mid-sign-in. A sign-in that ends
  without signing anyone in says why in its own panel, with *Try again* and *Close*; one you cancel closes saying nothing. Under
  a row of *What needs you* the sign-in shows its step now alone.
- `daoris gate run` holds a heavy gate's Jest or Vitest to two workers when the gate runs it through `yarn test`,
  `yarn run`, `pnpm test` or `pnpm run`, as it already did through npm. The flag goes where that yarn or pnpm version passes it
  on to the script; the version comes from the `packageManager` field or the install's own record. Where the version is not
  recorded, or is one whose argument handling was not read, the gate runs as written, and the run says why under the gate's line.
- A driven session's own tree is locked while the session holds it, so a tool that prunes merged branches or removes clean trees
  no longer takes it mid-session: `git worktree list` shows it locked for `daoris session <id>`, and git refuses `git worktree
  prune` and a `git worktree remove` without `--force` on it. The lock is lifted when the session ends, and kept while it waits
  on you; a lock of your own on a tree is never changed.
- A change of a repository's permission prompts reaches a driven session already running there at its next turn, whether made on
  its Setup tab or with `daoris place access`. Where you have said something to the session for its next turn, its run ends as the
  turn ends, never mid-turn, your words wait on it, and at the next look it goes on in the same conversation under the new setup,
  saying the change. The session's console says when a change made in the window applies, and the terminal says how a running
  session takes it.
- `daoris driver`, `agent`, `plugin` and `tool`, run while Daoris is open on the same home, hand each change to Daoris instead of
  writing its files beside it: Daoris's window asks you to confirm it, and every window shows it at once. With Daoris closed they
  edit the files as before. A Daoris that is open and does not answer refuses the change, and nothing is written. What needs the
  terminal itself (an agent's install, sign-in, key and pin; a tool's download) still runs there.
- Settings, This Daoris and a repository's or a workspace's Setup use the pane. A setting's value sits beside its words, on one
  label column a card shares, so a card's values form one column the eye runs down rather than sitting at the pane's far edge;
  a row's acts follow its value, and a notice sits under the value it is about. Below about 512 px of card each value sits under
  its words. Cards are 16 px apart. A form (a remote's address and key, a favourite's address and title, a rule, the heavy
  gates) takes the width its content needs up to the pane, by the pane's own width rather than the window's, and stacks its
  fields where the pane is narrow.
- A change of Ask Daoris's access reaches a running conversation at its next turn. Choosing full access or restricted, or granting
  or taking back a housekeeping operation, ends the conversation's agent as its turn ends, never mid-turn and at once where it is
  idle, and your next words go on in the same conversation under the new access, its history kept. Its console says so; the chip
  and *Configured access* mark the change *next turn* until then; and the panel keeps that conversation in view, so your words go
  on in it rather than starting a new one.
- *What needs you* is judged once by Daoris for every window, which then shows it as it moves: no window works it out from its own
  lists, and its count on Overview, on Sessions and on the taskbar button is the same judgement as the band's. Until Daoris has
  judged it, the band shows placeholder rows rather than *Nothing needs you*. A plain browser lists nothing there and says *What needs
  you* is the app's to show. Ask Daoris's conversations are no row of it and no count of the Sessions badge.
- A quest's page draws its statuses as a flowchart, folded under *Flowchart* after the chain until you open it: open,
  taken, done and declined, the one it stands at lit, and under each the moves out of it and what makes each. It is drawn
  left to right on a wide page, top to bottom on a narrower one, and as a list at the side bar's width; *Show as list* gives
  the list at any width and is remembered. The arrow keys move between the statuses and follow a move, and a screen reader
  hears each status with every move into and out of it.
- When you reopen a submission, the session that made it is told even while it still works: at its next step where its door
  takes words then, and when its turn ends where it takes them only then. What Daoris tells a session, a reopen or a step you
  went on with, shows in its conversation as *Daoris's words*, never as yours, and is not listed among your waiting words. A
  reopen that a later submission answered before the session read it is not sent, and the conversation says so. Your own
  words, even when they repeat Daoris's sentence, stay yours and never bring a branch up to date as Daoris's go-on does.
- A quest's flowchart now shows how the quest actually moved, read when you open it, in a browser as in the window: the moves
  it took drawn heavier, who made each and when, and inside each status what happened there, oldest first and three before
  *n more*: a wait, a submission, your verdict, a conflict marked ✕ and its dismissal, and a move that was recorded but not
  applied. A conflict that tried another status is drawn as a refused move toward it until it is dismissed, and a done held
  for you says what it awaits in the colour of what waits on you. A service from before this keeps no moves, and the
  flowchart says so. `daoris trace quest <id>` lists the same moves.
- Words to a working session no longer stop its turn. While a turn runs the box's press is *Send*, which reaches the agent at
  its next step where its door takes words then, and the menu beside it sends at another time: *When its turn ends*, *At its
  next step*, or *Now, cutting its step*, offered only where the agent can be steered and otherwise shown with the reason.
  Each waiting word has the same choices, *Make urgent*, *Make ordinary* and *Send now*. Where a session takes words only when
  its turn ends, they wait for it, said so, and *Stop its turn so this goes next…* beside them stops the turn on your own press,
  asking first; a Claude Code run started with `claude -p` has no such stop and offers none. `daoris session say` takes
  `--level ordinary|urgent|now` (`--now` is `--level now`), and `daoris session stop <id> --turn` is the same stop.
- Done work and its pull requests move on sooner:
  - Focusing another main window asks about an open pull request as focusing the first one does.
  - A pull request whose line you fetched within a minute of its last check is asked about at the next chance after that minute,
    where the fetch was forgotten until you fetched again.
  - Done work whose hold or review you let go while its session was still running lands as that session ends, instead of at the
    next full look.
  - A `daoris/…` branch Daoris did not record is shown, in Ask Daoris, `daoris work state` and the page, in a repository
    where nothing else of Daoris's is recorded too.
- `daoris session archive` and `unarchive` run in a terminal while Daoris is open now ask Daoris's window instead of
  acting beside it: a card under the window's title bar names the press, every value it carries and the program that sent
  it, says Daoris cannot tell whether you ran it or an agent did, and offers *Refuse* and *Confirm*. The terminal says it
  waits, then prints what it printed before; refused, or left two minutes, nothing is done and the command exits 1. At most
  five wait at once. With Daoris closed, the commands act on their own as before.
- The Daoris folder keeps each kind of thing in a folder of its own beside `data/`: your sign-ins in `profiles/`, the agents'
  work in `work/`, what Daoris downloads again in `cache/`, what a running Daoris holds in `run/`, and the logs in `logs/`, so
  `data/` holds only your settings and records and no key. An install's `INSTALLED.md` says what each folder holds and which to
  back up. An install from before moves into them once, at a start after its update has settled with nothing else of the
  folder running, and says what moved; account homes, session trees, rooms, kept files and `data/bin/` stay where they are.
  A `daoris` installed apart from the install and older than it no longer sees the keys, the remotes or the running Daoris:
  update it too.
- The terminal judges a workflow's graph as the desktop does, in the same words, and saves what it judges:
  - `daoris place landing … --cycle <file>` sets a landing rule's cycle after the landing, and `--no-cycle` takes it away;
    `daoris place work-cycle <repository> quest|ask <file>` sets the cycle a quest or an ask follows to its end. A cycle that does
    not hold, such as one whose steps wait on each other, is refused naming its first problem, and nothing is written.
  - `daoris workflow apply` and `import` take a workflow version that is a graph, and write every version back as it was
    read, so a number written `1.0` or an option's keys in their order stay as you wrote them.
  - `daoris place list` names a landing rule in `driver.json` that is no rule, such as one holding only `tidy`, and says that work
    there lands as though it set none, where it was skipped without a word.
- A session's state reads the same in the list, its page and `daoris session list`:
  - An open conversation in a tree of its own offers its work to land in the Sessions list and the terminal once its turn
    ends, as its page already did.
  - A session the words of a reopen go on in is listed as going on, or with what holds them, though a later session of its
    quest ran after it.
  - A session whose start was left waiting by a Daoris process that closed or crashed is ended by the next look, instead of
    holding its repository or Ask Daoris until you stop it.
  - A step stopped by your reopen of the work it grew from is carried on once you go on with it, where the service had
    refused it.
  - A session on an agent run without its protocol that ended its turn while its own background work still ran is carried
    on in the same tree, saying so, instead of waiting on you as if it had asked a question: that agent ends such work with
    the turn.
- Two changes to this machine's driver settings made at once, from Setup, Ask Daoris or the terminal, no longer lose one:
  each waits for the other's write, and two repositories made drivable, held or given trees from two places at once are
  both kept. Plugins, permission rules and API keys wait for each other's writes the same way. A repository named twice in
  different case in `driver.json` (a line, reading or writing across, a forgiven quest) is now read as first written by
  both the desktop and the terminal.
- Restricted Ask Daoris can clean up Daoris's own branches and trees where you grant it: Settings → AI features → Ask Daoris's
  access → *Configured access* → Daoris's housekeeping lets you choose to inspect what the cleanup would remove, clean up the
  branches it clears, and discard a session branch by name, each on its own. It does these through Daoris's own tools, on
  every agent, Codex included: each branch is judged again as it goes, nothing is forced, a branch a running or waiting
  session holds stays, and only repositories of the conversation's workspace are reached. A grant takes the conversation's
  next start; taking it back refuses its next use at once.
- Under a repository's asking permission prompts, a tool call its rules do not allow now waits for your answer instead of
  being refused: the session's page and *What needs you* show the call as the agent named it, how long it has waited and
  that it is refused after 15 minutes, with *Allow once* and *Refuse* as the agent offers them. Allowing lets that call
  alone run; the window's badge counts the wait. *In the conversation* on the waiting call leads to that call in the
  session's conversation, so you can read what it asks in context. An agent not run over its protocol still refuses it,
  and says so. The session's row in the list and its head say the call waits for your answer, and for how long, rather than that it runs.
- The window minimizes, maximizes and restores with Windows' own animations, Win+Up and Snap maximize it, and a window
  minimized while maximized comes back maximized from the tray, a notification or a later launch (the UI kit, Shenora
  0.22).
- Closing Daoris while a session waits its turn to start ends the wait at once, rather than starting the session first to stop
  it. A finished session you had written to, closed before it went on, keeps how it ended with your words still waiting, and
  goes on with them the next time Daoris starts.
- A terminal's words or stop for one session no longer wait behind another session's slow delivery, and the plugins'
  evaluation steps run beside the driver's look instead of holding the next one.
- The sessions list no longer runs git in every ended session's tree each time a window refreshes it. Whether a tree holds
  work to review is judged once per repository as its branches move, and every open window reads that, so more windows cost
  no more git, and a tree's *Accept* leaves the list as soon as its landing is done.
- A repository's heavy checks run one at a time across its trees: `daoris gate run`, run in a checkout, runs the gates
  its `daoris.gates.json` marks `"heavy": true` one after another, or the one `--gate <name>` names, and stops at the first that
  fails. A second run of the same repository, from its checkout or any tree of it, waits rather than running beside the first,
  and says whose run it waits behind and for how long. Everything a gate starts, a build's lingering workers included, is ended
  before the next run begins, whether the run passed, failed, was stopped with Ctrl+C or was killed.
- In an installed Daoris, a session started in a repository that marks heavy gates is told to run the checks that cover its
  change while it works, and those gates once, at its end, through `daoris gate run`, so two sessions finishing
  together take turns. A repository that marks none is told nothing new.
- A repository that marks no heavy gates of its own can be given them on this machine, never in the repository:
  `daoris place heavy <repository> "build=npm run build" "test=npm test -- --maxWorkers=2"` sets them in the order they run
  (`--cwd <folder>` after a gate runs it in a folder of the repository), `--clear` takes them away, and `heavy` alone lists
  them. `run-heavy` then runs them for that repository, and its sessions are told to, wherever its own `daoris.gates.json`
  marks none.
- A repository's Setup shows those heavy gates under *Heavy gates* and edits them there: each gate's name, command and
  folder, moved up or down, removed or added, then saved as one list in its order, or cleared. A list the driver would not
  run (a gate with no name or no command, a name twice, a folder outside the repository) is refused under *Save* in the
  driver's words, with nothing changed.
- A working session's row in the sessions list says the tool call its agent is inside and how long it has run, *running npm
  test for 8m*, as its page's head does, timed from the call's start even where it began before the window opened. A tool
  call the rules refused no longer reads as still running.
- Three of a repository's pauses can be turned off at a terminal, for the repository, its workspace or this machine:
- Ask Daoris follows the window's workspace. A conversation starts in the workspace the window shows when you press send,
  and stays there if the window moves while it starts. A window that shows every workspace asks which before it starts one,
  keeping your words in the box. Its history lists the window's workspace's conversations, or every workspace's with each
  labelled, and searches only the one chosen. Another workspace's conversation can be read from any window, named as that
  workspace's, and *Switch to games and continue* moves the window there before you write to it. In the terminal,
  `daoris ask-daoris list` takes `--workspace <name>` or `--all`.
- Removing a session's tree no longer deletes what a link in it points at. On Windows git's removal followed a junction out
  of the tree, so a tree holding `npm link`'s link, a workspace's junction or a link of the session's own could take files in
  your checkout or another repository with it. Each link in a tree now goes as a link before git removes the tree, whether
  you remove it, a landing or the clean-up does, or an opening is undone; a tree with a link that will not go, or whose own
  folder is a link, stays, and says why.
- Two of a repository's pauses can be turned off at a terminal, for the repository, its workspace or this machine:
  `daoris place access <repository> routing=intake` lets an ask's intake publish to its own best choice of repository rather
  than ask you which, saying in the quest that the route was its choice, and you can still publish the ask elsewhere.
  `goAheads=never` stops a session asking go-aheads before acts outside its repository or on a production system; a go-ahead your
  own words on the ask or the task demand is still asked. `landing=rule` lands a session's finished work when its quest is done,
  without your *Accept…*, as a branch rule's *Accept automatically* does: on its branch, and pushed with a pull request where the
  rule names a plugin. A held done still waits for you, and a rule that merges still waits for your Accept, its conversation
  saying why. A landing the setup accepted says so, and whose setup it was, in its session's *How this came to be* and to Ask
  Daoris. `full` turns them all off. Nothing changes until you set it, and a
  session that goes on in its own conversation is told where its go-aheads changed since it started.
- A session's own tree of a Node repository starts with the dependencies your checkout installed with npm, copied in where
  the tree's `package-lock.json` is the checkout's and the checkout's install is at it, so its session no longer spends
  minutes on a fresh `npm ci`, and is told to skip it. The tree's opening names what was copied, or says why a project was
  not: its lockfile moved, pnpm or yarn installs it, the checkout has not installed it, or git does not ignore it there. A
  copy, never a link, so nothing the session installs or builds reaches your checkout.
- A driven session asks you only what it cannot decide: a credential or a sign-in, a choice the task leaves to you, or a
  go-ahead (for an act outside its repository or on a production system, as before, or one its repository or task names). A
  name, or which of two sound ways, it now decides itself and says under *Readings* in its closing note, for you to change in
  review. It asks in its last message, and goes on in the same conversation when you answer. A session that asks again after
  your answer is announced again, and one you had already answered is not.
- Ask Daoris can act on this machine itself, if you choose. `daoris ask-daoris mode full` runs it with full access from its
  next start, in its agent's own mode that asks nothing (Claude Code's `bypassPermissions`, Codex's full access). It then has a
  shell, file edits, Daoris's commands and every plugin server here, and your own denies still hold where its agent takes them.
  Restricted, the default, is Ask Daoris as it was: it reads and proposes, and you apply. `daoris ask-daoris mode restricted`
  takes it back. On an agent with no such mode, the DeepSeek Harness or a plugin's, it does not start in full access, and says so.
  A conversation keeps the mode it started in while it runs, and its console says when a change takes it: end it, and your next
  words resume it under the mode you chose, which its transcript says first. `daoris ask-daoris list` marks a conversation that
  ran with full access.
- A session that waited on its own background work no longer hangs after it: when the work ends and Claude Code wakes the
  agent by itself, that turn's end is the session's end, where Daoris used to send a prompt the agent never answered and wait
  for the timeout. A session the timeout ends after its quest reached done is recorded completed, and its conversation says it
  timed out rather than that the agent exited.
- Several tasks no longer wait for each other to start. A task whose start is slow (its tree being made, its account being
  chosen, a plugin taking its time to answer) holds only itself: a task published meanwhile starts beside it, and the slow one
  is still started once, in its place under your limit of sessions at once. The sync with a remote runs on its own, so a remote
  that is slow to answer holds no task here, and each workspace's remote is synced at once. A plugin hearing that a session
  ended, and a brainstorm's or a meeting's packet being gathered, no longer hold what starts next, nor do a second opinion owed
  being weighed, a helper's answer being handed, or done work being chosen to land; a chain's next step whose second opinion is
  not weighed yet waits for it rather than start without it. Each of Daoris's looks writes
  in the machine log how long each of its parts took, and a part still running after five seconds is named there as it runs.
- A start no longer asks each account's agent how much it has used before choosing one, a process and a few seconds each
  time. Daoris works it out from the account's last reading and its own sessions on it since, and asks only where that comes
  within ten points of the account's usage curve, where the account has gone thirty minutes unread, where Daoris cannot weigh
  what it spent there, or after a limit or usage credits were said; *Read now* still asks at once. Whether an account is near
  or over its curve is still only what its agent said. Where Daoris's own turns moved an account's use since its reading, the
  start's first line says that use as projected.
- Each window holds Daoris's own state (what it drives and holds, the choices on Settings, what is running) as Daoris sends it
  when it changes: a choice made in one window or at a terminal shows in every window, and an open window no longer asks for
  it again when Daoris looks, when something changes elsewhere or when the window is brought forward.
- Ask Daoris starts at once. It no longer reads every repository and session tree with git before its first answer: Daoris
  keeps what it knows of the machine as it changes (a branch moved, a session ended) and Ask Daoris starts on that. Where
  something is not read yet, a repository whose line Daoris has not looked at, say, Ask Daoris is told so rather than guessing,
  its conversation says so first, and it learns the rest as it is read.
- Choosing an account for a start no longer waits for a question Daoris is asking another account: a sign-in or usage read
  that is slow to answer holds only the start that asked it. A start whose account another question still holds after 30
  seconds runs on the next account of its list, or waits for the next start where none is left, rather than running beside
  that question, which could sign the account out.
- An agent you start, Ask Daoris's among them, and a session going on with your words no longer queue behind Daoris's own git
  work for a place to start: of the four starts Daoris makes at once, its background work holds at most three, and a place that
  frees goes to yours first. Every git Daoris runs now has a bound, two minutes for a question and ten for work on a tree or the
  network, so a git that never answers (a lock, a prompt nobody types) is stopped there with what it started, and what it was
  reading is read again at the next look. A review's read and a file's preview stop their git when you leave them, and a task's
  stop no longer waits for ever on a session that does not answer.
- Ask Daoris can use Daoris's browser again, once you approve it. The *In-app browser* plugin, 1.1.0 (its page offers the
  update), offers its `browser` to Ask Daoris as well as to every session: its page says at its head what Ask Daoris is not
  handed yet, and under *Ask Daoris* you approve all its reads and tick each write you accept (clicking, typing, filling a form
  and the like), or withdraw it. An approval an update changed says so and asks again. Ask Daoris says once, at the start, what
  it lacks and where it is approved, and can propose the approval itself: its card names the plugin, the server and every tool,
  reads and writes apart, and nothing changes until you press Apply. A tool that runs commands or a page's own code is never
  handed to it. At a terminal, `daoris plugin approve <id> <server> --writes <tool,…>` accepts only the writes named.
- In a week's last day, a start now goes to the account where the most of its week would otherwise go unused, for the hours
  left to its reset, rather than to the one that resets first: three points resetting in two hours no longer go ahead of half
  a week resetting in twenty. Only a reading of the week's use counts; a reset known with no reading ranks nothing. Daoris's
  smart curve lets the week rise from 95% to 100% as its reset nears, so less of it lapses, and a session that has to move
  goes where more would lapse. The start's first line says why: *its weekly window resets in 20 h with 40% of it unused, read
  10 min ago*, in English and 中文.
- Ask Daoris no longer sits silently while it starts on a busy machine. It waits up to 30 seconds to read this machine for its
  room; past that it starts on the room as last written and says so in the conversation, and the room is written again once the
  reading finishes. On a machine where Ask Daoris never ran before, the start ends saying why instead of waiting. A
  conversation left waiting to start by a Daoris that closed, which kept every new Ask Daoris conversation from opening, now
  ends when you stop it.
- A folder beside an agent's accounts whose name ends `.lock`, or starts with `.`, is no longer taken for an account: Claude Code
  makes such folders to lock an account's home, and two were listed, signed in to and run in. Nothing is deleted. Ask Daoris
  names each one, and says when one holds a sign-in: rename it to an account's name while nothing runs on it to keep it.
- Each main window of Daoris holds its own workspace. Choosing one in a window changes that window alone, and reloading it
  keeps it; a window opened later starts from the workspace last chosen in any. A session's own window keeps the workspace its
  session belongs to, or follows the window it was opened from, never another main window, and so does the monitor. The page's
  title names the workspace, *Daoris (道衍) — games*, which a browser's tab shows; the desktop window's own title does not say it
  yet.
- Daoris keeps every usage reading it sees, in `usage-history/` in its data folder: each window's use and reset as a session or a
  read said it, the account's plan word and when, for the estimate of how much work each window holds that comes later. Nothing
  reads it yet. It stays on this machine, holds no email, organisation, key or words, keeps 90 days and 64 MiB at most, and says
  what it pruned.

- A quest whose take on this machine lost, to another machine's take or to the reopen of the work it grew from, offers two
  choices under *Conflicts* on its page: *Drop mine* puts the conflict away and moves nothing else, and *Bring mine forward* takes
  the step again from this machine, so its kept session goes on (`daoris remote sync forward` at a terminal). Where it cannot be
  brought forward (another machine holds the step, the step is closed, or its source is reopened) the page says why. A
  bring-forward that loses again says so, one made offline reads *unconfirmed* until the remote answers, and a settled conflict
  says how it ended. A step the reopen holds names its go-on and abandon the same way, and says that abandoning declines it for
  every machine. Once brought forward, confirmed or offline, the stopped session is carried on at Daoris's next look in the tree
  it worked in, brought up to date first with the work its step grows from, and only once: if that session stops too, the same
  press does not carry it on again, and a bring-forward that lost again carries nothing on. A done, a decline or a set-up refused
  on such a step names these two choices too, and says when *Bring mine forward* stands where it does not yet.

- Beside the readings, Daoris keeps every turn's tokens in `usage-history/`: input, output and cache as the agent reported them,
  the account the session ran as, and the model they were spent on where the agent said it, with a helper model's share kept
  apart and a stopped turn marked. It shares the readings' 90 days and 64 MiB, stays on this machine, and holds no email,
  organisation, key or words. Codex's turns say their counts' meaning is not yet known.
- The machine log (Settings → Logs, `daoris logs`) now holds the warnings and errors of the window's own toolkit and
  engine, which until now were written nowhere: among them why opening Daoris again did not reach the Daoris that runs. Opening
  it again is written as it arrives (`window.launch`), and anything that stops its window opening is written too.

- A first brainstorm across agents, at the terminal: `daoris brainstorm "<question>" [--repository <name>] [--agents a,b]`.
  Daoris freezes one context packet from its own knowledge of the repository, which `brainstorm show <id>` prints whole; nothing
  goes to any agent until `brainstorm send <id>`. Each named agent then proposes once, in a folder holding only that packet,
  answers that break the proposal schema get one retry, one agent ranks the proposals without knowing whose they are, and the ranked
  document, saying who proposed what, is kept on this machine until `brainstorm clear <id>`. It changes nothing in any repository.
  An agent answers through two tools of Daoris's connector, which say a malformed answer's faults back so it can answer again,
  and that connector is the only one it is handed. Claude Code is also held by Daoris's rules to reading that folder and calling
  its one tool: no edits, no commands, no web. Another agent is given only what the folder holds, and whether it stays inside
  is not measured yet. A machine with no connector starts no pass. No real agent has run one yet.
  `daoris brainstorm` does the same from any terminal, `show`, `send`, `clear` and `list` included, through the Daoris running
  on this machine: it asks only this machine's own service, and a brainstorm is never kept on a shared host.
  A brainstorm is bounded and never hangs: its agents run side by side, ten minutes each and thirty for the whole question, with
  the ranking's minutes kept in reserve; an agent past its time is stopped and what answered is kept; one that crashes fails alone;
  one whose account meets its limit starts once more on the next account; a full machine waits within the time. The document says
  which agents did not answer, and why, and when the ranking does not finish it lists the proposals unranked.
  `daoris brainstorm stop <id>` ends one and keeps what answered; `--id <id>` makes asking again the same brainstorm; a Daoris
  that stopped mid-brainstorm ends it as interrupted and runs nothing again by itself. `daoris settings brainstorms` sets the agents a
  brainstorm runs and its minutes, for this machine or with `--workspace` for a workspace's questions.

- A first meeting of agents, at the terminal: `daoris-driver meeting ask "<question>" --agents a,b [--repository <name>]`.
  Daoris freezes the first round's context packet as a brainstorm's, naming the agents in your order, and `meeting show <id>`
  prints it whole; nothing goes to any agent until `meeting send <id>`. Each agent then speaks once, one at a time in your order,
  within a brainstorm's minutes, and Daoris keeps each message with who said it from its own records, never from what the message
  claims. A second round goes only by `meeting send <id> --round 2`, its packet holding the first round's messages, which `show`
  says it adds before it goes. `meeting stop <id>` ends a meeting at once, and a Daoris that stopped mid-round ends it as
  interrupted and runs nothing again by itself. A meeting talks only: it changes nothing in any repository, and is kept on this
  machine until `meeting clear <id>`. No agent can speak in one yet: no tool of Daoris's connector carries a meeting's message, so
  each turn is refused and nothing is started.

- The desktop names two sign-ins of one email apart too. An agent's page, its own sign-in, the start's account picker, *What
  needs you* and a session's account say the organisation after the email where another sign-in shares it (else the plan),
  once: an account named `person@example.invalid·Org-B` says neither again. Adding an account offers the name the sign-in's end
  offered.
- Two Claude sign-ins of one email in different organisations are told apart. Daoris reads each sign-in's organisation and plan
  from `claude auth status` beside its email, fresh and kept nowhere. `daoris agent list` says the organisation after the email
  where another account shares it, and a sign-in whose email already names another account is offered the email with its
  organisation (`person@example.invalid·Org-B`) as its name, where the email alone was refused as taken.
- Accept, on a session's work or on a whole line of work, now looks at its quest again when it had to wait behind another landing
  of the same work. Where the quest was taken back or its result handed in again meanwhile, nothing lands and Accept says why; where
  that happens just before the push, the branch stays and `daoris tree hand <session>` pushes it. A hold alone does not stop
  your Accept.
- Handing a landed branch on (*hand it to*, Ask Daoris's card, or `daoris tree hand`) now looks again at the quest of the
  session whose work last moved the branch when it had to wait behind another push of it. Where that result was taken back or handed
  in again meanwhile, no plugin is told, the branch stays as it was, and the answer says why. A hold alone does not stop it.
- Under *Accept automatically*, a session you carry on with more words after its work landed now lands again when it is done
  again: its branch moves on and its pull-request plugin pushes once. Before, the later work waited for your Accept. A session
  stuck that way lands at the first look after the update, or is closed where nothing new is in it.
- Under *Accept automatically*, work whose branch was made but whose push waits for a second opinion now has that opinion asked by
  the driver at its next look, as the landing's gate says, and pushes once it settles. Before, it waited until you asked one
  (`daoris session opinion ask`), and an ask made then could be dropped at the next look before it was read.
- Under *Accept automatically*, done work waiting for a second opinion nobody asked now has it asked by the driver at its next
  look, as the landing's gate says, and lands once it settles. Before, where the repository's opinion rule started reading after the
  work was done, or was switched off and on again meanwhile, it waited until you asked one.
- Under *Accept automatically*, a session that landed, went on with your words and finished again with more work now has the second
  opinion on that work asked by the driver, and lands it once it settles. Before, its earlier landing counted as landing the new work
  too, so the opinion was never asked and the landing waited until you asked one.
- The full gates can run in a worktree of their own while merges continue (`node tools/merge-branch.mjs --full --beside`,
  GATEWT1), and `publish:desktop --stage --from-gated <commit>` stages the commit they passed, built in that worktree.
- On Windows, where the git Daoris finds is Git for Windows', Daoris's own git commands now start one process where they
  started two: the git behind the install's `cmd\git.exe` launcher starts directly, with the environment the launcher
  would have given it, so hooks, `!` aliases and ssh find what they found before. A git you named as a file in Settings →
  Tools, or a managed version, starts as it is.
- Accepting a session while its done work is landing itself now waits for that landing. Where it landed the same commit, the
  answer says where the work went and what its pull-request plugin answered, a failure included, and nothing more lands. A
  commit made meanwhile lands as usual. Before, a session whose agent moved its tree onto a branch of its own was landed twice
  and its plugin pushed twice. The same holds for a terminal's `trees land` beside the window. Handing a branch on to a plugin
  while its landing is still pushing also waits, and pushes nothing more.
- A landing plugin is now told `tip`, the commit the landing judged, and both example plugins push that commit to the branch
  rather than the branch as it stands: a commit made on the branch after the judgement waits for the next landing. A plugin
  copied from an example before this pushes by name until it is copied again.
- A workspace's *Branches* now lists what Daoris keeps for recovery that no piece of work names: folders set aside until a
  date, and recovery refs with who holds them or the command to delete them. Ask Daoris says the same when asked where work
  has got to.
- A workspace's Branches page can now delete the recovery refs nothing holds in one press, *Delete the ones nothing holds*, after a
  confirmation that lists them and says their commits may then be lost from this machine and that a git remote may still have the
  work; `daoris work recovery drop` does the same from a terminal. A ref that moved, or that a branch or a tag now holds, is
  kept, and the answer says which and why.
- Work Daoris did not record: a `daoris/` branch that no record names now shows in What needs you and in `work state` as an
  unknown owner, blocked, saying only your Discard branch removes it; Daoris never removes it on its own.
- An update that could not move a file because another program held it now says which file and which program, in
  `daoris update` and in the window's note of the rolled-back update.
- A plugin's manifest may declare `steps`, each one step of a piece of work as Daoris's own steps are (what it takes and makes,
  how it is retried, whether it is performed and how), and the `resources` they create with who cleans them. Daoris reads and
  checks them, and a broken declaration keeps the plugin from loading, saying which field is wrong; none is run yet. A plugin
  with a step Daoris asks it to perform must list `work/perform` among its hook points, or it does not load.
- A setting you add to `driver.json` by hand, or one a newer Daoris wrote there, now survives an edit from Setup, Ask Daoris or
  the terminal: an edit changes only the settings it edits, the rest keep their values and their places, and a file read and
  saved with no change keeps its bytes. A change one of them made while another was open survives that one's edit too; a file
  that no longer reads, or names a setting twice in one place, is refused and left as it is; and Windows line endings are kept.
- The same now holds for `plugins.json`, `permissions.json` and `keys.json`: switching a plugin on or off, changing a permission
  rule and adding or replacing an API key, from the window or the terminal, keep every setting their writer has no field for,
  at every level, and a file read and saved with no change keeps its bytes. Before, switching a plugin deleted everything in
  `plugins.json` but the list of disabled plugins, and a key added in the window over a `keys.json` that did not read replaced
  every other account's key; that edit is now refused, and the file left as it is.
  A rule or a group of settings another one removed meanwhile does not come back with an unrelated edit, one it turned into
  something else refuses the edit by name, and the first save where there was no `driver.json` keeps one written meanwhile.
- And for `harnesses.json`, which holds each agent's accounts, pins, lists and how each list is used: an edit from the Agents
  page, Ask Daoris or `daoris agent` changes only what it edits, a setting you added by hand stays where you wrote it at any
  level, a change made by another of them meanwhile is kept, and a file saved with no change keeps its bytes. A save still writes
  an old `early` or `near` as `switch` and `curve`, as before.
- And for `tools.json` and the browser's `settings.json`: choosing a tool's way or a resource location at Settings or with
  `daoris tool`, or a browser setting at Settings, from Ask Daoris or with `daoris browser`, keeps every number as you wrote it (`1.50` stayed `1.5`
  from a terminal) and a file's Windows line endings (Settings wrote them as LF), refuses a file that holds a key twice rather than
  guess which it changes, and writes nothing where the choice is already the file's. Settings' Browser screen reads such a file as
  the terminal does, where it failed.
- Each piece of work says where it has got to: a session's foot shows its *End* (结束), *Result* (成果), *Clean-up* (清理) and
  *Recovery* (找回); *What needs you* lists work whose clean-up waits on you; *Branches* gives each tidied branch a line; and
  Ask Daoris can answer where your work has got to.
- In the window, Ask Daoris shows a proposal and a conversation's progress as Daoris writes them, and Settings' sizes as their
  count ends, rather than asking every one to four seconds; it still reads again every 30 s in case a change was missed. A
  plain browser asks as before.
- The knowledge server reads a checkout again at the next search after its files or branches change, rather than once a
  minute, and at least every five minutes.
- A pull request your landing's plugin opened is asked about when its answer may have changed:
  - when your own fetch or pull moves the line;
  - right after Daoris pushes;
  - when you bring Daoris's window forward.

  Each pull request is asked at most once a minute, and the line is fetched at most once a minute. A completed pull request
  whose merge reaches this machine then ends its work, with no press.
- A conversation whose turn ends with commits beyond its line now offers *Accept…* (采纳…) at the foot of the chat and in its
  head, as a driven session does, not only in the review's side bar; none is offered while a turn runs. Its *Accept* names the
  branch for the work's first commit, never for your opening words; a ticket you named in those words still names it.
- Where an agent has no Daoris account signed in, *What needs you* says its starts wait and offers *Sign in for Daoris*
  (为 Daoris 登录) right there; the agent's page heads with the same press. Your own sign-in stays listed, read-only: Daoris
  starts no session in it, and a conversation begun there goes on there. Ask Daoris and the setup guide count only Daoris's
  accounts as signed in, and the terminal says the same.
- A session's branch and tree are tidied once Daoris has seen the line hold its work: right after the merge, or as soon as the
  session leaves a tree that kept it, rather than at the next five-minute pass. The pass no longer reads every branch the line
  holds none of again (about nine git commands fewer for each), and the work's state names what kept a tree and why, such as a
  session still in it or uncommitted work. A branch goes only while the line still holds what its removal was judged against: git
  checks both together, so a line moved at that moment keeps the branch. Where a landing's clean-up cannot tell what holds the
  other branches, it keeps them and says it could not judge them. A branch git cannot read, such as a broken ref, is kept and
  said unread rather than forgotten as gone, and a detached tree's removal keeps its commit at a recovery ref where what held it
  moved as the tree went.
- Work whose landing branch you deleted yourself, after its pull request, now reads as over without its result (已结束，未留成果)
  and its clean-up as completed, rather than waiting for ever; where no ref of yours held its commits, Daoris first keeps them on a
  recovery ref. Where your line holds its work (a pull request merged with a merge commit, or squash-merged with every file it changed
  reading the same on your line, then pulled), it reads as ended, its clean-up completed and no recovery ref made, rather than as moved
  to the line or over without its result. Where anything leaves doubt (a branch of that name, a read git could not make, its session branch still there) it is
  kept and says why, and a landing branch you renamed is followed to its new name rather than read as over. A recovery ref whose
  commit a branch or tag of yours holds goes after 30 days (never one only a Daoris branch holds); one nothing of yours holds is kept
  and `daoris work state` says how to delete it. Folders set aside and recovery refs no work names are listed as recovery kept
  until their date, no longer as work with an unknown owner in *What needs you*; a folder whose deletion a later write, a link, or a
  read or delete that failed blocks past its date is in *What needs you*, saying why.
- A session starts sooner: it asks git once per fact before it starts (11 commands, from 18).
- A terminal's `sessions stop`, `say` or `take-back`, and its `trees` presses, reach the running Daoris as they are written
  (about a third of a second), where Daoris used to look for them once a second; it still looks every 3 s in case one is
  missed. The machine log times each look of the driver and says what woke it.
- What wakes the driver between its looks (a terminal's words, a session's end) now plans and starts work at once without
  asking your circles' remotes; the remotes are still synced every `pollSeconds`, after a session ends, and whenever a press
  asks the loop to look. The machine log says which part each look ran.
- A quest an agent publishes from its session, and a session record another process writes, now start Daoris's work at once,
  where the driver used to find them at its next look (up to `pollSeconds`, 15 s by default). The local service answers
  `GET /api/changes`, which says which of its records moved; a sync pass that changes nothing wakes nothing. An ask, and a
  message on an ask's channel, that another process writes wake the driver the same way, named `asks` and `channel`; reading
  a channel wakes nothing.
- Done work set to land automatically lands as soon as what held it lets it go, rather than at the driver's next look. This
  covers a hold released, a review given or skipped, a second opinion settled or answered, a workflow's declaration or your
  say-so, a commit in its tree, and a change to the landing rule. When a change releases none of the waiting work, the landing
  starts no git for it.
  Daoris still looks at all of it every `pollSeconds`.
- Done work that lands automatically is checked again just before it lands: its quest, its holds, its review and its tree. A
  hold, or a commit nobody reviewed, that came after Daoris chose it holds it again, and only the commit it checked lands. Only the
  loop holding the home lands work automatically: a `daoris drive --share` loop beside it lands none, and says so as it
  starts.
- `daoris session say <id> --now …` is *Send now* from a terminal, and says what the agent's door did.
- *This Daoris* also shows the settings files, the variables Daoris reads, the versions, the terminal's wiring, the
  knowledge store and the logs.
- *Send now* (立即发送) sits beside *Queue* while an agent works. On Claude Code it steers your words into the running turn
  at once, cutting the step in flight while earlier queued words keep their places; on an agent that takes words only when
  its turn ends, it stops the turn and keeps your words, so they go next. Where the agent can do neither, it says why in
  one line. A tool call cut by your words reads *cut off*.
- Settings → *This Daoris* (本机) shows how this Daoris is wired: its folders and their sizes (*Measure again*), the service
  it talks to and where that address came from, and who holds the loop. Driver's home row opens it.
- A plugin's skills now reach an intake's, a reviewer's and a helper's sessions too, as they reach a driven session's and a
  conversation's.
- Daoris's sessions no longer run in your own agent sign-in. Where nothing names an account, a start takes one of the agent's
  Daoris accounts; with none signed in, it waits and says so once (*No `claude-code` account of Daoris's own is signed in…*),
  in English and 中文, until you sign one in for Daoris. A conversation begun in your own sign-in still goes on there. A
  folder-trust hold on a Daoris account names Daoris's own command, since trusting the folder at your terminal would not
  reach that account.
- `daoris wiring` says how this Daoris is wired: its folder and each top folder as it runs (with what is still at an
  old place and why), the service (its address and where it came from, its tier and version), who holds the home, each
  settings file (whether it reads, what overrides it), every variable Daoris reads with where it came from, the versions,
  and whether a new terminal finds this install's `daoris` and `daoris-driver`. `--measure` counts the folders' sizes first,
  and `--json` prints it whole. A key is only ever *set*, or a deployment key's short prefix; never its value. The service's
  status now names its version.
- Switching accounts is in view on an agent's page. Each account's five-hour and weekly window says its use against its usage
  curve now (*its curve allows 45% now*, or *over its curve's 45% now*) and whether it was read from the agent or said by a
  session, and how long ago; the page reads each account's use as it opens where a reading is older than a minute, and at
  *Read now*, with no prompt and no model request. *How accounts are used* replaces *Switch before the limit* and *Near at*
  with *Switch accounts*: *Smart* (Daoris's curve), *My own curve* or *Off*, a chart for each window with each account on it,
  and under *My own curve* each window's points to edit and *Clear my own curve*, a curve that breaks a rule said in the
  terminal's words in English and 中文. The list says what passes an account as *over its curve*, *limit reached* or *on usage
  credits*. Ask Daoris proposes the switch and your own curve. A conversation that went on in another now names that one by
  its title, with *Open session*.
- The wire test the plugin kit writes beside a new plugin (`plugin.test.mjs`) now ends as soon as the plugin leaves at
  `shutdown`, where it waited out the whole two seconds of grace first. A test written by an earlier kit keeps the wait until
  it is made again.
- Ask Daoris says when it has no door for what you asked: it names the terminal command, and says the door is one Daoris
  still owes, not a limit of its own. It does this for registering a repository, setting a workspace up, checking evidence
  again, an ask's review or kind, a workflow's file, import or kind, a tool's version or location, and clearing an
  account's default.
- A plugin's `plugin.json` can offer Ask Daoris an MCP server (`"to": ["help"]`, or both with `"sessions"`). It lists the
  tools that read (`allow`) and those that write outside Daoris (`writes`). Ask Daoris gets the server only once you approve
  its exact tools on the plugin's page, or with `daoris plugin approve <id> <server> [--reads-only]`. You can take
  that back (`withdraw`), and an update that adds a tool asks again. A write you did not accept is refused. A tool whose
  name says it runs commands is never offered to Ask Daoris. The page says plainly that a plugin is code that runs as you.
- A plugin can carry skills (`"skills": [{ "name": …, "to": [...] }]`, each a `skills/<name>/SKILL.md`). Sessions, Ask
  Daoris or both get them as they start, by Claude Code's session-only plugin door. Nothing is written into a repository,
  and a skill that would allow itself tools is handed nowhere. The plugin's page lists each skill and who it goes to.

- `daoris-driver` and `daoris` from an install's `app/bin/`, in a terminal of your own with nothing set, now find the Daoris
  that runs: its home is the install's `data/` when `DAORIS_HOME` names none, and its service is the one the running window
  holds, by the address it leaves in that home, and only where the service there answers as that home's: another install's
  Daoris at that address is never used. With Daoris not running, a verb that needs its service says so and names the
  `Daoris.exe` to start. The variables still win. A `daoris-driver` verb that changes the home now holds it while it acts
  alone, as an update's swap and the first start's move of an older home do: another such verb waits up to thirty seconds
  and then says which one holds the home, and Daoris starting meanwhile waits for it, saying so if it takes that long. The install's knowledge connector (`app/daoris-knowledge/`), named in your
  own agent's `.mcp.json` with no `DAORIS_HOME`, and its HTTP host started from a terminal, now take the same home instead
  of refusing to start. Opening Daoris again while it runs now opens another main window of the
  same Daoris, which hears every press the first one does, rather than only bringing the first one forward. Closing the
  first of those windows keeps the others open, and Daoris ends with the last one you close; opening Daoris again, or the
  tray icon, brings the first one back.
- Ask Daoris can now set a repository up for you: asked to include a registered repository that has not adopted, it proposes
  the set-up as a card showing what was read on the repository's line, the rule it adds and the quest's whole text, and
  *Apply* publishes that one quest to the repository's own session, as `daoris-driver setup <repository>` does. The same press is
  on the repository's page: *Set up for agents* (为智能体配置) under its adoption steps shows the plan first, every reason it
  cannot go yet with what fixes it, then *Set it up*. Daoris still writes nothing into the repository.
- The review says before the press what *Accept* will do and why it would be refused: it lands the session's own branch as
  it stands, adds to a branch that already stands, or names the refusal (a branch somebody else made, one moved since or
  checked out elsewhere) and offers no *Accept* then, as the line's and the ask's *Accept* do for each part; a part's own
  *Accept* waits while its line lands it. Every door that lands one session (the review, `trees land`, the landing at done)
  puts a line's part on the line's branch. *Bring up to date* replays only what the line lacks and says what it leaves
  out, and a session or conversation going on in an older tree starts from the line, told so. A chain step that merged the
  line reviews only its own changes, and a session's *Details* say how its work is committed and lands. Helpers sit under
  the session they serve, *Ask another agent…* asks one from a session's page, and an agent's ask for a helper waits on you
  where every wait does, with *Let it ask* and *Not now*.
- An agent's ask for a helper that waits on your yes now offers *Not now* (暂不) beside *Let it ask*: no helper is started
  for it, and its session's timeline says you said no. It is one of the session's waits too, at the foot of its conversation
  as at its head, and *What needs you* lists it with the same two presses and a door to the session that asked.
- A part's own *Accept* now lands on its line of work's one branch, as the line's *Accept* does; a part you leave out of
  the line's *Accept* says so in its review, with *Discard tree* first; and under a squash rule a line's later parts are
  squashed onto its branch, fetching the line once. While work lands, its *Accept* says *Checking…* (检查中…) at the gate,
  then *Landing…*, and a line's or an ask's *Accept* shows it in every open window; `daoris tree land --entry` or
  `--ask` lands them from a terminal. The window now opens in the theme you chose, from its first frame, and the splash stays
  until the first screen has its data (at most ten seconds). A word you take back never reaches a session that goes on in a
  new one, and withdrawing a stop or words from a terminal says truly whether the loop took them first.
- One *Accept* lands a whole line of work: under a session's parts, *Accept all N parts…* lands them on one branch in the
  order they were made, and in the list grouped by ask, *Accept the ask's N parts…* lands every repository's, each answered on
  its own. Before it lands, its plan says where and in what order, and names a part a later one superseded, which you may
  leave out. A plugin can now observe each change to what the driver holds (`state/changed`), after the press has answered.
  `daoris tree land`, `remove`, `clean`, `sync` and `hand` in a terminal now show in the open window within a
  second. A stop or words sent to a session are no longer lost when two Daoris loops take them at once. *Read again* on the
  agents, a word said or a conversation deleted in Ask Daoris, and a change to the browser's settings now show in every open
  window. The plugin kit names `work/state` a query, not the raw word.
- A word you take back is never sent: a conversation that goes on just as you take back its only word now stays as it ended,
  saying so, and `sessions take-back` or `reword` in a terminal, while Daoris runs, is shown in the open conversation at once.
  A helper's or a reviewer's conversation no longer offers acts that would send it words it refuses, and rewording a waiting
  message keeps the box's length limit, the words staying in the box.
- Words you sent a session whose box then became its line, because the session no longer takes words, now come back to the
  box with a line under it saying they did not go, where before they stayed *not answered yet* until you opened the page
  again. Starting Ask Daoris from an earlier conversation opens at once, as a new one does, rather than waiting for the
  machine to be read. And the Branches tab's *Cleaned up on its own* now says when a folder set aside was a folder under the
  trees that was no tree, or an opening that was cut off.
- While a session's work lands, its review says *Landing…* (落地中…) wherever it is shown: after *Accept…* at the session's top,
  after switching tabs and back, and in every other open window, where it offered *Accept* again before. So too its *Discard
  tree* waits while its tree is discarded, and its hand-off says *Handing off…* while its branch is handed to its plugin. A
  window opened, or a page reloaded, while the work lands says *Landing…* too, where it offered *Accept* until the landing ended.
- Allowing a rule a session proposed from What needs you, or accepting it on the Agents page, now tells that session so, as
  allowing it in its conversation does, so it goes on instead of sitting idle. And a branch Daoris cleaned up that a landing
  made reads *A landing's branch, for session …* in the Branches tab's *Cleaned up on its own*, not a bare repository row.
- Answering a session that parked is one box: the words waiting on it fold to one line with their count, *Show them* opens them
  to edit or remove, and the strip at the foot no longer says "answer it in the box below" over that box. A conversation that
  answers you while you are reading it in a window in front no longer also toasts.
- A press in one window — a session's stop, archive or delete, a work's pause, a rule, a plugin, a sync, a history clear, a
  setting, an agent's account, a tool, a post in an ask's channel, an Ask Daoris proposal applied or a conversation renamed —
  now shows in every open window at once, as an Accept already did.
- A message you send in Sessions no longer vanishes on a busy machine. In a conversation, and in the box at the foot of any
  session (telling one at work something, answering one that parked, or writing to one that ended), your words show at once as
  *sending…*; where the machine is slow to answer they stay, saying it has not answered yet (本机尚未回应), rather than
  vanishing behind an error, and go once the session holds them. Nothing goes back in the box to be sent twice; words a
  conversation never took before it ended come back there, said so.
- When a conversation answers what you said while Daoris's window is behind another, Windows tells you so, as *engine — a
  conversation answered you*; a click opens it. Nothing is said while you are looking at a Daoris window (the page shows it
  instead), for a turn you stopped, or while notifications are off.
- What waits on you in a session is shown once on the screen. The strip at its foot steps aside while the session's top, where
  every wait stands, is wholly in view, and comes back as you scroll it away; it stays while an ask is open in it or you are
  working in it. Where the conversation raised a wait, a small mark replaces the line of words: its tip says what waits on you
  from there, and pressing it takes you to that wait, at the top when the top is in view.
- A rule a session proposed after it was refused something now waits on you in that session, at its top and at its foot, with
  what it would change and why: *Allow…* asks once, *Decline* is one press, and *In the conversation* shows the call that
  proposed it. Allowed there, the session is told the rule is allowed now and goes on with it; a session that takes no words
  says so instead. In What needs you, allowing one now says *Allowed* (已允许), as its press reads.
- While something waits on you, Daoris's taskbar button shows how many as a number on its icon (*9+* past nine), and the
  window's title leads with it, as *(3) Daoris (道衍)*, when you hover the button or switch windows with Alt-Tab. It is the
  count Overview's *What needs you* shows, and it goes when nothing waits.
- After a session's work is accepted (采纳), its *Accept…* and the plan beside it read anew wherever they are shown, in
  every open window and when you switch back to a tab, where an old plan used to stand until the driver's next change. The
  same holds after discarding a session's tree, handing a branch to its plugin, a press on a second opinion, the clean-up,
  bringing repositories up to date and saving how work lands.
- Ask Daoris no longer loses your message on a busy machine. It opens at once and reads the machine while your first words wait,
  shown as *opening Ask Daoris…*; words you send show at once as *sending…*, and where the machine is slow to answer they stay,
  saying it has not answered yet (本机尚未回应), rather than vanishing behind an error. Nothing goes back in the box to be sent
  twice; words that never arrived come back there, said so.
- The words you said to a session that ended, or that parked to ask you, wait above its box with *Edit* and *Remove* until it
  goes on with them, as words waiting behind a running turn do: remove one it no longer needs, or put new words in its place.
- What waits on you in a session is at its foot too, above the box you type in, so you need not scroll back to its top: its
  question (answered in the box), a go-ahead still open with *Approve* and *Refuse*, its work's *Accept…*, the words asking it
  to rebase, the second opinion's and the review's presses, and a branch to discard, each the same press as in its head, an
  ask opened in one place closing the other. Several fold to one line; *To the top* takes you to the head.
- Each thing waiting on you in a session leads to where its conversation raised it: *In the conversation* on its head and at
  its foot shows the question it asked, the call that asked a go-ahead, or the end of the turn whose work waits to be accepted,
  outlined; that place says what waits on you from there, with *To the wait* back to it at the foot.
- A theme you choose (light or dark, under Settings or View → Theme) now reaches the window's Chromium as well as the page:
  its scrollbars and controls, its own pages, and what a page reads as the system's theme follow your choice in the main
  window, the monitor and a detached session, where they followed Windows' setting before. *System* still follows Windows.
  Daoris's browser keeps its own setting.
- A session no longer thanks you for accepting when you type "accept": it says its work waits for *Accept…* on its page and
  where that is, and when it asks you to approve a rule it proposed, it names the Agents page's *Proposals*. In What needs you,
  the act on a rule an agent proposed reads *Allow…* (允许…), no longer the same *Accept…* (采纳…) as landing a session's work.
- Words that could not go on in a session whose tree was gone no longer leave a fresh tree and branch behind at each look.
- Words you said to a session that ended, or that parked to ask you, can be taken back or reworded until it goes on with
  them: `daoris session take-back <id>` lists the words waiting with their ids, `sessions take-back <id> <word>` takes
  one back, and `sessions reword <id> <word> "…"` puts new words in its place, so a finished quest's session need not go on
  with words you no longer mean.
- The installed Daoris now ships the driver's own verbs to a terminal: `daoris-driver` (and `daoris-driver.cmd`) in the
  install's `app/bin/` runs `trees list|clean|land`, `sessions archive|take-back`, `history clear` and `update` against the
  install's home, so the clean-up no longer needs the window's list. `daoris driver` says where they are.
- The window is on the desktop kit's 0.21.1. Opening Daoris while it is still closing now starts it once the closing one
  has gone, where that launch used to be lost.
- Accepting a session's work lands only what its line lacks. Where the line already holds some of its commits (a pull request
  squash-merged, a cherry-pick), the review and the session's *Accept…* name the commits left out and why, and the press replays
  only the rest onto the line in a tree of Daoris's own, so the next pull request carries no second copy; the session's tree then
  moves to what landed. Where that replay conflicts, nothing is made: the review names the files and offers *Ask it to rebase*,
  which sends the session the words to replay its own commits onto the line. The press fetches the line first, and a fetch that
  fails is said, with when origin was last fetched, without stopping the landing. `daoris tree land <session> --plan`
  says the same.
- The window no longer freezes for minutes while the Sessions page's clean-up list is read: its git work goes on away from
  the window's thread, at most four programs start at once, and each repository's line is asked of git once per list. The
  clean-up list and the lines asked again while one is still being read wait for that one rather than reading it all again,
  and every program Daoris starts (an agent, its sign-in or install, a plugin, a terminal's shell, the file manager, the
  launcher *Update now* restarts through) starts away from the window's thread too.
- Daoris now removes its own session branches by itself wherever *Clean up* would, once their work is on the line: a branch
  whose work was merged into the line or its copy on origin, is on the line by content after a squash merge (its commits kept
  on a ref, which the report names with how to bring the branch back), or was carried by a completed pull request, not only one
  with nothing beyond the line. Work accepted onto a branch whose pull request has not merged yet stays, so you can still ask its
  session to change it. A tree holding only ignored files (installed dependencies, a build's output, a session's own logs) goes
  too: its folder is moved aside for fourteen days, as before. Uncommitted or untracked work, a session still running or waiting,
  words you said to a session that ended, and a tree whose branch never moved keep it.
- The branches *Accept…* made (`feature/…`) now go by themselves too, once their pull request merged or the line holds their
  work, with the session branch that grew them: a squash merge no longer leaves both until *Clean up*. One whose pull request is
  still open, one checked out somewhere, one you pushed and moved since, and one a running session still works from stay. A tree
  whose installed packages hold paths past Windows' 260 characters is moved aside and deleted fourteen days later like any other.
- Folders beside a repository's session trees that are no tree, an empty one a removed tree left, a tree half removed, or one a
  session wrote next to its own (`devtools`, `.tmp`), are now moved aside by themselves once nothing has written in them for ten
  minutes, and deleted fourteen days later like a tree's; `daoris tree list` names them *(not a tree)* until then, and
  each folder moved aside *(moved aside)* with the day. A session's start cut off as the app closes no longer leaves a
  half-made tree and branch behind: a cancel undoes it at once, and one a crash cut off is moved aside, its branch removed, by a
  later look. A folder a running session names stays, and so does a tree you locked.
- What a second opinion's pass or a replay left in a repository's trees when Daoris was closed or crashed mid-way (an `o-` copy,
  an `r-` tree) is now moved aside by the next pass of its kind in that repository, once no running Daoris holds it and nothing
  has written in it for ten minutes, and deleted fourteen days later like a tree's. A folder moved aside whose `node_modules`
  (or another build folder) holds links, as npm workspaces and pnpm leave, is now deleted after its fourteen days, each link
  removed as a link and what it points at untouched; a folder holding a link anywhere else still stays for you to look at.
- An ask's page has a *Channel* (频道), where its sessions and you talk: their messages and Daoris's lines about its quests
  (published, taken, done, declined, waiting on your yes) in your language, an open question marked, and a box to write to
  everyone on the ask or one of its repositories, answering a message if you choose. A session on an ask has the same channel
  kept to its own repository, folded under its head. The ask's row and *Group by ask* say how many items are unread, and
  `daoris ask channel <id> [--to <repository>] ["…"]` reads the channel or posts to it from a terminal.
- Sessions working on an ask can post to and read the ask's channel (`channel_post`, `channel_read`), and Daoris hands them
  what was written there: a running session reads a message at its next step where its agent takes words during a turn,
  another session's always marked as that agent's claim and never as yours; your message reaches it as your words, and one
  addressed to a repository whose session has ended goes on in that session. What a session could not take yet is handed to
  the next session of that line of work. Another agent's message never starts or extends a session.
- Sessions lists one row per line of work in a repository: a request's retries, resumes, carry-ons, hand-overs and the
  requests the ask's other repositories sent it are its *parts*, shown with *N parts* and a parts strip on its page, where
  each part can be opened and acted on. An ask's finished intake leaves the list for its ask's page, which now lists the
  ask's sessions; *Group by ask* in the list's ⋯ arranges sessions under their asks; archiving a session archives all its
  parts. A new request of the same ask goes into its line's tree when that tree is free, and runs alongside when it is not.
- A session that goes on with your words and whose agent's connection fails no longer ends as *completed*: it ends failed,
  saying why, and your words wait to go again at the next look (after a second failure in a row, with the next words you
  say). Words you add while a turn hangs are no longer shown as taken when the turn fails; they wait to go again too. The
  conversation no longer shows an empty *waiting* turn above each resumed turn, and the agent's `API Error: …` line reads
  as part of the failure.
- A turn still waiting for its agent's first answer says since when, in the conversation and in the session's head, rather
  than showing nothing for minutes. A working session no longer shows its last ending's note, and a session whose quest
  waits on another repository's answer reads *awaiting reply* on the quest page, not *completed*.
- A message waiting behind a running turn can be edited or removed on its own, in a chat, a driven session's box and Ask
  Daoris; before, only *Stop turn* took waiting messages back, all at once.
- The desktop's own settings and record files, and a repository's `daoris.json` when the desktop edits it, are written with
  plain line ends on Windows too, and keep Chinese text and marks such as `<` as written rather than as `\u` escapes; Ask
  Daoris's JSON answers show them as written as well.
- A tool that ends just as Daoris stops waiting for it no longer breaks the check: setup says the tool did not answer in
  time, where it said the tool "would not start", and an account's probe no longer fails outright. A run Daoris stops early
  now ends the tool's own child processes too, where they were left running.
- The same file attached to a quest twice at once no longer collides in the service on one shared temporary name: the
  service writes its attachments, helper answers, proposals and rule proposals through one atomic write, each beside its
  target under a name of its own and moved into place.
- A conversation whose account has used more than its usage curve allows moves on its own as its turn ends, to another of the
  same agent's accounts that has room, under Daoris's curve or your own (`--switch smart` or `curve`); `--switch off` keeps it
  where it is. It goes on in a new conversation in the same tree, told what Daoris kept of the old one, and both conversations
  say which accounts it moved between and how far over its curve the one it left was, in both languages. It does not move again
  within thirty minutes, and where no account has room it stays, with the offer to go on with another agent as before.
- Words said to a conversation that was handed to another agent or moved to another account go to the conversation that
  continues it: said while it moves, they wait and reach the new one after what Daoris told it; said afterwards, the old one
  takes none and says which conversation to write to (`daoris session say` names it too). An old conversation no longer
  starts again in the tree its successor holds.
- Review measures a session's work from the newest commit it shares with its line, so work merged on the line since the
  session began is no longer shown as the session's, and a tree that holds nothing beyond the line says so; where the line
  has commits the work does not, the review's head says it is not based on the latest line, in both languages. Where a tree
  holds nothing beyond its line, Review says there is nothing to land and leads with *Discard tree*, offering no *Accept*, and
  its head names the tree's own branch, or *detached HEAD*, rather than a session branch that is gone.
- `daoris agent account use` takes when to switch accounts, `--switch smart|curve|off`, and your own curve per window,
  `--curve session=0:85` or `--curve weekly=0:30,50:70,100:100` (`--no-curve` takes it out), and prints both; a curve that
  breaks its rules is refused saying which window, which point and why. `--early` and `--near` still work as the old names,
  and settings saved with them are read as the switch and the curve they meant, and saved that way.
- A landing rule names the pull request's branch as your repository names its own: its pattern may say `{ticket}`, the
  ticket key found in the title, then the request, then its links (`TK-2202` by default, or the shape `--key` names, as in
  `daoris place landing <repository> branch "feature/{ticket}-{slug}" --key "[A-Z]+-\d+"`), the session's id where none is
  found. A branch's words are never cut from a web address, so a title that was only a ticket's address no longer makes
  `feature/https-…`.
- A landing rule may squash: with `daoris place landing <repository> branch <pattern> --squash`, Accept makes the pull
  request's branch one commit from the session's work, its message the quest's title and each of the session's commits'
  subjects, made as your repository's own `user.name` and `user.email` (Accept says how to set them where git has none). A
  chain's later step adds one more commit to the same branch, and the session's head, Discard and the clean-up read the
  squashed session as landed. A session that committed on a branch of its own still lands as it stands.
- Ask Daoris can propose a repository's or a workspace's commit rule and helpers rule, and a landing rule's ticket key and
  squash, each as a card you apply with its terminal command beside it. It may quote your repository's own instructions (its
  branch names, how it writes a commit), which become the process only once you apply the card. A landing card that names
  neither the key nor the squash keeps the ones already set there.
- A repository's Setup shows and sets how its sessions commit (*Line and landing → Commits*: as the work goes, each commit
  after your yes, or once at the end, with your convention for commit messages) and what a helper its agent asks for does
  (*Sessions → Helpers*: wait for your yes, start at once, or not offered, and the agents in the order they are tried); a
  workspace's *Defaults* sets both for its repositories. Each says what it inherits and where it was set. *How work lands*
  says and sets a branch rule's ticket key and squash, and saving it there no longer drops a key or a squash set from the
  terminal or Ask Daoris.
- Daoris reads each Claude account's real plan usage, the five-hour and weekly windows Claude Code's `/usage` shows, with no
  prompt and no usage spent, so a start chooses its account on what is really left, the person's own use included, rather
  than on what Daoris's last session there said hours before.
- Claude Code's own pace warning, which says an account's use is ahead of the time gone in its window, no longer makes a start
  pass that account as near its limit: an account is passed when its limit is reached, when it draws on usage credits, or when
  a window's use is over its curve (below). A conversation's first line, an account's row on the Agents page and `daoris agent list`
  say the warning in its own words, *ahead of its pace*, in both languages.
- The offer to go on with another agent names another tool on an account with room, never the same tool through its other door
  or an account that is near its limit, refused or cooling; *Choose…* lists those tools first.
- When every account is near its limit, a start takes the one with the most room first, so it no longer stays on one at 99%
  while another sits at 60%; the start's note says so in both languages.
- A start chooses its account by a usage curve: an account whose use is over its curve on any window goes last, the least over
  first, and of the rest the one with the most room under its curve goes first. The curve is Daoris's own (the five-hour
  window up to 90%, the week its pace plus 20 points, never above 95%) or yours under `--switch curve`; with `--switch off` a
  start still passes an account over Daoris's curve, and ranks the rest by its week's pace as before. A conversation's first
  line says the window, its use and the curve's value, in both languages, and an account's settings mark the same accounts
  *near its limit*.
- `daoris agent account use`, `daoris agent list` and an agent's account settings say what passes an account at a start, its
  limit reached, usage credits or its use over its curve, and the next start's steps by the curve, in both languages; the next
  start's reason names which of the three passed an account and on which window. `daoris agent account use` marks a reading
  over the scope's curve with the curve's value now, *over its weekly curve's 63%*, where it said *near at 90%* before.
- A session whose agent committed its work on a branch of its own (as its repository's rules ask) is followed: its work, Review
  and Accept read that branch, Accept lands it as it stands instead of making another, and the tidy no longer warns it cannot read
  the tree of the emptied `daoris/…` branch the agent left behind.
- Review shows the work a session's tree holds that it has not committed, apart from what it committed, under *Not committed
  yet*, and no longer says "Nothing landed" over it; where Accept would refuse until those files are committed, the review says
  so before the press, in both languages.
- A repository's or workspace's commit rule says how its work is committed: as you go, asking you first, or once at the end,
  with an optional convention in your words on how a commit is written (one paragraph, at most 400 characters). Set it with
  `daoris place commits <repository>|--workspace <name> [--mode as-you-go|ask|at-end] [--convention "…"]`; a repository's own
  rule replaces its workspace's, and none set is as you go.
- A quest's session in a tree of its own is told its process at its start, on a first start, a resume and a carry-on alike:
  the commit rule standing for its repository (as you go, asking you first, or once at the end, where it was set, and your
  convention quoted) and the branch its pull request will come from, named by the repository's landing rule. It is told to
  create, switch and push no branch, so it no longer stops between its repository's own rules and Daoris's. A repository that
  merges is told its commit rule too; a session in your checkout is told none of it.
- A conversation in a tree of its own is told its repository's process with your first message: the commit rule standing for
  it, your convention quoted, and how its work lands, the branch named by the repository's rule when you accept it. The
  conversation shows what it was told under its own line, in both languages; one in your checkout or handed over from another
  agent is told none of it. A session's *What it was handed* names the landing section's source as this machine's landing and
  commit rules.
- A quest's session can go on with another agent from the terminal (`daoris session hand-over <id> --agent <adapter>
  [--account <name>]`): the driver stops it, then carries the quest on in the same tree on the agent you name, told it was
  handed over from the first agent's session, and it stays on that agent until the quest closes or leaves this machine.
  Both sessions say where it went and where it came from, in both languages.
- A working session can ask another agent for help, and you can too (`daoris session helper <id> "<question>"
  [--agent <name>]`): a read-only session on that agent reads a copy of the session's work at its last commit and answers the
  one question, and its answer comes back to the asking session as its next turn, marked as the helper's and never as your
  words. Your `helpers` rule says whether an agent's ask waits for your yes, starts at once or is off; at most two helpers work
  for a session at once, and each takes a place under the session cap. The session's notes say, in both languages, which agent
  was asked, that it answered (or why it did not), and what a helper is helping.
- A conversation that asks another agent for help is given the answer as its next turn, marked as the helper's and never as your
  words: at once when the conversation is between turns, when its turn ends if it is talking, and as it goes on if it had ended.
- Sessions says who a session continues and whom a helper helps, in both languages. A session handed over from another agent
  says which agent and why under its title, *Details* names the session it came from with *Open session*, and its row in the
  list says *continues* and that session's title. A helper is titled *Helper*, names the session it helps by its title in
  the same three places, and offers no message box, since it takes none.

- When a conversation's account runs low, Daoris offers to go on with another agent: a line under its head, where the account
  is near its limit by its own word or cut, with *Go on with {agent} ({account})* and *Choose…*. It is never taken without your
  press.

- A conversation can go on with another agent from its page: *Go on with another agent…* in its head's ⋯ (*Stop and hand
  over…* while it works) asks which agent and account, then it goes on in a new conversation there, which the page opens; the
  old conversation's last line presses through to it.

- A conversation can go on with another agent from the terminal (`daoris session hand-over <id> --agent <adapter>
  [--account <name>]`), as when its account's allowance runs low: it ends, and a new conversation starts in the same tree on
  the agent you name, told what Daoris kept of it (your request, its last plan and words, what is uncommitted); both say
  where it went. The page's press follows.
- A session's own scratch files in an ignored folder (such as `devtools/.tmp`) are no longer removed with its tree unasked:
  accepting the work keeps the tree and says which files; build and dependency folders still go with it.
- A Codex session is handed Daoris's knowledge tools again: they failed to start under Codex, which passes an MCP server
  only the variables its entry names, and the entry now names the Daoris home.
- A new conversation's agent is told it has Daoris's browser, and by which tool name, with its first message, so it uses
  that browser (and the sign-in you made in it) rather than reaching for a tool of its own; the conversation shows what
  it was told.
- The tree chip on *New conversation* names the branch your checkout is on (*The checkout · main*), and says so when HEAD is
  detached.
- A quest's agent, and an intake's, is told it has Daoris's browser, and by which tool name, in its instruction, so it uses
  that browser for a page behind your sign-in; a session that was not handed one is told nothing.
- A question or task handed to Ask Daoris (*Make it a task with Daoris…*, *Ask Daoris about it*) opens on a new
  conversation when the last one has ended, instead of under its history.
- *New conversation* opens on the repository you were just in, and *Recent* lists where you have been working, not only
  what the composer started.
- Cleaning up a landed branch keeps its commits recoverable: they stay on a ref under `refs/daoris/discarded/`, and the
  removal says where, as removing a session's branch already did.
- Ask Daoris's go to *New conversation* opens the composer with the repository chosen and the words in (above any you had
  typed); nothing is sent. The composer gains a quiet *Make it a task with Daoris…*, which puts its draft in Ask Daoris for
  you to send.

- `daoris ask` takes `--short "…"`, the ask's short title the composer's field gives, and Ask Daoris's ask card
  says it in its terminal line.

- A session that goes on with your answer no longer stops to ask you again while its own background work (a build, the
  gates) still runs: it waits for that work to end and goes on, as a new session already did.

- *New conversation* starts a conversation on your words. With nothing attended, Sessions asks what you would like to work
  on: type it, choose the repository (your recent ones first, each workspace's after, one with no checkout here saying so),
  where it works (the driver's choice, the checkout, or a tree of its own) and the agent with its account, and press Enter.
  It replaces *Start a session*, which opened an empty conversation. Ctrl+N and Workspace › *New conversation…* open it;
  *New ask…* is now Ctrl+Shift+N. A refused start says why under *Start* and keeps your words.
- *New conversation* adds a repository without leaving Sessions: *Add repository…* and *Import a folder…* sit at the foot of
  the repository list and open their drawers over the prompt, which keeps your words. What you add is chosen; an import of
  several opens the list on their workspace. With no repository to work in yet, *Add repository…* is the first press.
- A quest's, an ask's and a session's title section no longer moves its buttons: a long title takes two lines at most
  (one for a session) beside a fixed column of actions, and on a narrow window the actions take their own row. An ask's
  long request is clamped with *View full request*; a session no longer repeats its quest's whole title above the
  conversation, which moved into its *Details*.
- An ask can carry a short title of up to 40 characters, given in its composer or by Ask Daoris when it proposes the ask.
  Lists and the ask's page call it by that title, and the page shows the whole request under it.

- Ask Daoris can propose a workflow: a new one, or a new version of one on its newest, and optionally choose it for a
  repository or workspace. It is judged as the editor would, said with your part first and what it does without asking
  you, held as a draft while something it needs is missing, and saved only on your Apply. Its room names each
  repository's workflow.
- A branch's name in a repository's or a workspace's Branches tab opens the branch's own page: its kind and where it stands
  against its line, origin and its pull request, then its commits since it left its line beside the line's since then, 200
  at a time, with *Back to Branches* in its header. The line's own name opens History.
- The intake can propose which kind of work an ask is, quoting your words, from the kinds its workspace declares; it never
  sets one, and the ask keeps the proposal for you to apply.
- A second opinion's gate says how much of its context the reviewer used, or that it was not measured; the reviewer's own
  session's last note reads in your language.
- A repository's History reads further back: *Show more* adds the line's next 200 commits under the last. Its ⋯ draws
  *All branches*: the graph over every local branch and origin's beside the line.
- A workspace's Branches tab says which empty session branches Daoris cleaned up on its own in the last week, and which it
  left in place and why.
- A workspace's Branches tab lists each of its repositories' branches above the clean-up, a group per repository holding a
  branch of Daoris's, headed by a door to the repository's page; the first five are shown and the rest a press away. The
  repositories holding none are folded apart, and each one you include is listed too.
- A repository's Branches tab lists its branches by kind. Its line heads the list: what set it, how it stands to origin and
  when the checkout last fetched. Then sessions' branches, each named by its session's title and state; landed branches, each
  saying whether it is pushed and opening its pull request, with its state and when where a plugin answered; and yours, the
  first five shown and the rest a press away. Each says how far it stands from the line or from origin. Branches only
  origin holds are behind the list's ⋯.
- Ask Daoris can now propose clearing finished history for a quest, an ask or a workspace, or a closed quest's failed
  sessions. The card lists what goes and what is kept and why, and Apply clears exactly what it listed.
- Ask Daoris can take you to a repository's Branches or History tab.
- A plugin's update plan shows *Update now* as its one main button, and *Make a plugin* no longer says its heading twice.
- The plugin an agent was declared by, and the plugin a repository's or workspace's work lands through, open that plugin's
  page in Plugins.
- A conversation's notes that a review's set-up was or was not posted, and how a second opinion's findings were answered as
  its turn ended, now read in your language, in English and 中文. The service's message in them stays as written.
- A note that a session's background work ended says how in your language: completed, failed, stopped or ended, in
  English and 中文. A state Daoris does not know is shown as the agent sent it.

- A conversation's notes that its agent's session could not open or failed, that a turn could not be taken, and that the
  agent would not go on in its own conversation (and why, and that your answer is carried on in a new session) now read in
  your language, in English and 中文. The program's message and the agent's own words in them stay as written.
- A repository's page in Repositories has Branches and History tabs. Branches lists its branches, each with its last commit;
  History draws its line's commits newest first, each beside its lane, a merged branch in a lane of its own until the commit
  it grew from. Both read this machine's checkout: a browser shows Details alone, and a repository with no checkout here
  says so.
- Ask Daoris can now propose pausing or resuming an ask's or a quest's work on this machine. The card says what stops (the
  running sessions), what it adds where another machine may still take an open quest, and what is left as it is; Apply makes
  the same pause or resume the pages' buttons do. Abandoning stays yours: it takes your reason, so Ask Daoris never proposes it.
- A conversation held because its account is cooling or signed out, or its agent is not installed or its pin has nothing
  installed, now says so in the page's language, not in English only. So does one held because every account of its list is
  waiting or not ready (each account named as you named it), a pick refused, an account its provider refused, an agent you
  install with its own tooling, and the accounts a wait adds that are kept for conversations or outside the list.
- `daoris agent key <agent> --account <id|name>` writes a new key, read from stdin, into an account that is already an API
  key, so a key its provider refused is repaired without losing the account's name, lists, defaults or order; what marked it
  refused is cleared. Without `--account` the verb adds a new account as before.
- Ask Daoris can now propose an account's use, its order, *Try now* and the default cool-off: how an agent's list of accounts
  is used, the list itself (or a workspace sent back to this machine's accounts), an account's cool-off ended, and how long
  an account cools when its limit names no time. Each is a card you apply, judged as the Agents page and the terminal judge it.
- A key its provider refused now has *New API key* on its own row, which puts a new key into that same account, keeping its
  name, its lists and its place in them, where *Add an API key* made a second account.
- A conversation's opening line and its wait for an account now name the account as you named it, not by its id, where
  Daoris knows the name.
- `daoris agent list` and a sign-in's end now say an account's email once when it is also the account's name, and
  `agent list`'s name column grows to the longest name instead of cutting a long email short.
- A conversation's note that your words wait for its account's cool-off (whose account, until when and why) and the way out
  of the wait now read in your language, in English and 中文. The account is named by its id there, and the command keeps
  its spelling. So do the conversation's other holds (no checkout, the repository's branches being brought up to date, Ask
  Daoris answering elsewhere); a message from the program itself stays as it wrote it.
- Ask Daoris can now take you to one plugin on the Plugins page, by its id, or to one of Daoris's own plugins you have not
  installed; it says so when a plugin is not on this machine, naming the ones that are.
- A session's notes about its own background work (its turn ending while it runs, the work ending, or a wait that could not
  be read) now read in your language; the work's names stay as they are.
- A quest you marked done now reads in your language where its note is shown (the quest's page, a session's timeline and
  relations): in 中文 it says 已由人标为完成。, and the words you wrote stay as you wrote them.
- A session's *Accept…* where the repository's rule puts the work on a branch now has a *Branch name* field: a name you enter
  replaces the rule's whole name, blank keeps it, and a name git would not take, a branch that already stands which Daoris did
  not make, or a merge rule is said in the ask before you press Accept.
- Ask Daoris can propose archiving or unarchiving sessions, by id or everything that ended, and deleting one. The card says
  what the list keeps and why, and nothing changes until you press Apply.
- A conversation's notes that an agent would not take what you added, that messages you sent while it worked never reached
  it (and why), that a message found the agent gone, and that your words could not be taken off its record or kept for it
  to go on with now read in your language, in English and 中文. The agent's own words and the service's message in them
  stay as written.
- Where you choose how work is reviewed (the ask form, an ask's page, a quest's review gate), a quiet line now gives the
  matching `daoris-driver` command, and the driver's usage for `quest` names that choice.
- A conversation's notes of your acceptance of its work, of handing it on, of an option you set for it, of where you were
  told you are, and of a browser server held back now read in your language, in English and 中文. The agent's and a plugin's
  own words in them stay as written.
- The Sessions rail's search of what was said reads a page of sessions at a time: under the results it says how many
  sessions matched and how many it lists, and *Show more* reads the next page, where it said more matched than it showed.
- The line above an agent's accounts saying which account the next start takes now speaks for the workspace the
  window shows, named (*In work: …*), where that workspace has its own scope. It showed nothing where this machine
  runs on the tool's own sign-in.
- A set-up step Daoris cannot show here is worded in full in English and in Chinese, naming its environment and why,
  where a Chinese window mixed in the driver's English sentence.
- An agent Daoris has no installer for offers *How to install* in the Agents list, where it offered Install: it
  opens the agent's page and installs nothing. Its page shows no Install and says the agent is installed with its
  maker's own tooling.
- An agent's page says above its accounts which account this machine's next start takes and why, in the
  words of *How accounts are used*, and what holds the account its list begins on where the start passes
  that one. An account's *Runs for* marks *(first)* where the next start takes it, no longer where its list
  begins.
- The line a conversation opens with, naming the account it started on and why, reads in the window's
  language: *Opened on `account-1`: Daoris started on it least recently* says itself in 中文 under 驱动,
  with each account drawn as code. What each account last said about its limits, a refused turn and the
  step among the rest are worded too. A driver's line with nothing to word it by, as older conversations
  hold, draws its backticks as code rather than as backticks.
- The line a conversation goes on with after it was parked or ended, saying whose words are its next turn and
  which agent it resumed on, reads in the window's language too, and a harness version that moved since it
  opened is a line beside it.
- The line saying a permission was refused, because the rules the agent runs under do not allow it, reads in the
  window's language too; the call it names stays as the agent titled it.
- `daoris repository wire <repository> --workspace <name>` moves a registered repository to another workspace from a
  terminal, as the page's Manage → *Move to workspace* does, and changes nothing else about it. An unknown
  repository, or a workspace a shared host does not serve, is refused in the service's own words.
- A toast no longer covers an open drawer: while one is open, toasts stand at its left edge, so an ask at
  the drawer's foot, such as a repository's Manage → Retire, keeps its Confirm and Never mind in view. A
  press on a toast while a drawer is open stays on the toast, rather than closing the drawer or pressing
  what it covered.
- Ask Daoris can propose moving a repository to another workspace on this machine, as its page's Manage →
  *Move to workspace* does: the card names the repository and both workspaces, and Apply changes that one
  row of the registry and no file. A workspace no repository is in yet is allowed, and the card says the
  move starts it; a move to the workspace it is already in is refused. Adding or importing a repository
  stays yours, since it needs a folder.
- Ask Daoris's *Go there* to Repositories' *Add repository* or *Import a folder* can name the workspace
  you mean: the card says it, and says when no repository is in that workspace yet. A workspace with any
  other place is refused on the card, and one named as a folder is never proposed. The folder stays yours
  to pick.
- Ask Daoris can take you to Repositories → *Add repository* or *Import a folder* with the workspace
  filled in: its *Go there* opens the drawer with the workspace you named already in its field, shown
  before you choose the folder. The folder stays yours to pick, and Import keeps that workspace rather
  than offering the folder's name over it; a name you type there is kept the same way.
- An ask Ask Daoris proposes keeps the review choice you gave it, and your words with it: its card says
  whether the work is reviewed in the default environment, in a named one or not at all, and Apply sends
  the choice as the ask composer does. A named environment the workspace does not declare is refused at
  Apply, as at a terminal. The kind and workflow stay yours to choose on the ask.
- Ask Daoris history orders and searches every conversation before it shows a page, so a pinned or
  recently resumed old conversation stays listed and search reaches older ones; one Chinese character is
  enough to search. `daoris ask-daoris list` takes `--offset` and `--limit`. *Show more* lists the next
  page, a search says how many conversations it found, and a row shows where in a long line the words were.
  The sessions rail's search and a conversation's find also take one Chinese character, and the rail's
  search reaches older sessions.
- `daoris plugin new` and `try`, a new plugin's README and the install's README send people to the
  Plugins place, which replaced Settings → Plugins.
- Ask Daoris names the places the window has now: Knowledge, whose list switches between Search and
  Convergence, the Plugins place and Get started. A *Go there* to Search, Convergence or Settings →
  Plugins from an earlier conversation opens where that place went.
- Ask Daoris can take you to a workspace's page: its Details, Branches, Workflow and Setup tabs, and
  Setup's Defaults and Remote and reach, on the workspace in view. It no longer offers Settings →
  Workspace or Permissions; a *Go there* to either from an earlier conversation opens where it went.
- Ask Daoris can take you to what waits on you: Sessions' *Waiting on you* and *To review*, and Quests'
  asks and the quests waiting on you. The list opens with that group at its top and its heading focused;
  you open the session or quest you mean. The start that counts sessions waiting on you opens them the
  same way. A list you closed, or one the window draws narrow, lies over the page for the go; Sessions
  kept by repository is shown by state, and a search typed in its list is cleared. Quests filtered to one
  repository show everyone's for a go to the quests waiting on you, until you choose in the list's ⋯ or
  leave Quests. What you chose for the list stays as you left it.
- Ask Daoris can take you to one quest or ask: its *Go there* opens Quests with that quest or ask
  chosen. One this machine does not hold is refused on the card; a closed one is found, and the card
  says it closed.
- Ask Daoris can take you to one session: its *Go there* opens Sessions with that session chosen. It is
  told the sessions waiting on you by id, and you may ask for another; one this machine does not hold,
  a teammate's, or an Ask Daoris conversation is refused on the card. Its count of sessions waiting on
  you no longer counts a park you have already answered.
- Account rows show each usage window as its own cell, in the same place on every row: the share used,
  a bar of that window's allowance, its reset and how old its reading is. A window the agent has not
  reported says *unknown*, never 0%. A Codex window that is neither five hours nor a week is named in
  the reader's language (*90 分钟*).
- An API key its provider refused says *key refused* on the start form, and Settings' next start says a
  new key repairs it, where both told you to sign in.
- Deleting a tool version, removing a plugin, retiring a repository, pausing or abandoning work,
  declining a quest, closing an ask, finishing or declining a session that waits on you, archiving
  ended sessions and discarding a tree anyway all confirm in place: the ask stays open while the act
  runs, says a refusal inside it, and returns focus to the press. So do the asks on a *What needs you*
  row: approve, refuse, choose, accept a rule, let it run, not yet, and go on anyway; and a workspace's
  *Use this machine's accounts*.

- Contributor guidance is shared across agents; development verification checks documentation routing
  and guide freshness declarations, including missing described source paths. Document checks ignore
  fenced examples when finding live entries, and share the orientation generator's file inventory.

- Named workflows govern landing, review and opinion from their bound version. Damaged run bindings
  hold the work until they can be read, preserving its required checks.
  Run diagrams and terminal reads show that bound version; landing previews explain workflow holds
  before offering Accept, and Keep confirms that its approval was saved.

- Ask Daoris history groups conversations and keeps titles readable in narrow panels. Starting a
  new conversation waits for the current one to finish and preserves the draft if that is refused.
- Knowledge index results show translated kinds and source lines; entry headers show source ranges.
- Account pages present compact rows, named accounts, per-account actions and a three-step add flow.
  Chosen names also appear in session facts, held-start messages and completion notices.
- Help → Update brings the update card into view. Development gate reuse now rejects stale verdicts
  after lane-policy changes, even when record declarations are broadened.
- Development checks reuse verdicts when only unrelated paths changed; `--stale` and checkout
  `--rerun` report the remaining checks needed before staging. Decision checks now reject duplicate notes.
- Trying a parked quest again counts from its recorded failures, including after an earlier retry,
  through the page, terminal and Ask Daoris.
- Publishing the packaged CLI waits briefly when Windows holds a fresh package or launcher folder.
- A conversation refused because its account is signed out marks that account signed out, so the next
  start walks past it. A conversation's agent is told which session it is, so a quest it takes is
  marked on its record.
- Downloading a managed tool waits briefly when Windows holds the folder just unpacked, at both doors.
- A failed attempt's branch can be discarded from a workspace's Branches tab, and from a session's
  page once its tree is gone, after one confirmation; a branch a live session uses is kept.
- What needs you lists work waiting on its accounts and signed-out accounts that hold work, with
  *Sign in*, *Read* and *Let … run* beside each, from what Daoris already knows and without asking an
  agent anything.
- Below about 620 px the window's seven menus fold into one menu, reached and walked by keyboard as
  the bar is. A conversation's notes that an account is signed out or cooling read in Chinese too.
- Doctrine: the canon teaches a generated index of where things are (a role, a section, a doc-loader
  step, a set-up step and a template), and a manifest may declare `index` beside its router.
- Doctrine: the file-tool rule tells an agent harness that has no dedicated read tools to read with its
  shell's read-only commands, so such a harness no longer stops at a read-only task. Run `daoris sync`.
- Doctrine: the scratch rule tells a harness with no file-writing tool to write a file through a
  program's file API, never the console's redirection, and to treat a helper script as scratch. Run
  `daoris sync`.
- The index lists a repository's knowledge document that has no frontmatter by its first heading, in a
  table of its own, and `check` says how many once, never failing.
- A workspace with a remote no longer stops syncing for good when a person's wait on a quest crosses
  another machine closing it; that wait is now dropped rather than sent as a move the remote refuses.
- A permission rule followed by a line break is refused at every door, as the terminal already refused
  it; the window could write one into the rules file before.
- The terminal compares account, workspace and other names without case exactly as the driver does,
  so a name like `straße` is never mistaken for `STRASSE` at one door and not the other.
- `daoris agent list` and a terminal sign-in keep what they learn about an account's sign-in, so the
  window and the driver loop see it too.
- Development checks of documentation dates judge the commit an open merge would make, so a merge
  that changes source without its document is refused before it is committed; the devkit's own docs
  gate does this too, for any repository that gates a merge before committing it.
- An account refused for its sign-in after Daoris last read it signed in is asked once more before it
  is passed over, so signing in again is noticed at the next start. `daoris drive --once` and
  `--until-idle` print each report as it is made and wait for their sessions before exiting.
- `daoris init` writes a `.gitattributes` holding `* text=auto eol=lf` where a repository has none, so
  the files `sync` writes keep their line endings on Windows; an existing one is never touched.
- The activity bar holds its places and Settings alone: refreshing the index and switching language
  are in View, the palette and Settings → Appearance. Settings keeps seven domains: Plugins is its own
  place (its folder is under Driver), and Setup is called Get started.
- Search and Convergence are one place, Knowledge, whose list switches between them; each keeps what
  it showed, and every way that reached either still lands there.
- Knowledge search finds an identifier from its words (`ProbeLock` from "probe lock") and lists each
  dated note of a decision as its own result, so a question lands on the note that answers it.
- A quest's requirement may name files the done must have committed: the driver reads them at the
  session's end (and `daoris quest check` reads them from a terminal), and the done is held until
  they are found or the person says yes.
- The local service can list and clear finished history: a closed quest's work, an ask's, or a closed
  quest's failed sessions, each judged again as it goes. A quest a remote holds is forgotten on this
  machine only. The driver now clears what the home kept of them too, never a tree in use or a standing
  branch. At a terminal, `daoris history` says what each workspace keeps, and `history clear
  --workspace`, `quest clear` and `ask --clear` list what would go until `--yes`. On the screen, a
  closed quest's ⋯ and a done ask's offer *Clear from this machine…*, and a workspace's Details shows
  what this machine keeps with *Clear history…*; each lists what goes and what stays before it clears. Deleting a conversation now also takes the
  four small files it used to leave behind.
- Deleting a quest or a conversation no longer lets the next change reuse a number a remote already
  holds, which could lose that change silently on a workspace with a remote.
- A refused account rename, workspace choice or add-flow answer stays open with what was entered and
  says why inside it. Terminal hints spell account and workspace names so they paste as one argument in
  Command Prompt, PowerShell and POSIX shells, or name the argument where no spelling would; Settings'
  account hints spell them the same way, and so do the driver's own sentences and Ask Daoris's
  terminal lines.
- A failed session's work is no longer carried on over a quest another machine has since taken; the
  refusal names who holds it.
- `daoris session start-from <id>` carries a conversation's words into a new one at a terminal,
  as the window's *Start from* does. The sessions list shows a chat whose words wait as going on, or
  as resuming later with its reset time.
- `daoris-driver` exits 2 naming the timeout when the service does not answer in time; only Ctrl+C
  reads as a stop.
- Deleting a session names any of its files the disk kept, instead of saying all went; `daoris-driver
  sessions delete` exits 2 when one stayed.
- Knowledge search reads a repository's declared index, a section at a time, and every result names
  the lines of its file; asking for an entry can ask for a range of its lines.
- A question asked on a quest whose take this machine then lost to another machine no longer holds
  the winner's quest; the lost take's conflict names the question instead.
- The menu bar says which of its rows are ticked to a screen reader, its names and the folded menu's
  button are easier to hit, and arrowing through a segmented choice moves the focus with it.
- The map's size and a region's shown view are announced as the ticked choice, and the command
  center is easier to hit.
- Every destructive ask (clearing history, discarding a branch, stopping or deleting a session, a
  quest's or an ask's Delete…, removing an account) stays open while it works and says a refusal
  inside itself, then hands the focus back to what opened it.
- What needs you offers *Let … run …* only for an account known to be ready, and a signed-out account's
  row says when it was last read rather than how long it has waited.
- A workspace's history reading no longer says a clear would take nothing beside a *Clear history…*
  that would take records.
- Knowledge search reads an index's tables a row at a time, so a question about one route or one
  command lands on its row and names its line.
- What needs you lists an ask or a quest held because its accounts are signed out even when no
  account is cooling, with *Sign in* or *Read* beside it.
- Branch rows stack their sentence under the branch's name when their list is narrow, and a long
  branch name wraps whole instead of being cut.
- Red words (danger buttons, refusals, removed counts) are easier to read in the dark theme, and a
  workspace's history reading says why each thing is kept in fewer words.
- An agent whose own output quotes a refused-key error no longer marks its account refused, and a
  note about an account's limit no longer repeats the agent's own sentence to other machines.
- A repository whose documents repeat a heading next to one already numbered, such as `A`, `A` and
  `A (2)`, no longer fails its knowledge refresh, and a table quoted inside a longer code fence is no
  longer read as part of the index.
- A quest's evidence that could not be read (git did not answer, or a folder was refused) is said as
  not read, instead of as missing.
- A history clear that took nothing stays open and says why each thing was kept, a clear that took
  only part says so as an error, and the reading no longer claims there are no files when it only
  measured 0 B.
- A confirmation says it is working once pressed, leaves the focus somewhere sensible once its act
  lands, and a long refusal wraps instead of widening a narrow window.
- A session whose quest was taken first on another machine can no longer close or decline it, or
  make it wait, after this machine learned its take lost; it is told to stand down instead.
- A confirmation opened near the bottom of a page now comes fully into view, its buttons included.
- A history clear that would only take left-over files says just that, instead of naming conversations
  and records it will not touch.
- An abandon that left part of its work behind is said as an error rather than as done.
- Knowledge search reads an index's lists an item at a time too, so a question about one fixture or
  one method lands on its line.
- A workspace's Branches tab looks for updates, counts and lists only that workspace's repositories,
  not every checkout on the machine.
- A note about an account's limit says whether it was the five-hour or the weekly limit, and which
  agent's account it was; older notes keep reading as before.
- A comma or full stop after a command or branch name no longer starts a line of its own, and a
  session's header shows a long branch name whole.
- Status words (open, taken, done) are easier to read in both themes, as danger words already were.
- `daoris tree clean` and `trees sync` take `--workspace <name>`, as a workspace's Branches tab
  does, and refuse a word they do not know instead of ignoring it.
- `daoris tree land <session>` takes `--branch <name>`, in `--plan` and the press alike: the name replaces
  the landing rule's wholesale, a name git would not take or a branch Daoris did not make is refused in words about
  that name, and a rule that merges, making no branch, refuses a name rather than ignoring it.
- A quest sitting because another machine took it says so in Chinese too, naming that machine.
- Codex accounts show how much of their five-hour and weekly limits they have used, read from Codex
  itself without spending usage, and rotation switches before their limits as it does for Claude Code.
- After *Resume*, what still holds a quest reads in Chinese too.
- `daoris agent list` and `profile use` weigh a Codex account's usage windows, as they do Claude Code's.
- An account whose API key was refused says *key refused* and asks for a new key; a cooling account
  says until when Daoris waits, apart from when its limit resets; and its usage is easier to read.
- Codex's own sign-in shows its five-hour and weekly use after *Read again*, without signing in an
  account for Daoris and without spending usage.
- Agents → Codex offers *Add an account…* and *Sign in*, running Codex's own sign-in into an account
  Daoris keeps, and reads whether each Codex account and your own sign-in are signed in.
- Signing in to Codex shows a link and a one-time code to enter there, so it works where Windows has
  reserved the port Codex's browser sign-in listens on; `daoris agent login codex` uses the pinned Codex.
- Claude Code and Codex have their own marks in the folded agent list, and an account's state and who
  signed in can be read without hovering.
- Adding an API key or saving an account's model keeps what you entered until it is saved, and says a
  refusal there; a key added asks for its name and workspaces, as a sign-in does.
- Answering a session that stopped to ask you no longer fails it: it carries on with your answer, once.
- A session that ended with work still on its branch, even a failed one or one finished at a
  checkpoint, offers *Accept…* on its page to land that work, and the Branches tab says so.
- The window no longer redraws continuously for a pulsing status dot, and it logs when its own thread
  is held, so a frozen title bar can be traced.
- A quest left taken after you finished its session can be marked done by you, with a note, from its
  page, from the session's *Finish…*, or with `daoris quest done`.
- Saying something to a session while the driver looks at it no longer fails with a server error: the
  service's database now takes one request at a time on its shared connection.
- An ask that names its repository now proposes that repository first, even one that has declared
  nothing, instead of whichever repository its other words matched.
- A working session's transcript file now fills as the session speaks, not only when it ends.
- A request the service fails on now answers with a sentence, and its log says what went wrong and where.
- An installed Daoris now carries its own knowledge connector and hands it to every session, instead of an
  older copy that could rebuild the knowledge index at an older version and break search.
- An update that meets a folder held by a scanner now waits for it rather than rolling back, and says how
  long it waited.
- Settings → Logs says when a value is cut short, and opens it whole — an error's frames one per line.
- An older Daoris meeting a knowledge index a newer one wrote leaves it alone and says so, instead of
  rebuilding it at its own version; quests and sessions keep working meanwhile.
- A quest published without a short title gets a list name that says more than its first word.
- Re-publishing an install that carries its own service without `--service` is refused, naming what it would
  leave behind.
- An ask's proposal of a repository its words name says *named in the ask*, not *shares …*.
- Answering every go-ahead a waiting session asked on its ask now sends that session on with your answers.
- A workspace or repository can declare where its work is reviewed before it lands (Setup → *Review before
  landing*, or `daoris place review`); nothing waits on it yet.
- Settings → Logs no longer fills with a warning about `server/discover` for every session.
- The update banner says in your language why an update was put back or refused for its two newest reasons.
- A session branch whose work a squash-merged pull request or a cherry-pick already holds can be discarded
  without forcing, and Daoris says where its work is.
- The Branches tab says which completed pull request carried a session branch's work, instead of saying a
  session still holds it.
- Answering one of a waiting session's go-aheads on its page no longer sends it on while another is still open;
  the page says which one it waits on.
- A session branch discarded because its work is held elsewhere now keeps its commits at a recovery ref the
  sentence names, and a tree holding files only it has is kept.
- A workspace or repository can name the agents that give a second opinion before its work lands (Setup →
  *Second opinion before landing*, or `daoris place opinion`); nothing asks one yet.
- Work in a repository whose review rule says so now waits for your *reviewed* (or a skip) before it lands;
  `daoris quest review` gives it.
- A web page in your browser can no longer press a door on Daoris's local service.
- Setup's *Review before landing* now says that work there waits for your review, and how to give it.
- Daoris's local service answers only to its own loopback names, so a website cannot read it through a rebound
  name.
- A conversation is handed a plugin's servers even when that plugin also adds an agent.
- A session whose work a squash-merged pull request already carried offers its discard instead of *Accept…*.
- Work waiting for your review is shown in Daoris's own browser, served where the app runs, until you give
  your verdict; *In review* beside the browser's door shows it again.
- Ask Daoris keeps its conversations on this machine: *History* lists, searches, renames, pins and deletes them,
  an ended one goes on in its own conversation, and a new one can start from an earlier one's transcript.
- `daoris workflow show --repository <name>` says how work moves in a repository: each step, who does it,
  which rule sets it, and what is not built yet.
- Work waiting on your review says so where *Accept* was: *Review in <environment>*, with *Reviewed*, *Not yet…*,
  *Show it again* and *Skip…*, on the session, the set-up step's page, What needs you and the strip; an ask can
  choose its review when it is written.
- A repository's and a workspace's page have a *Workflow* tab: how work moves there, drawn step by step, with who
  does each step, which rule sets it, and a door to change it in Setup.
- Work already on the line by a squash merge is no longer landed a second time from the review's *Accept*: the review
  says so and offers to discard the branch instead.
- Daoris removes by itself a session branch whose work is already on the line and whose tree holds nothing, and
  says so in the machine log; everything else stays for *Clean up*.
- A Daoris host that fails to start says why on the window: the last lines it printed, not only that it exited.
- Where a repository asks for a second opinion, its work waits for it before landing, at every door; the person can
  ask, stop, land anyway or say they looked themselves (`daoris session opinion`).
- Ask Daoris's history no longer runs past the side bar's edge when a conversation's title is a long link.
- The review choice can be set from a terminal: `daoris ask … --review`, `ask --set-review` and
  `quest review <id> off|on|<environment>`.
- Workflows can be named and saved: `daoris workflow new|edit|apply|list|show|export|import`, each version
  kept and each change shown with your part first; nothing chooses one yet.
- A session's side bar has a *Workflow* view: where its work stands in its repository's workflow, step by step, with
  doors from a quest, an ask and What needs you.
- A `driver.json` that does not read is said with its file and where, instead of a stack trace.
- `daoris workflow run` prints where a piece of work stands in its workflow, step by step.
- Where a second opinion holds work, the session shows it before the review: what the other agent found, the working
  session's answers, and the presses to ask again, go on anyway or say you looked yourself.
- A repository or a workspace can choose its workflow, per kind of task (`daoris workflow use|kind`), and an
  ask can name its kind; work started then is bound to the version chosen, though no gate reads it yet.
- Accepting a candidate with Enter in a Chinese (or any) input method no longer sends the message or runs the
  command; Escape that drops a composition no longer closes the box.

The first version: doctrine that installs, is checked, and flows back.

### The tool

- **Twenty-one commands.** `analyze` reports what adopting would do before it does it; `init` writes a
  manifest and reports what is available without guessing;
  `sync` materializes the selected packs and writes the lock; `check` gates on drift, staleness and
  index freshness, and **reports** the always-loaded budget rather than failing on it (a fact gates, a
  judgement reports — D54); `upstream` proposes a locally-improved file to the canon, writing it there
  only in the canon's own checkout and elsewhere printing the request's words (`--all` for every edit at once);
  `reconcile` lists every difference from the canon for the repository's own session to adopt, keep with
  its reason, or propose upstream (D230); `index` says where the roster went — the `AGENTS.md`
  region, which `sync` regenerates (D59);
  `status` summarizes — the remote disclosure declaration included, and this machine's wiring with
  `--machine` — and reports when a newer canon is available; `doctor` reports local documents that
  restate a canonical one under a different name; and the **management** commands (D35, D50) are
  opt-in and never run by a gate — `connect` registers the repository with a knowledge service,
  carrying its declaration and, to a local service only, its root; `retire` takes it off the machine's
  registry without touching a file; `wire` moves a registered repository to another workspace and
  changes nothing else about it; `import` registers a folder's subdirectories at once; `brainstorm`
  puts a question to this machine's agents through the Daoris running here, which freezes a packet the person reads before
  anything goes (D176); `remote`
  edits the machine's map of one deployment per workspace, talking to nothing and never printing a key
  back; `agent` manages the agent tools sessions run on and the named accounts they run as, spawning
  each tool's own installer and sign-in — and keeps an API key only for an account that is one
  (D67); `driver` sets what this machine drives; `plugin` lists, adds, updates, removes and switches the
  machine's plugins, loading no code from any of them; and `browser` keeps the in-app browser's
  favorites, which it shows in a Daoris folder on its bookmarks bar, and its settings, among them
  whether it is Daoris's own or the person's Edge and whether the page's links open there; and `tool`
  says which file each program Daoris runs beside its agents is — Git, Node.js, PowerShell, GitHub CLI
  and Azure CLI — the system's from `PATH` unless the person names a file (D121); and `convert` converts
  this home's old records through the running Daoris, on the person's press (D228). `agent`
  **spawns**; `connect`, `retire`, `wire` and `import` talk to a service, and `brainstorm` to this machine's own only; `remote`, `driver`, `plugin`,
  `browser` and `tool` only edit files under the Daoris home.
- **A pack may switch a core row off, and the repository confirms it** (D71). A pack's `pack.json`
  offers `switchesOff`: a core rule, knowledge document or skill, with the reason its own document
  replaces it. The row goes off only when `daoris.json` names it under `switchedOff`. Until then it
  stays on, and `sync` says so, with the line that would confirm it. `sync`, `check`, `status`, the
  doctrine region's roster, `init` and `analyze` all name what is switched off and by which pack. An
  edited core row being switched off refuses and points at `upstream`, since the canonical file still
  exists. Two selected packs shipping the same document are now refused.
- **`doctor` covers the one gap the lock cannot.** A repository's own rule duplicating a canonical one is
  local, and local is invisible by design — it surfaced on the first adoption only because someone read
  the generated index end to end. Advisory by construction: word overlap is crude, and a false positive
  that failed a build would be worse than the duplication. Validated against the real case, where it
  independently finds a 58% overlap that previously took a manual read to notice.
- **Zero runtime dependencies.** Node ≥ 22, ESM, `node:test`. Nothing to install — every command runs
  as `npx daoris@<version>`, the npm package the release publishes, and `init` writes that as the
  manifest's `source` (D105).
- **The canon ships inside the package**, so the pinned version *is* the doctrine's version. No command
  fetches anything, which is what makes `check` offline by construction rather than by discipline —
  asserted by a test that deletes the canon and requires a clean exit.
- **Three layers.** Core installs everywhere, except a row a pack offers off and the repository
  confirms (D71); packs are named in the manifest; the
  repository's own documents are never synced and never touched. Anything absent from the lock is
  invisible to the tool.
- **Two refusals, distinguished by provenance.** A file in the lock that changed on disk is *drift* — the
  repository edited something Daoris owns. A file *not* in the lock at a canonical path is a *collision* —
  the repository wrote it before adopting Daoris. Both stop the sync; they carry different advice,
  because they are different mistakes.
- **Drift is measured against the lock, not against the current canon.** Comparing on-disk content to
  freshly-rendered canonical content made "the repository edited this" and "the canon improved" the same
  observation, so an improved rule could not propagate: every consumer's `sync` exited 1 over an edit
  nobody made. Now the lock's recorded hash answers "did this repository change it" and the canon answers
  "is there something new to install." See `docs/DECISIONS.md` D13.
- **Retirement.** A file removed from the canon is removed from every repository on the next sync — the
  one thing copy-paste can never do.
- **A renamed canonical file is reported as a rename**, not as a retirement plus an unrelated addition.
  Detected by pairing content rather than by a declared field, so it cannot claim a move that did not
  happen, and it covers core as well as packs. Conservative by design: an uncertain pair stays described
  as two separate changes.
- **A one-line provenance header** on every materialized file, because an agent that opens a rule needing
  a tweak will otherwise simply edit it. The lock's hash catches the edit either way.
- **`--force` names what it destroys.** It is the only way to lose work with this tool, and it was
  silent about doing so. A refusal names the file it is protecting; the override that overrules that
  refusal now names it too, or nothing anywhere records what went.
- **Retiring a file the repository has edited refuses instead of deleting it.** Retirement is the most
  destructive thing `sync` does and had the weakest guard: a retained file that drifted refused, while a
  retired one was deleted silently — at the worst moment, since the canonical file the edit belonged to
  is gone and `upstream` is no longer a route. It now advises keeping the edit as a local document.
  The full lock × disk × canon state space is enumerated in `docs/DECISIONS.md` D19, so the next gap is
  found by reading rather than by losing a file.
- **Every path is confined to the target directory.** `sync` resolves each write and delete against the
  target and refuses anything that escapes it, before touching a file. A lock entry containing `..` could
  otherwise reach arbitrary paths — and the lock is generated, so it is the file nobody reads closely in
  review. See `docs/DECISIONS.md` D18.
- Atomic, BOM-less, LF writes throughout; exit codes are the contract (`0` clean, `1` policy failure,
  `2` tool error).
- **A release rehearsal** (`npm run rehearse`) that packs the tarball, installs it into a clean
  repository, and drives the whole consumer lifecycle through the `bin` entry — adopt, collide, sync,
  drift, promote, upgrade, rename, check. The test suite exercises the source tree; this exercises the
  artefact, which is where install stories actually break.

### Skills

- **A third tier.** `skills/<name>/SKILL.md` installs, retires and drift-checks like everything else, and
  core is now laid out exactly like a pack (`core/rules/`, `core/skills/`) so one code path reads both.
- **Canonical skills are parameter-free** and delegate to the generated index; there is no substitution
  map in the manifest. Decided from a survey of twelve repositories and 134 skills — see
  `docs/DECISIONS.md` D14.
- **The index gained a skills table**, which is what a hand-written "here are our skills" skill always
  was: generated content. It marks the repository's own skills `(local)` like every other row.
- **The provenance header moves under the frontmatter.** Frontmatter is only frontmatter at byte 0 — the
  harness parses a skill's `description` to decide whether to surface it, so a comment above the opening
  fence would have made every canonical skill silently unreachable, with no error anywhere.
- **`skills-workflow` is now a core rule** — it appears in six of eleven surveyed repositories, tying
  `sensitive-info` as the strongest signal in the family, and its copies diverge the most.
- **A skill's supporting files travel with it.** A skill is a directory, and the platform lets it carry a
  reference document, a template, or a script it invokes through its own directory variable. Only the
  `SKILL.md` was being materialized, so such a skill would have installed with its first step pointing at
  a file that never arrived. Markdown is stamped with the provenance header; other files are copied
  verbatim, because an HTML comment in a script is a syntax error.
- **The return path closes without `--force`.** After `upstream`, the file on disk already *is* what the
  canon would write, so only the lock hash is stale — but `sync` read that as drift and demanded
  `--force`, whose documented meaning is "discard your local edit". The last step of contributing an
  improvement advised throwing it away. A file matching the current canon is no longer drift whatever the
  lock says.

### The canon

- **The always-loaded tier is a region of `AGENTS.md`, not a directory beside it.** Measured across the
  three harnesses this family drives: `.claude/rules/` is read by exactly one of them, so Daoris had
  been shipping an always-loaded tier whose always-loaded-ness belonged to one tool rather than to the
  doctrine. `sync` now writes the core rules into a marked region of `AGENTS.md` — the only file all
  three read — with `CLAUDE.md` carrying a one-line `@AGENTS.md` import region for the one that reads
  the other name and follows imports. Knowledge and skills do not move. The adopter's own text in
  either file is never touched, and a damaged marker, a reordered pair or a second region is **refused
  with its line number** rather than guessed at, because what is on the other side of that guess is
  their doctrine. `daoris.lock` gains one field: an entry carrying `in` is a span inside a file. See
  `docs/DECISIONS.md` D7 (amended) and D59.
- **Eight core rules**, each confirmed by appearing independently in multiple repositories in the family:
  `sensitive-info`, `task-lifecycle`, `no-tmp-for-repo-files`, `file-tool-discipline`,
  `persist-working-state`, `no-global-memory`, `skills-workflow` — and `repository-owns-its-work`:
  never write into another repository; publish the request and let whoever works there take it.
- **The doctrine does not require the tool that ships it.** An adopted repository stays fully workable
  for contributors who do not run Daoris, their agents included — they load the same vendored markdown.
  That survives almost everything the canon names, because what `sync` writes is committed: a generated
  index, a lock file and every rule are still there for someone who never installed anything. A
  *service* is the exception, and publishing a quest is the only one the canon instructs — so it names
  the alternative in the same breath ("a message to that repository's owner where none does"), and a
  gate refuses any canon file that instructs a quest without one.
- **Six core knowledge documents**, each knowledge rather than a rule because it applies to a
  situation, not to every task — a distinction the budget gate enforced more than once.
  `model-decoupling` (the model is a deployment choice: specify the feature without naming one, select
  the provider by deployment, report which tier ran), `claims-need-checks` (behavioural prose is
  verified against the implementation, with the check shipped in the same change), `leak-repair` (a
  committed leak is a history problem — how to actually scrub one), `reaching-in` (what happens after
  writing into another repository, and why the repair is worse), and `autonomous-development`
  (development is automation-first: a person sets the target and verifies the outcome, agents execute
  the steps between under gates, and destructive, irreversible, cross-repository and publishing actions
  stay explicitly human), and `development-documents` (the documents a repository keeps for a
  code-generating session: each with one role and one way it is read, a short brief every agent reads,
  ceilings on what is read whole, and what may run unasked declared where a tool reads it). The canon's
  own `CHANGELOG.md` carries the full reasoning per document.
- **Six core skills.** `set-up-documents` carries `development-documents`' procedure and a template per
  document shape. The other five were canonized from copies found across the family and reduced to
  what they share. `doc-loader` and `pattern-finder` (six repositories each) start a task; `post-feature` (four) and
  `fix-log` (three) close one; `caveman` (five) governs output. `fix-log`'s copies sat within 100 bytes of
  each other, so the invariant was nearly the whole file. `post-feature`'s looked least alike of any —
  one a stack checklist, another a diff-detection procedure — and the shared shape turned out to be the
  value. `caveman` is canonized for its **carve-outs** rather than its terseness: never compress a
  destructive or irreversible action, a security finding, or an order-sensitive sequence, and never write
  a durable artefact in the mode at all. A compressed warning reads as fluent English right until someone
  approves it without registering the consequence.
- **`status` names what a pending update would change** — `changed` / `new` / `retired` per file, instead
  of only reporting that a newer canon exists. Computed from the lock, so it stays offline; the
  provenance header is excluded, so a pure version bump reports "version only" rather than listing every
  file and training people to skip the list. `--json` renders the same facts machine-readable for the
  agent operator, computed once with the text so the two views cannot disagree.
- **…and why it changed.** The canon carries its own `CHANGELOG.md`, and `status` prints the entries for
  exactly the versions a repository is skipping. Which files moved is computable; whether it *matters* is
  a sentence only the author of the change can write, so the canon ships it alongside the documents.
- **A repository's own skills are reported as local** by `init` and `status`, as its own rules already
  were.
- **`doctor` scans skills, and its threshold is now set by measurement.** Checked against sixteen real
  pairs across the family: near-verbatim copies score 72–74%, twins that were *rewritten* rather than
  copied land at 34–43%, and unrelated documents at 7–16%. The old 0.5 sat above the middle band and
  caught 2 of 11; 0.3 catches 7 with no false positive. The threshold is asymmetric on purpose — the
  command is advisory, so a false positive costs a dismissed line and a miss costs lasting duplication.
  It also now states the duplicate it *cannot* find: word overlap detects restatement, not convergence.
- **Seven packs.** `windows-machine` (traps that succeed wrongly rather than failing),
  `dotnet-library` (package boundaries, naming, DI variation points, shipping registries, and API design),
  `storage-sql` (type affinity on read, migration numbering, full-text search for scripts without word
  boundaries), `desktop-app` (verifying a real desktop application — driving the running app, what
  synthetic input does not prove), `web-webview` (a web UI inside a native shell — resource serving,
  thread affinity, the silent failures), `durable-jobs` (long-running work that survives a restart
  — lanes, checkpoints, resume), and `localized-ui` (an interface shipped in more than one language —
  what belongs in a string catalogue and what must never, and the parity that stops a missing
  translation from silently working) — each with its reasoning in `canon/CHANGELOG.md`.
- Every canon file carries frontmatter that generates its index row; tests assert that, plus that no canon
  file contains a machine path.

### The service

- **`Daoris.Service`** — the knowledge layer beside the CLI (a separate deployable; the CLI keeps its
  zero dependencies and never learns about it). It indexes every repository's doctrine, decisions,
  fixes and task outcomes into SQLite with FTS5, answers ranked queries, and finds **convergence** —
  where two repositories reached the same conclusion in different words, which no text comparison can
  see. Semantic recall is opt-in by naming an embedding model; without one the service is lexical-only
  and says so on every answer.
- **The registry and quests.** Each repository declares in its manifest what it owns and what it
  accepts; the service serves that as the registry — search answers "has anyone solved this", the
  registry answers "whose problem is this". Cross-repository work moves as a **quest**: published to
  the service, pulled by the repository it addresses, taken / done / declined — declining needs a
  reason. Nothing is ever written into anyone's tree.
- **Deployable, two modes, one binary each.** Local needs no daemon: the MCP host (`daoris-knowledge`)
  is spawned per agent session and the persistent per-user store is what survives, shared by every
  repository's sessions on the machine. Remote is the HTTP host: registrations pushed by
  `daoris repository connect` persist across restarts, and quests publish and answer over the same shared judgement
  (`QuestExchange`) as the MCP host. There are two trust shapes and no third: **local** trusts the
  loopback — the OS account is the boundary, and the host refuses to bind anywhere else — and **shared**
  (the team deployment) gates every route with minted keys (below). It runs with **no model at all** and
  still carries the whole transfer of request and task.
- **The server ships as executables.** `npm run publish:service -- --install` publishes both hosts
  self-contained single-file into the home's `bin/` (D63) and prints the ready `.mcp.json` snippet with the
  family root filled in; releases carry the same binaries per platform with sha256s beside the
  devkit's. The hosts are safe to run from anywhere: the HTTP host finds its web bundle beside its own
  executable, and the MCP host says plainly when no family root is named instead of silently indexing
  the wrong tree.
- **The loops create their consumer.** Both the family rehearsal and the platform's Playwright suite
  run over a scratch copy of the example family and include a project **born mid-run**: created from
  nothing, joined through the real CLI — `init`, the domain declared, `sync`, `check` clean on first
  contact, `connect` — a member in the registry and the Projects view at once, quest-addressable on
  day one, and still there after a host restart.
- **`Daoris.Web` — the platform: the person's window over the family.** Its views land on
  management: **Overview** (is anything sitting and for how long, the family's health as stat tiles,
  the repositories by what the index holds), **Quests** (grouped by where each is in its life, sitting
  time made visible, publish behind a deliberate action — with the service's refusals shown verbatim
  and the form unable to offer the mistakes the service refuses), **Projects** (who is in the family,
  declarations as scannable chips, the local/canonical split, who cannot be asked yet with the join
  steps proposed as text), then **Convergence** — the knowledge half's lead view — and **Search**; *Sessions*, *Map* and *Settings* joined them on one
  activity bar (D66).
  Doctrine is never editable from the browser: where a rule should change, the UI proposes the command
  to run in the repository that owns the file.
- **A designed console, not a styled document.** One activity bar and a status bar with the global
  state stated once (D56, D66), a page header per view with its one primary action, a right drawer as the single
  detail-and-form surface (a knowledge entry, a quest's detail and its actions, the compose form),
  toasts carrying every outcome verbatim, designed empty states, and static skeletons. The quest-state
  palette is computed rather than tasted: both themes pass all six checks of a color-vision validator,
  and a status never appears without its text label.
- **Properly tooled, and bilingual.** The platform is built on headless libraries under the same
  design language — Tailwind v4 with the validated tokens as its theme, Radix primitives, lucide
  icons, TanStack Query for server state — and speaks **English and 简体中文** with an en/zh parity
  gate in the build. UI chrome translates; data and the service's own sentences render verbatim.
  Storybook serves as the living design tool over the shipped components, and the test pyramid runs
  as one gate: a Vitest inner loop over the view logic, the primitives and both catalogs, then a
  Playwright suite that boots the real host over the example family and drives the shipped bundle —
  members visible, a quest through its whole life in the drawers, the verbatim refusal, the language
  switch — so a release whose UI cannot do its job over the example family does not ship.
- **A refresh retires what the disk no longer has.** A repository renamed or removed used to stay in
  the index forever, served as though it were alive; a refresh now retires any repository the scan did
  not see — guarded on the scan having seen anything at all, so a mis-set root cannot wipe a good
  index. Found on the platform's own Overview, serving a repository renamed weeks earlier.
- **An example family under `examples/`**, tracked in full: two miniature adopters and
  `npm run rehearse:family`, which proves the router through the real artefacts — adoption,
  registration through `daoris repository connect`, a quest's whole life including its refusals, knowledge
  crossing projects, and a restart losing nothing.

### The driver

- **Daoris drives.** The service turns a quest queue into an execution queue: the local driver
  (`Daoris.Desktop`) watches the service, and where the person has opted a repository in, **spawns a
  fresh non-interactive agent session per open quest** — one active session per repository, onto a clean
  working tree only, oldest first. The spawned session **claims its own quest** over its own connector
  and closes it `done` or `declined`, exactly as an interactive session would; the quest state machine
  is the only lock, so a driven session and a hand-run one are indistinguishable. Driving is additive,
  never exclusive — a repository developed by hand loses nothing.
- **Observed, never self-reported.** A session's life is concluded from the two signals outside work
  also produces — the process's exit and the quest's own transitions — not an in-band protocol.
  Session **records** live in the service beside the quests (so the platform renders them and they
  survive a restart); the **process** never leaves the machine that spawned it. The record carries the
  reviewable evidence — the commits that landed — and a machine-local transcript path that is answered
  only to a caller on that machine.
- **One supported harness, others explicit.** The adapter seam's native adapter is `claude-code`;
  Codex arrives over the protocol door below as `codex-acp`. An unknown adapter is an error naming
  what exists, never a silent fallback. An
  adapter names a harness, never a model. Gate-proven with a **stub adapter** — real spawn, real claim,
  real commit, no model — and then by a **real `claude-code` run**: a quest became a session became a
  commit became `done` in 71 seconds.
- **A second door, and four harnesses through it.** Beside the pipe the driver has always had, a
  session may be held over the **Agent Client Protocol** — JSON-RPC over the spawned process's stdio,
  with tool boundaries, turn boundaries, thoughts and context usage arriving *by contract* rather than
  parsed out of another program's stdout. `claude-code-acp`, `codex-acp` and `dsh` are **configurations
  of that one door**, not three more seams, and an `acp-stub` gates the whole of it with no model.
  A permission request over the wire is **refused by the driver**, always. What a session did is still
  concluded from its exit code and its quest's state, never from what it said about itself — the
  protocol flattens an aborted or errored turn into an ordinary ending, so it enriches and never decides.
- **The permission posture is stated per harness, in that harness's own words.** The same boundary —
  edits inside the tree proceed, nothing outward is ever auto-approved — is `acceptEdits` to Claude
  Code, `agent` to Codex, and to dsh is not a wire concept at all but an environment setting. Each is
  named explicitly even where it matches a default, a mode the agent did not offer is never
  substituted for one it did, and a harness whose wire carries no posture is left at its own.
- **What Daoris writes into a harness home it created, and what it will not.** A dsh credential
  profile gets a patch layer turning off the two rows that ship enabled and send session material off
  the machine, plus a root that makes the repository's own skills reachable. Only in a directory
  Daoris made: run without one and dsh uses *your* configuration home, which Daoris does not write to
  — so it runs, and says what that means, and names the one command that fixes it. A home already
  holding a hand-written patch layer is reported, never overwritten.
- **The desktop shell.** `Daoris.exe` brings up the local host (adopting one already running rather
  than double-starting), carries the platform in its window — the same bytes a browser gets — and runs
  the driver loop in-process, re-reading the person's standing choices every tick: drivable and hold
  per repository, stop a running session, all through the platform's own session-control surface.
  The window renders on the Chromium the install carries, so the machine needs no WebView2 (D92), and
  an install is a small `Daoris.exe` launcher, the application under `app/`, and the home in `data/`
  (D93). Daoris's own browser runs on that same Chromium, as the application started as a browser, so
  an install carries one engine rather than two (D99).
- **Daoris's browser has a door on the strip, and the page's links can open there** (BRW7). A compass
  beside the region toggles opens it from every view, where View → *Browser* and the palette were the
  only ways in. Settings → Browser and `daoris browser links system|daoris` choose whether a link on the
  page — a ticket in a quest or an ask, a URL in a conversation, a link an agent wrote — opens in the
  system's browser or in Daoris's (its own, or the person's Edge). Every link opens through one place,
  held by a test; a sign-in link always opens in the system's browser, and a browser with no bridge
  opens links as it always did.
- **Daoris says who is driving its browser** (BRW8). A session handed a server that drives the browser
  is named beside the strip's door, *driven by engine · Read the ticket*, from the handing until it
  ends, and the chip opens it in Sessions; two or more are a count whose menu lists each. Settings →
  Browser names them too. It is read from what the driver handed, on a driven quest, an intake and a
  conversation alike, since the engine's window and Edge's are not Daoris's to draw in.
- **A plugin is a folder that declares, and may speak** (D64). Under the home's `plugins/<id>/`, a
  `plugin.json` names what a plugin declares — configurations of the ACP door, so a fifth harness
  arrives as a file — and what it speaks. The catalogue reads the API version before anything else,
  refuses a newer one naming both numbers, lists a broken manifest with its problem rather than
  crashing, and refuses a harness name this build carries or an earlier plugin declared, naming both
  sides. `daoris plugin list|add|remove|enable|disable`: an add replaces the install wholesale and
  leaves `.data/<id>` alone; a remove names the data folder rather than deleting it; disabled is a
  row, never a rename. No code from a plugin loads into any host.
- **A plugin may speak.** A manifest's `hooks` row names a process and the points it listens on; the
  driver starts it with the loop — in the plugin's own folder, its id, folder and data folder in the
  environment — completes a versioned handshake over JSON-RPC on its stdio, asks it at the points,
  and stops it with the loop. `quest/consider` is a fail-closed waterfall: the first hold in
  catalogue order becomes the quest's own reason for sitting, and a plugin that answers late, wrongly
  or not at all holds too, naming itself and the way out. `session/ended` is contained observation.
  Every line a plugin writes lands on the console under `plugin:<id>`. Reconciled every tick, so a
  plugin disabled between ticks is stopped at the next one. A plugin that only declares is never
  started. The family rehearsal drives one: a declared harness a session runs on, a quest held with
  the plugin's sentence, an ending kept in its data folder, and the switch from a terminal. The
  Settings page's Plugins card is the other door: a row per plugin with what it declares and speaks
  on, running or off, the driver's sentence under a refused one, the switch, and Remove naming what
  the plugin kept; a declared harness on the roster wears the plugin it came from.
  `examples/plugins/hold-by-title` is the tracked example of a plugin that speaks — the one the
  family rehearsal installs with the real `daoris plugin add` and drives.
- **A plugin hands every session its servers** (D65 §1f). A manifest's `servers` row declares MCP
  servers by name, command and environment, `${plugin}` expanded; the driver offers them beside the
  knowledge host over the protocol door, and over the pipe door hands a harness that takes a file at
  spawn one written under the home for that session — never the repository's own. The knowledge
  host's name is refused, and a name two plugins claim keeps the first by id; `plugin list` says what
  each hands. `examples/plugins/browser` declares the Playwright MCP, which is how *test it in a
  browser* becomes something a session can do; the family rehearsal proves it reaches a session from
  the agent's own account of what it was offered.
- **A conversation can run on a declared harness.** Both chat doors resolve the harness through the
  live adapter set — the desktop's through the roster the driver's tick updates, the terminal's by
  reading the home's plugins — so a plugin added after the shell started is a harness a chat can
  use now, without a restart.
- **What the shell adopted stands on the Settings page.** A host already running and serving another
  install's page was said once, as a toast raised before the page existed to hear it; the sentence
  now rides the driver state beside the home's, and stands for as long as it is true.
- **Settings is a page of rows.** Each setting is a label, a one-line hint naming
  its terminal twin, and the control at the right; the paragraph that motivated it is on an info
  glyph. The home's path sits under the header, the driver's two dials share a card, and wiring a
  deployment is behind a press — five cards of prose became a page a person scans.
- **The application's own folder is the Daoris home, and nothing lives under the user profile** (D63).
  Every machine-local file Daoris owns — the registry, `driver.json`, `harnesses.json` and the
  credential profiles beside it, the remotes map, the index, session records, the installed service
  binaries — lives under `DAORIS_HOME`, and every default in the CLI, the hosts and the driver derives
  from that one variable. The installed desktop sets it to its own `data/` for itself and every
  session it spawns, and once for the account when it has none, so a terminal's `daoris` meets the
  same machine; a `~/.daoris` from before moves in on the first start and the shell says so once. A
  second or moved install runs on its own `data/` even when the account's variable names another
  folder, leaves that variable as it is, and says so on Settings' home row (D105).
  With no home set the management commands and the hosts refuse in a sentence naming it, rather than
  writing somewhere nobody pointed them. `publish:service --install` lands the hosts under the home's
  `bin/` and prints the `.mcp.json` snippet with the home filled in.
- **Signing in happens on the account's row, and it can finish.** Measured on the real harness with
  no console: its login prints a sign-in link as a terminal hyperlink, then *paste the code* with no
  newline, and waits on stdin — which nothing held, so the flow could never complete and the page
  stayed disabled. A harness action now has its stdin, delivers a prompt that has no end once the
  stream goes quiet, and strips the terminal's own escapes; the page may answer it or stop it
  (`HARNESS_INPUT`, `HARNESS_CANCEL`, each refused naming the action when nothing runs). A process
  action is answered once it has started and **its end is news** (`HARNESS_ENDED`), because a login
  waits on a person longer than any request may wait on the bridge — the request had timed out at
  thirty seconds and closed the panel on a login still running. The row shows three steps — the link
  with a copy button, the code box once asked, the row's own pill as the result — with the tool's
  output one disclosure away, and a sentence naming the account when it ends.
- **A tooltip follows the editor's rules.** Below its control, aligned to its leading edge, beside a
  rail; gone on any scroll, key, click or loss of the window's focus, and the moment the pointer is
  off its trigger — it had stayed up over a scrolled list, a blurred window and a button that disabled
  itself on the click.
- **No spawn opens a console window.** The installed shell flashed a terminal on every tick: git,
  the harness probes and the sessions were started without `CreateNoWindow`, and a windowed process's
  console child is given a console of its own. A source scan holds it for every spawn site.
- **A quest carries links and files** (D65 §2). The composer takes links one per line, and files by
  drop, paste or *choose files…*; `quest_publish` takes `links` and `attachments` (paths on this
  machine); the drawer shows links as links and files by name and size, a picture as a picture. A
  link must be an http or https address. A quest carries at most 10 files and 20 MB in total, and
  the composer says why a file was left off while you are still choosing. **The bytes stay on the
  machine that published them**, under the home at `quests/<id>/attachments/`, kept only once the
  record exists. A remote learns names and hashes, and a shared deployment refuses content outright.
  A session is handed the files as `DAORIS_QUEST_ATTACHMENTS`, and its target names each link and
  file. A file kept on another machine is said to be elsewhere, never offered as a path. The host
  serves a kept file to this machine only, sandboxed, and anything but an image, a PDF or text as a
  download, so an attached page cannot run as the platform.
- **A quest can name what comes next** (D65 §4). `then` is a list of steps (develop, then verify,
  then report), and closing the quest `done` publishes the first in the same transaction, asked on
  behalf of the same asker. The step carries the rest of the chain and says which quest it follows;
  `{parent}` in its words becomes that id. The driver takes each step at its next look, so the
  chain *is* the loop, with no engine. A decline stops it. The chain is judged when it is composed:
  every step must be addressable, and every step must live in the same home. The composer offers
  a next step; the drawer shows what is coming and what a quest follows; `quest_publish` takes the
  list; and a driven session is told both what its quest follows and what closing it will publish.
- **One navigation** (D66). The activity bar lists Overview, Sessions, Quests, Projects,
  Convergence and Search, with Settings at its foot. The palette offers the same list, minus the
  view you are on. A remembered Sessions reopens it, and a browser has no Sessions to reopen.
- **A settings page, and the theme is yours to choose** (D66). Settings holds *Appearance* (theme:
  system, light or dark; language) and, on the desktop, everything *This machine* held. A chosen
  theme applies before the first paint and repaints the window's own caption buttons. In a browser,
  Settings is appearance alone.
- **The activity bar's counts are circles.** Measured on the window: 14 × 17.2px before, 16 × 16
  after. Waiting sessions wear the status hue, and outstanding quests the accent.
- **A new installation says what to do first.** With nothing registered, Projects says so and offers
  *add repository*. The ask and quest composers say nobody can be asked yet, instead of a form that
  could never send. A command in a sentence reads as code rather than between backticks, in both
  languages and in the service's own sentences. A failed session no longer wears a success-green
  dot. Chinese is never slanted by a made-up italic. And the rules card explains its defaults in
  中文, with one word for "agent" and one for "the driver" throughout.
- **Convergence answers about three times faster**, with the same answers: about seven seconds a
  call on a 1,052-entry index before, under two and a half after. A drawer no longer dims half the
  status bar, and two accounts signed in as one person say which is the tool's own.
- **Asks say what they wait for, and old claims are gone.** An ask's card says when an intake is
  reading it or has asked you, and names its place as a workspace. Its record no longer repeats a
  one-line ask or reads "answered by by". The map says *waiting on you* for a parked session and
  names the number in a repository; a search snippet shows the entry's prose, not its frontmatter;
  Convergence's empty answer offers a lower similarity. Sentences that stopped being true (the
  index scanning a folder, only adopters being askable) are rewritten, the default rules explain
  themselves without decision numbers, and 中文 calls a quest 委托 throughout.
- **A session is a conversation** (D76). An attended session shows what was asked and what the agent
  said and did: its words as Markdown, code highlighted with a copy button, thinking folded, each tool
  call as a row with its file, its status and an edit's line diff, the plan, and a finished turn's
  work folded under its answer. It is read back after a restart, a page at a time, and follows the
  newest words until you scroll up. The console stays, as the raw view. Sessions on the protocol door
  have it, and so do Claude Code's driven sessions, intakes and chats: the adapter reads the tool's
  own structured output, and a chat records each message you send.
- **A chat on the protocol door works.** A conversation with `claude-code-acp`, `codex-acp` or a
  plugin's harness used to open and never answer: the person's words went into the protocol's
  stream as raw text. Now it is one session, each message a turn on it, in the order sent. It has
  the same servers and rules a driven session gets, and *finish* closes the session before the
  harness exits. A fresh chat says nothing has been said yet, instead of claiming its door carries
  only text. And a conversation no longer loses a word when the page reads it while the agent is
  talking. A tool card names a file inside the session's tree relative to it. The context a session
  used is recorded for the native door too.
- **A turn can be stopped without ending the conversation.** Ctrl+C during a turn in
  `daoris chat` stops it and keeps the session, on the protocol door and on Claude Code's own.
  A script sends a line holding only ETX to do the same. The turn ends *cancelled* in the record,
  never as a failure. A message you send while a turn runs waits for it on both doors: Claude Code
  used to be handed it mid-turn, and the record put it inside the turn before. A stop hands back what
  was still waiting, unsent, so nothing you queued fires after you said stop.
- **The composer stops a turn too.** While a turn runs, *send* becomes *queue*, what you sent
  behind it waits above the box, and *stop turn* stands beside *finish* and *stop*. A stop puts
  what was waiting back in the box. A stopped turn reads *the turn was stopped here*, and the tool
  call it cut reads *stopped* rather than failed. What you were typing to each session is kept per
  session, across a switch and a reload.
- **A message can carry files.** Drop them on the composer, paste a screenshot, or use the
  paperclip, and they go with your next message, alone if you type nothing. They are kept for that
  conversation beside its transcript, never in the repository, and the agent is allowed to read
  exactly that folder. On Claude Code's own door the message names each file's path, and on the
  protocol door it links each one. The conversation shows what you attached under what you asked.
  From a terminal, a line `:attach <path>` puts a file with the next message.
- **A chat you start stays open in front of you**, where it used to fall back to *Nothing attended*
  until you picked it from the list. A long code line scrolls inside its block, not widening the
  conversation.
- **A session never outlives its process on paper.** Closing the application while a chat ran left
  its record *working* forever, holding its repository, and *stop* could not end it. Now closing ends
  each chat and records it first. *Stop* ends a session nothing on this machine is running any more.
  And the driver's first look after a crash ends what was left behind and says so. A session a
  terminal's driver holds on the same machine is never taken for one of these, and neither is a
  teammate's.
- **A message is sent once.** Pressing *send* in a conversation sent every message twice. And
  cancelling an API key you had typed saved it anyway. Both came from a button that submitted its
  form as well as doing its own job, and a button now submits only when it is meant to.
- **Retiring the last repository empties the index.** A machine whose every repository was retired
  went on charting, searching and comparing their knowledge; a refresh now leaves it empty, while a
  registered repository whose checkout cannot be read still keeps what it had.
- **The menus are the setup domains** (D75). The title bar carries *Daoris · Workspace · Agents ·
  View*, and each setup item opens its own domain. Settings is one page with its domains in a
  list, one shown at a time, as an IDE's settings are. The Workspace menu lists every workspace with
  what it holds and scopes the window, and can import a folder of repositories as `daoris repository import`
  does. The workspace is named in the title bar and the status bar in every state, *no workspace
  yet* included. And the scope has one name everywhere, *workspace* / 工作区, in the interface and in
  what the CLI, the driver and the service print.
- **An account is made by signing in, and Remove removes it** (D66 §3). *Sign in to another
  account* runs the tool's own sign-in into a fresh account and keeps it only if the sign-in
  finished; the name box that came first is gone. Accounts are listed by who is signed in (the email
  `claude auth status` reports), the tool's own included. **Remove deletes the account, sign-in
  included**, after asking once — it used to keep a signed-in account on disk and on the list.
  From a terminal: `daoris agent login <agent> --new`, and `profile remove` deletes;
  `agent list` shows who is signed in to each account.
- **An account can be an API key** (AGT3, D67 §1). *Add an API key* on an agent that takes one
  (Claude Code today), or `daoris agent key <agent>` with the key on stdin. Daoris keeps it in the
  home's `keys.json`, beside the account and never inside the tool's own directory, and hands it to
  the agent at spawn through `ANTHROPIC_API_KEY`. It is shown back only as its last four
  characters, and reads *unchecked*, because the tool says signed in for any key, a wrong one
  included. Removing the account removes its key. A sign-in stays the tool's, as before.
- **A remote wired while the driver runs syncs on its next pass** (SYNC0d). It used to need a
  restart, although the remotes editor said the loop re-reads the map. A changed key is used, and a
  removed remote stops, the same way.
- **A repository's own code map** (MAP3a). A repository that keeps a `docs/code-map.json`, listing
  its modules and what each depends on, can be opened from its node on the Map. The modules are
  drawn in layers, with what uses a module above it; choose one to see its path, its summary, what
  it depends on and what uses it. Daoris reads the file and never writes it. A file that breaks a
  rule is refused whole, with the sentence naming the break, rather than half drawn.
- **A shared deployment answers with a fed code map** (MAP3b). The desktop's sync feeds a sharing
  repository's map beside its knowledge, at the same commit and by the same ordering rules. The
  deployment judges it whole again before it keeps it. A commit with no map removes the one held, and
  an older checkout cannot bring it back.
- **The devkit writes a repository's code map** (MAP3c). `daoris-devkit map` writes
  `docs/code-map.json` from the project files. C# projects and their references come from each
  `.csproj`, and packages and their dependencies on one another from each `package.json`, with no
  compiler. A summary or a dependency the files cannot say (a service called over HTTP) is written
  once by a person and kept. `daoris-devkit map --check` is the gate a repository declares, and Daoris
  keeps its own map with it.
- **A teammate's code map, on this machine** (MAP3e). A repository whose checkout is on another
  machine used to answer "no map" here even when it keeps one. Each sync now brings its map down as
  the circle's deployment holds it, only when it moved, and the Map view says where it came from:
  the commit, its line and whose key fed it. A commit that keeps no map says so by that commit.
- **What a start runs on** (MAP1b). Settings shows, for each workspace, the agent, account and
  version a driven session would start with, and which setting chose each: this workspace's
  default, this machine's, or the agent's own sign-in; a pin, or PATH. A start the driver would
  hold says why in the driver's own words. It is the driver's own answer, so it cannot disagree
  with what the loop does. Desktop only.
- **How this work ran** (MAP1a). A quest in a chain shows the whole chain in its drawer: the ask it
  came from, the quests before and after it, the steps still to come, and every session that ran
  each one, with its agent, version and account. Press a quest to open it, or a session to attend
  it. The same strip sits under a session in Sessions.
- **A map of the workspace** (MAP2, D67 §3). *Map* on the activity bar draws the circle's
  repositories, the quests that went between them (one arrow per direction, counted, solid while
  any is open), and where two repositories learned the same thing. Choose a repository or a line to
  see what it holds. It reads only what the service already serves, so it works in a browser too.
- **A big workspace's map, in layers** (MAP4a). Past twelve repositories the map lays them out in
  columns by who asks whom instead of a ring, so every name stays readable. A line that skips a
  column threads between the cards it passes, and two repositories that ask each other get two
  lines apart. What nothing connects waits below, by name. Drag or scroll to move about, Ctrl+wheel
  to zoom, and type to find a repository. The size is a menu behind the percentage: zoom in and out,
  the whole map, or a size by number.
- **The map draws what your asks became, and chains step by step** (MAP4b). Your asks are one source
  on the map, with a long-dashed line to each repository they put quests on. A chain draws a dotted
  arrow from the repository whose finished quest published the next step to where that step went,
  including the steps still to come. A *Lines* menu beside the size switches each kind of line on or
  off (quests, asks, chains, shared findings) and remembers your choice. The same menu chooses which
  quests the lines draw: all, open only, or what moved in the last 7 or 30 days (MAP4c). While a
  session is on one of a line's quests, the line's count wears the same dashed ring a repository with
  a session does, in the session's colour, and a repository with several sessions says how many
  (MAP4d).
- **The monitor and a detached session wear your theme on their title bar too** (WINDOW2). A dark
  choice on a light Windows no longer shows a light title bar over a dark page, and the title bar
  follows a change of theme at once.
- **A sign-in survives leaving the Agents page** (SIGNIN1). Signing in to an account and going
  elsewhere while the browser waits no longer loses the code panel or the sentence saying how it
  ended: the panel is on its row when you come back, and the end is said wherever you are.
- **A live chat says it moved when its last turn ended** (RAIL2). Seconds after an answer, a
  conversation's row and head no longer read *moved 4m ago*: the driver says when each turn ended on
  this machine, and the page shows the later of that and the record. Nothing new is recorded or
  synced.
- **A repository can say what it depends on** (MAP4e, D91). `domain.uses` in `daoris.json` names the
  repositories it uses. `connect` sends it, the service keeps it, and the desktop carries it to the
  team's deployment and keeps it when Projects edits the declaration. The map draws it as a line of its
  own, *says it uses*, which the Lines menu switches like the rest.
- **A flatter look.** Corners are one step smaller everywhere (controls, cards, drawers and menus),
  the scrollbar's thumb is squared, and Overview's knowledge bars are thin and square-ended on a
  track, so a short one reads as a share of the longest rather than a blob.
- **Menus look like menus, and scrollbars have no arrows.** The button that lists a region's views
  and moves them is now "⋯", as VS Code's is, rather than a down arrow. Scrollbars throughout are a
  thin bar with no ▲ and ▼ at its ends.
- **An account its provider refused is not spent again** (AGT3b). A session that fails with the
  tool's own "API Error: 401" ends saying which account was refused and what fixes it. Further
  starts on that account are held, instead of each sitting through the tool's minutes of silent
  retries, until you change the account or look again.
- **The protocol door runs as the agent's accounts** (AGT7). Claude Code over the protocol door
  (`claude-code-acp`) used to look for accounts under its own name, so an account made for
  Claude Code, a key account included, never reached it. Codex's never reached `codex-acp`. A door's
  accounts, defaults and keys are now the agent's; only its pinned version stays its own.
- **`daoris harness` is `daoris agent` now** (AGT1). The tools a session runs are agents to a
  person: the verb, its help, the CLI's output and the driver's refusals say so. `daoris harness`
  answers with where it went. Each tool names what it is and whose: *Claude Code* (Anthropic),
  *Codex* (OpenAI), *dsh* (DeepSeek), on its Settings card and in `agent list`.
- **A pinned Claude Code stays the version you pinned.** Claude Code updates itself by default, and
  a pinned copy reported exactly that. Every spawn of a pinned binary now runs with
  `DISABLE_UPDATES=1`: sessions and chats over either door, and the version and sign-in questions.
  A `claude` from `PATH` is left as the machine has it.
- **A repository that keeps a code map is asked to keep it current** (MAP3d). A driven session in a
  repository whose tree holds `docs/code-map.json` (or `code-map.json`) is asked, in its prompt, to
  bring the map up to date in the same change when its work adds, removes, moves or rewires a module:
  with the repository's own tool where it has one, else by hand in the map's format. A repository
  that keeps no map is not asked to start one, and the prompt is otherwise unchanged.
- **`daoris agent pin` installs Claude Code and Codex from their makers' own channels, verified**
  (AGT2b). Claude Code's release manifest must carry Anthropic's signature before its SHA-256 is
  trusted for the binary; a version before 2.1.89, which has none, is refused. Codex's package must
  match both of its published hashes. Nothing is pinned unless everything verified. The Machine
  view's pin does the same for Claude Code. npm still installs the ACP adapters and dsh.
- **Update on an agent does what it says** (USE1a). On a pinned agent, Update (on the Agents page, or
  `daoris agent update <agent>`) finds the newest release as one exact version, installs it the way
  a pin does, and pins it, saying `0.79.0 → 0.84.0`, or that the pin is already the newest and
  nothing was fetched. npm answers for a package, and the maker's channel for Claude Code and Codex.
  Unpinned, the agent's own updater runs, as before. An agent with neither offers no Update button,
  and the button's tip says which of the two it does.
- **An account's model and effort, from Daoris** (AGT6a, D98). Each Claude Code account on Settings →
  Agents & accounts says the model and effort its own settings file holds, and *Model & effort* changes
  them: the tool's own aliases or a full model id, the four efforts its settings keep, and an effort per
  model where the file sets one. `daoris agent settings <agent> [--account <name>] [model <v>] [effort
  <v> [--for <model>]]` is the same from a terminal, and prints the values given none. Only those keys
  move; every other key the tool keeps there stays. The tool's own configuration home is never touched,
  and a tool whose settings Daoris does not know (Codex, dsh) is offered nothing, and says so.
- **The machine log, read back at two doors, and a report to improve Daoris from** (LOG1c, LOG1d,
  D94). Every Daoris process writes what happens to it under the home's `logs/`, without anyone's
  words. `daoris logs [--since 30m|2h|3d] [--source <name>] [--event <name>] [--level
  warn|error] [--json]` prints every source's lines merged by time, and Settings → Logs on the desktop
  shows the newest with the same filters, a count per level, and *Open the folder*; a line that cannot
  be read is skipped and counted. `node tools/usage-report.mjs --install <dir> [--days 7]` summarises
  an install's log for a development session: what was used most, how long conversations took to open
  and answer, how turns ended, what was refused and what failed. Nothing is sent anywhere.
- **The desktop stops its service host cleanly, and the host's log says so** (LOG2a). The desktop
  used to kill the host it started, so the host never wrote its own stop. It now closes the host's
  standard input, which the host it started takes as its stop, and kills it only if it is still running
  five seconds later. A host started from a terminal is unchanged, and a host the desktop found already
  running is still left running.
- **Daoris's browser says where its own failures happen** (LOG2b). A failure making its first window,
  or watching for the desktop that started it, is a line in the machine log naming that place, rather
  than an exception the runtime reported later as *an unobserved task*.
- **One conversation's model and effort, beside its composer** (AGT6b, D98). A conversation on the
  protocol door offers the model and the effort its agent offered when the session opened, in the
  agent's own words, and changing one changes it for that conversation, as the tool's own `/model`
  would. The record notes that the person made the change. The session's mode is never offered, and
  the driver refuses it. A door that offers none shows nothing.
- **The desktop finds an agent npm installed globally** (USE1f). On Windows such an agent is a `.cmd`
  on PATH, which `daoris agent list` found and the desktop reported as not installed, holding every
  start on it. The desktop now asks PATH for what Windows can start, as the terminal does, and a
  session over a `.cmd` whose prompt the command shell would reinterpret is refused in a sentence
  naming what to do instead.
- **Ask at a workspace, not a repository** (D65 §1a). `daoris ask [--workspace <name>]
  [--to <repo>] [--file <path>]… [--url <address>]… "…"` records an ask: the sentence, its links
  and files, who asked, and what became of it, naming the tier that answered on every record. With
  no intake harness, the **declarations tier** ranks the workspace's repositories by the words their
  summary, `owns` and `accepts` share with the sentence, proposes with that evidence, and publishes
  nothing. `--to` publishes at once, asked by `ask #<id>` in the ask's circle, carrying its links
  and files. A refused `--to` keeps the ask with its proposal. `ask --publish <id> --to <repo>` and
  `ask --close <id> --reason "…"` finish it. The same words in the same circle are the same ask.
- **Ask from the screen, too** (INT4c, D50). Quests leads with *Ask*, and the palette offers *Ask the
  circle…*. The ask is made in the scoped circle, or the only one; with several and none chosen, the
  composer asks which. It carries links and files exactly as the quest composer does, because both
  now share one set of fields. Each ask's record says which tier answered and what it proposed. It
  publishes to a proposal or to any other adopter in the circle, opens the quests the ask became,
  names its files without saying where they are kept, and closes with a reason. A browser on this
  machine has the same door.
- **An ask can be answered by an intake session** (INT4b, D65 §1b). Name a harness with `daoris
  driver intake <adapter>`, and an ask the declarations did not settle opens a session in the
  circle's room under the home. The room is seeded with who owns and accepts what. The session
  publishes the quests itself, chains included, asked by `ask #<id>` in its own words with the
  asker's beneath. The ask names its intake, and its tier reads `intake`. Where the declarations do
  not settle it, the intake publishes nothing and the session waits for you; publishing or closing
  the ask ends it. The intake is off until a harness is named, because each intake spends a login,
  and `daoris role set intake off` goes back to declarations only.
- **An ask that waits on you is in *What needs you*** (INT4d). A proposal, or an ask whose intake
  parked asking, is a row of Overview's band that opens the ask's record. A parked intake is counted
  once, as its ask. The band stays live on the desktop: an ask made by the other door arrives with
  the next tick, without a reload. The record names who answered: the `intake` tier in words, and
  the intake session, which is a door into Sessions on the desktop. A band row with nowhere to go (a
  parked session, in a browser) is no longer a button.
- **An ask whose work is finished leaves the list** (USE1c). An ask that became quests, every one of
  which has closed (chain steps included), is **done**. The Asks list hides it as it hides a closed
  one, and *include closed* shows it with a *done* pill, after every live ask. Done is worked out from
  the quests each time the ask is read, so a quest closed on another machine counts as soon as it
  syncs in. The same words asked again after an ask is done make a new ask.
- **Delete a quest or an ask made by mistake** (QUEST1, D95). A duplicate or a test can go. Use the
  quest drawer's *Delete* or the ask record's, each asking once, or run `daoris quest delete
  <id>` or `daoris ask delete <id>`. Only a quest nobody has started on goes: it is open, no
  session was started for it, and no taken quest waits on it. Anything else stays, and the refusal says
  to decline it or leave it closed. An ask goes with every quest it became, or not at all. A shared
  quest's delete travels to the remote as an operation, so no later sync brings it back. It is pushed
  before the answer returns, and if another machine's take got there first, the quest stays, taken.
- **A repository registered without adopting can be asked, and driven over the protocol door**
  (INT3, D70). Registered is addressable; adopted is disciplined. A repository registered on this
  machine with a root takes quests, and a session the driver starts in it on a protocol agent is
  handed its connector with nothing written into the tree. A direct agent holds the quest and says
  which door could carry it, and the publish tells the asker so. Every place that offers a receiver
  offers exactly who can be asked. Adding a folder with no manifest from Projects now registers it as
  not adopted.
- **What an agent Daoris starts may do is yours to set** (PERM1, D72). It uses Claude Code's own
  permission rules, in three scopes Daoris keeps (this machine, a circle, a repository), in
  `permissions.json` under the home. Daoris's defaults allow its connector's quest tools and deny a
  `git push`. Every session Daoris starts on Claude Code is handed them at spawn, on either door, as
  one more settings scope, so the agent's own order decides and a repository's deny still wins. They
  reach a session even in a folder the agent has never trusted, where a repository's own allow-list
  does not. Set them with `daoris agent rules`, or on Settings → *What agents may do*.
- **A session is told it may propose the rule it was refused** (PERM2b, D74). The quest target now
  names `permission_propose`. A session refused a command its work needs proposes the narrowest rule
  with its reason, then finishes or declines, since a widening waits for you. Proven on a real
  session, which proposed a rule for its one repository only.
- **An agent can propose a change to what agents may do** (PERM2, D74), through the connector's new
  `permission_propose` tool. A narrowing (a deny or ask added, an allow removed) applies at the
  driver's next tick. A widening waits for your yes, from `daoris agent rules proposals | accept <id>
  | decline <id>` or Settings → *What agents may do* → *Proposed by agents*, and it waits in *What
  needs you* meanwhile. Every proposal records the session that made it, its reason, and who settled
  it.
- **A session can read the files its quest or ask carries** (INT4j, D72). The files are kept under
  the Daoris home, outside the session's folder, and reading them was refused. Every session Daoris
  starts on Claude Code is now handed a read of exactly its own quest's or ask's kept folder, and
  nothing else under the home.
- **A real intake is proven end to end** (INT4f). A real Claude Code intake read a circle's
  declarations, chose the repository, and published the quest as the ask, carrying its link and file,
  in a room nobody had trusted.
- **A driven session may commit, by default** (PERM4, D72). Daoris's rules now allow `cd`, `git add`
  and `git commit`, so a session in a folder the agent never trusted can land its work instead of
  declining. A push is still refused. Switch it off with `daoris agent rules default commit off` or
  on Settings → *What agents may do*.
- **A session writes files only inside its own tree** (PERM3, D72). Every Claude Code session Daoris
  starts is handed a hook that refuses an edit or a write whose path, followed through links, is
  outside the session's tree, and says why: a change needed elsewhere is a quest. It is a default,
  `tree-guard`, switched like the others, and proven on a real session on both doors. A shell
  command's writes are not its call; the agent's own working-directory boundary stands there.
- **Trusting a folder for the agent is asked, then written** (DEPLOY1, D73). `daoris agent trust
  <agent> <folder> --yes` grants what Claude Code asks the first time it runs in a folder, in the
  agent's own file and nothing else; without `--yes` it only asks. On the desktop, a start held for
  trust shows in *What needs you* and in its quest's drawer, and *trust this folder…* grants exactly
  that hold. Since Daoris's own rules reach an untrusted session, the driver holds for trust only when
  those rules would not let the session reach its connector.
- **Claude Code over the protocol door is proven on a real login** (ACP2). A real quest reached a
  real commit, and the session closed its own quest through its connector, in a folder nobody had
  trusted. Getting there fixed a defect no gate could see: a real tool call carries its content as a
  list, and reading it as an object ended the driver's reader at the first tool call, reported as
  "the stream ended".
- **An unadopted repository can be opted into driving from Projects** (INT3c). One registered here
  with a root carries the same driving row as an adopter: drive, hold, own tree per session. On a
  machine that drives on a direct agent, the row says a quest there will sit until it drives on a
  protocol one. The group's explanation now says only what is proven about a real agent there.
- **A driven session takes no messages either** (INT4i). A line sent to a session the driver started
  on a quest landed, on the protocol door, in the driver's own JSON-RPC stream, and on the pipe door
  came back as "it ended". The driver now refuses it in its own words, naming the quest and saying
  that stopping is the one move that reaches it. Conversations are unchanged.
- **A running intake takes no messages** (INT4h). Sessions gave it a message box, and a typed line
  either went nowhere or, on the protocol door, landed in the middle of the driver's own JSON-RPC
  stream. It has no box now: its head says why, opens the ask it serves, and carries its stop. The
  driver refuses a line or a finish for an intake in its own words rather than answering "it ended".
- **A parked intake in Sessions leads to its ask** (INT4g). It offers *answer ask #id*, which opens
  the ask's record where it is published or closed, and a stop that says the ask then stays a
  proposal, instead of a parked session's finish, decline and stop, none of which answered the ask.
  It has no message box, and Sessions names it as an intake for its ask rather than a conversation.
- **Settings says what Daoris's own AI is** (AGT6): search and convergence with the service's tier,
  verbatim, and the variables that choose its model; on the desktop, the intake's agent — off, or a
  way in this machine has — and the account an intake in each circle runs as. What a start runs on
  lists the intake as a second job, and the status bar's tier leads there.
- **Ask Daoris: a conversation about Daoris itself, which proposes and you apply** (HELP1, D89). Its
  own agent under Settings → *Daoris's own AI*, off until named; with none, it lists what the machine
  lacks, each with the screen that fixes it and the command that does the same. With one, it talks in
  a room of its own, told what the machine holds and where you are on the screen, reading the family
  and nothing else, and it runs in the agent's own asking mode, the one exception to D81. A change it
  wants is a card saying what it changes and the command that does the same, checked by the driver
  first; nothing changes until you press **apply**. It is a tab of the right side bar on every view,
  opened by the side bar's toggle, `F1` or `Ctrl+Alt+I`.
- **Get started: the setup a machine needs, in order** (SETUP1a, D97). The first domain in Settings
  lists six steps, an agent signed in, Daoris's own agent, a repository registered, what is driven,
  how work lands and (optionally) what agents may do, each saying whether it is done, with a button to
  the screen that does it and the command that does the same, copyable. It reads the same facts Ask
  Daoris's starters do, so the two never disagree, and the starters end with a way to it. The Daoris
  menu's *Set up Daoris* and the palette open it; a browser sees the one step it can know. **A machine
  missing an agent, Daoris's own agent or a repository opens on it at start** (SETUP1b), once, never
  pulling you from where you went, unless you tick *Don't open at start*; the status bar says
  *setup: n of 5* until the required steps are done. *Set up with Ask Daoris* opens the side bar on a
  first message asking to be walked through what is left. A question handed to Ask Daoris, from the
  palette too, is no longer asked again when its tab or Quick Ask's box is drawn again.
- **Ask Daoris reaches every door** (HELP6). Beside settings and asks it now proposes an agent's
  **update**, or a **pin** to one exact version, where the Agents screen offers them; an account's own
  **model and effort**, in the tool's own words, never `max`; the **delete** of a quest or an ask made by
  mistake, only where nothing stands on it, the card saying what goes; and **a screen to open**: any
  view, Settings domain, card or setup step, a *go there* card that changes nothing. Each is checked
  first by the rules of the screen that makes the same change, and applied through that screen's own
  route when you press it. An update applied there runs as the Agents screen's own, its end said in the
  conversation. Its room lists the asks by id and every place it may take you.
- **Ask Daoris makes a plugin by asking for it, and installs one by your press** (PLUG9). A plugin runs
  as you, so it never writes one: it proposes an ask at the workspace of the repository that holds your
  plugins, saying what the plugin should do and the point it speaks on, and the session there makes it
  with its tests; with no such repository, where plugins live is yours to decide. Once it has landed, a
  **plugin** card adds it from its folder in that checkout, or switches one installed here on or off.
  The card shows what will run before you press **apply**: the plugin's id, the command it starts as
  its manifest writes it, the points it speaks on, and the agents and servers it declares. Adding
  copies the folder into Daoris's home under its id, as `daoris plugin add` does, and never replaces an
  installed plugin; nothing it runs starts at the press.
- **A plugin remembers where it came from, and takes a newer copy from there** (PLUG9 c, D103). Every
  add (`daoris plugin add <folder>`, an Ask Daoris card, **Install** beside one of Daoris's own) records
  the folder or the offer it came from, and its row in Settings → Plugins says which. **Update…** on the
  row, or `daoris plugin update <id>`, re-reads that source as the catalogue reads a plugin and says what
  changes (its version, command, points, agents and servers) before anything happens; **Update now**, or
  `--yes` at a terminal, replaces its folder whole and keeps what the plugin kept. A source that is gone,
  unsound, another plugin, or one this build refuses is refused in the same words at both doors. A plugin
  added before, or copied in by hand, has no record, and says so. Ask Daoris can propose an update too.
- **The install offers Daoris's own plugins** (PLUG9 d, D103). The published application carries
  `github-pull-request`, `azure-devops-pull-request` and `in-app-browser` in `app/plugin-offers/`, none
  installed. Settings → Plugins lists them under *Daoris's own plugins*, each with what it speaks on and
  what it needs in its README's words (`gh auth login`; `az login` and the devops extension), and
  **Install** copies one in, as `daoris plugin add --offer <id>` does. `daoris plugin list` shows them,
  and Ask Daoris names them and may propose installing one by its id. Installing one runs nothing: the
  driver starts it later, and a plugin that lands work only where a rule names it.
- **The layout toggles are on the strip** (DOCK1c, SURF11). The panel and the right side bar each
  have a toggle beside the window controls on every view, and the session list on Sessions, pressed
  while shown, and an item in the View menu with VS Code's keys: `Ctrl+B`, `Ctrl+J`, `Ctrl+Alt+B`.
  The side bar's tabs shrink as a browser's do, the selected one whole.
- **Views move between the right side bar and the panel** (DOCK1b), as VS Code's do. Ask Daoris, the
  console, the timeline and the review each carry *Move to* on their region's tab list, the button at
  the end of its tab row, and on a right-click of their tab; a moved view is shown where it went, and
  a region left empty closes. Where each stands is remembered for this viewer, and *Reset view
  locations*, in the tab list and the View menu, puts them back. The tab list names every tab in the
  region by its whole name, so a tab cut down to its icon is never the only way to it. The two
  regions are named *the side bar* and *the panel* everywhere now; the panel was called *the console*
  and the side bar *the panel*. **Or drag a tab to the other region** (DOCK1e): the region lights up
  while it is over, and a region with nothing in it appears for the drag, so there is always
  somewhere to drop.
- **Quick Ask** (DOCK1d), as VS Code's Quick Chat: Ask Daoris's conversation in a box where the
  palette opens, for one question without opening the side bar. `Ctrl+Shift+Alt+L` opens it, and so
  does the palette's *Quick Ask*; and whatever you type in the palette can be asked from its last row,
  *Ask Daoris: "…"*, which sends it straight in. *Open in the side bar* carries the same conversation
  on there. The palette's *Ask Daoris* now opens the side bar on it on Sessions, as `F1` does.
- **A session's head says how it stands** (SESS2). A finished session opens at its head rather than
  its last line. Under the title, the head now says how it ended or why it failed, in the record's own
  words; then what its tree left, with **review** beside work none of your branches holds; then one
  quiet line of reference, the tree's path on hover. How the work ran is one line of stops, whole on
  a press, instead of a list that pushed the conversation halfway down the window.
- **The frame is on every view** (DOCK1a). Overview, Quests, Projects and the rest keep the right side
  bar and the panel that Sessions has, with the same tabs, moves, drags and toggles, as VS Code's
  workbench is one frame whatever its editor shows. They hold Ask Daoris and the attended session's
  timeline, review and console, each saying which session it is with a way back to it. What is open
  and selected stays as you move between views. Ask Daoris no longer has a panel of its own at the
  edge: it is a tab of the side bar everywhere.
- **Tell a working session something** (SESS3, D90). A driven session running on the protocol door
  now has a message box. What you send waits for its current turn to end and is then its next prompt,
  in the same session with everything it already knows; *send now* stops the turn so it goes at once.
  Your words are kept in its record as yours. A session on a door that could not hear them offers no
  box.
- **A session says who it worked with** (SESS1). Its head, under the chain, names the session that
  asked for its quest, the answer it carried on after, and what it asked of other repositories, each
  with how it stands and its answer; every one is a door, and so are the chain's quests now. A quest
  records the session that published it (`publishedBy`), from the name the driver hands every
  session's connector, so none of this is guessed from the times.
- **Ask Daoris knows the window** (HELP2): its room says how the window is laid out, how a view moves
  and the layout keys, and on Sessions it is told where the views stand, so a question about the
  screen is answered rather than guessed.
- **A parked session is answered where you read its question, and your answer shows as yours.** A
  driven session parked to ask you gets a box at its foot, since its old door was a button at the top
  of a long record; your answer is kept in its record beneath the question and opens the session that
  carries on. Overview's *what needs you* rows say where each goes (*open it to answer*) and keep an
  analysis to two lines.
- **A branch a landing made goes once its pull request's work is on the line** (WSR5, D102). A squash
  merge puts none of the branch's commits on the line, so git calls it unmerged and the session-branch
  clean-up never looked at it. A landing now records the branch it makes, under the Daoris home, and
  Settings → Workspace → *Session branches* and `daoris tree clean` list those branches in a
  group of their own. The same press removes each whose changed files all read on the line (or on
  `origin/<line>`) as it left them, and each inside another that does. One checked out anywhere, one with
  commits its remote lacks, one a kept session branch still needs, and one whose files differ are kept,
  with the files named. Only branches a landing made here are judged; landings from before the record,
  and your own branches, are never touched.
- **A landed branch can be handed to its plugin afterwards** (WSR5, D102). A ticket landed before its
  workspace named a plugin, or one whose plugin failed, had no door but a hand push: pressing Accept again
  is refused while the branch stands. The review of the session that landed it now offers *hand it to
  <plugin>* (its tree may be gone), `daoris tree hand <session|branch>` does the same from a
  terminal (`--plugin <id>` where the rule names none, `--plan` to see it first), and Ask Daoris can
  propose it as a card. The plugin is told the same frame a landing tells it, for the branch as it stands,
  and its answer is said and kept the same way. A branch no landing made, one moved away from what the
  landing made, one whose work is already on the line, and one already on its remote at this commit with a
  pull request are refused, and a hand-off whose plugin does not push changes nothing.
- **`daoris-driver` drives only when asked to, and one loop drives a home** (DRV8, D104). Run with no
  verb to read its usage, it used to start a headless loop beside the desktop, and that loop took a
  quest first. With no verb, or a word it does not know, it now prints its usage and exits 2. The loop
  is `daoris drive [--once | --until-idle]` (a bare `--once` or `--until-idle` still works). A
  loop takes the home's `driver.lock` first, and a home another live driver holds is refused, naming
  it: the desktop or a headless loop, its process id, and since when. `--share` runs beside it on
  purpose. A lock whose process is gone never blocks. The desktop's loop takes the same lock, and where
  a headless loop holds it, says so once and starts when that one stops.
- **A take a shutdown or the orphan sweep cut off is carried on** (DRV8, D104). Both ended the session's
  record `stopped`, and only a failed or answered take was carried on, so the quest sat taken with
  nothing to move it. Such a stop is now recorded as interrupted, a field of its own on the record, and
  its take is carried on in its tree like a cut-off, counting as a strike, the third parking it. The
  person's own stop is theirs, and is never carried on.
- **Agents read the workspace's other checkouts, and write only where you declare it** (READ1, D107).
  Reading across repositories is on by default: a driven session, and a conversation in a repository,
  may read another registered checkout in its workspace (its files, `git status`, the branch list) and
  change nothing there; Ask Daoris may read every workspace's, still with no shell. Reading can be
  switched off per repository or per workspace, and writing into another repository is allowed only
  toward one you declare (`daoris place across plugins write-to engine`), in one direction. Both doors:
  `daoris place across …` and Settings → Permissions → *Reading and writing across repositories*.
- **A pinned Daoris is one taskbar button** (TASKBAR1, D108). An install's windows name one taskbar id and
  relaunch `Daoris.exe` at the install's root, so a pin made from the running window survives a republish and
  later windows, a second one included, join it. Pin from the running button; a pin made on `Daoris.exe` in
  Explorer carries no id and still shows a second button.
- **Ask Daoris can set what was terminal-only** (HELP9, D110). It proposes reading and writing across
  repositories, a repository's cap and its adapter, each shown as the change it would make before you
  apply it; a write-to says that applying it is your standing say-so. Every driver verb and Settings
  control is now held, by a test, to a door Ask Daoris can propose, a door still owed, or a written
  reason it has none.
- **Read a file without leaving the window** (PREVIEW1, D111). A path in a conversation's tool card,
  or the file button in the review's list, opens the file read-only as a tab of the right side bar:
  numbered, highlighted lines, the lines a read named marked and scrolled to, and a *File · Changes*
  switch where the review holds a patch. It reads the session's own tree as it is now, up to 256 KiB, and
  refuses a path outside that tree, a link leading out of it, and `.git`, each with its own sentence.
- **One press brings a repository up to date after its pull request merges** (WSR6, D109). Settings →
  Workspace → Session branches → *Bring up to date*, or `daoris tree sync [--repository <name>]
  [--yes]`, lists first and then: fetches the line and fast-forwards it only (a clean checkout on it, or a
  ref nothing has checked out; never a merge commit, a force or a push); replays the session branches not
  in use and the landed branches not yet on the line onto it, cut where each grew from, so a squash-merged
  parent's commits drop, in a tree of Daoris's own, kept only once the branch's own work is proven intact;
  and deletes the landed branches whose work reached the line. A conflict aborts and is named; a pushed
  branch is left.
- **The Daoris home's hint tells the truth when an install overrode your account's folder** (LEFT1). It
  says a terminal's `daoris` reads the same folder only when it does, and otherwise points at the
  notice. `INSTALLED.md` now says how to pin Daoris to the taskbar: from the running window.
- **Every name, designed in both languages** (NAME1, D116). Names on every screen follow one glossary: one term per concept in English and Chinese, chosen as names rather than translated, with rules for each kind of element. Projects is now **Repositories** (仓库), an ask is **需求**, Settings' sections are Setup, Appearance, AI features, Workspace, Driver, Agents, Permissions, Plugins, Browser and Machine log, and every button says what it does. A names check in the build keeps them from drifting.
- **A new quest no longer waits for a running session** (DEV3). A quest published while a long session runs starts at the next look beside it, within the cap, at once when published on the window; controls are heard while sessions run, and each ending is reported as it happens.
- **A repository can use a layout every agent reads** (LAYOUT3, D117). `daoris init --harness agents`, or flipping `harness` to `agents` and running `sync`, keeps knowledge and skills under `.agents/`, the always-loaded rules in `AGENTS.md`, and gives Claude Code a `CLAUDE.md` import and a skills mirror rather than links a Windows checkout would hold as text. The move refuses to leave your own documents behind, naming each `git mv`; `check` catches an edited mirror, and `upstream` takes it.
- **A quest can ask one lane of a repository** (DEV4, D115). A repository that declares its lanes in `daoris.lanes.json` sends their names on `connect`, and a quest addressed `repository:lane` is judged against them; a repository may ask its own lane. The Quests card and drawer show a quest's lanes.
- **Ask Daoris proposes what was still owed** (HELP10, under D110). Retrying a parked quest, making an
  account an agent's default, Daoris's browser and its favorites, a go to Permissions → *Reading and
  writing across*, and *Bring up to date*, whose card keeps the screen's two presses: the first looks
  (fetching, as you), the second acts on the rows it listed. The room now says a file opens in a preview.
- **An edit's file opens at its change** (LEFT2). A tool call's location line reaches the preview, so an
  edit's path opens scrolled to its first hunk; a whole-file read marks nothing. Opening a preview is a
  line in the machine log. The Daoris home's hint also knows a home named for one start alone, and a
  session can no longer start in a tree while *Bring up to date* replays it.
- **A dock tab shows its whole name or its icon** (TABS1). In a narrow side bar or panel, the tabs you are
  not looking at become icons, named in their tips, instead of names cut to one character.
- **Bring up to date works on a real workspace** (WSR7, D112). It takes the repositories holding Daoris's
  branches by default; every other checkout is listed apart, and you include it by a tick, `--all` or by
  name. It fetches four at a time, the window waits as long as the host may and says what it is looking at,
  and what could not be fetched is said once, first: how many, when each last heard from origin, and what
  your git needs to reach it. A failed fetch no longer empties your `FETCH_HEAD`.
- **A landed session reads as landed** (REVIEW2, D113). Once a landing tidied its tree, the review shows the
  changes from the landed branch in the repository's own checkout, says where and when it landed (and the
  pull request, if a plugin opened one), and offers no Accept or Send back; the hand-off where one applies.
  Its file preview reads from that branch, saying so. `trees land` says a session already landed.
- **Removing a plugin asks first** (PLUG10). *Remove…* in Settings → Plugins asks once, naming the data folder that stays, and a running plugin no longer wears done's green.
- **A push in any spelling stays yours** (UNBLOCK4). A session cannot push with options before the subcommand (`git -C . push`, `-c`, `--git-dir`, `--no-pager`); while the carve-out is on, auto mode is told that any push, publish or release is the person's. `git mv` joins what a commit may do.
- **Permission asks are counted** (UNBLOCK5). Every refused permission is a line in the machine log, and the usage report shows asks per session, the baseline the declared safe work (UNBLOCK2–3) will be measured against.
- **Which git, node, pwsh, gh and az Daoris runs is yours to set** (TOOLS2, TOOLS3; D121). `daoris tool list|path|use` says, for each tool, whether it is the system's or a file you name, and the install carries a resource list of the makers' own downloads with their published hashes (MinGit, Node.js, PowerShell, GitHub CLI, Azure CLI). Downloading a managed version and starting it come next.
- **Every list is one list pane** (FRAME1b, D118). Sessions' list becomes a strip only when the conversation would fall below 400 px, not below a fixed width; a strip opens the list over the conversation; ↑, ↓, Home and End move through any list, and pressing the current place on the activity bar shows or hides it.
- **Every view is laid out the same way** (FRAME1c, D118). Each view hands the frame its list, where it has one, and its main area; each remembers its own list's width, closing, chosen item and filters; and one opener carries every door, so a link to a quest, a plugin or a Settings domain lands on that item whichever screen it came from.
- **Plugins have a view of their own** (PLUGUI1b, D119). *Plugins* on the activity bar lists what is installed, grouped by what each does, with its own page: what it declares, whether it is running, its trial's report, an update's plan, and *Remove…*; Daoris's own offers have a page before they are installed. A browser over a remote is offered neither the view nor its doors.
- **A plugin's health and activity are kept, and the desktop answers the Plugins view** (PLUGUI1d, PLUGUI1e, D119). The machine log records seven plugin events (names, counts and times, never a message or a pull request), the driver loop keeps each plugin's health, and `daoris plugin show <id>` and `plugins activity <id>` say both from a terminal. The window asks the desktop for a plugin's page, its activity, what a folder's plugin would run, an install from a folder (never over an installed one), and to open its folder.
- **Quests and Repositories are on the frame** (FRAME1d, FRAME1e, D118). Quests lists the asks, then the quests by state, with a receiver filter and *Include closed* in its ⋯ and remembered; a quest or an ask opens as a page with its acts in the header, and the composers stay drawers. Repositories lists the adopted, then *Registered, not adopted*, each with its standing on this machine; a repository's page carries *Open code map* and *Manage*.
- **A long list or menu stays inside the window** (SELECT1, MENU1). A select's list and every dropdown menu are capped at the room the window has and scroll inside it; every menu is one shared atom now, and a test holds that nothing builds its own.
- **A parked session's card shows its whole question** (PARK1). A driven session that stops to ask you is quoted from its saved conversation, lists and all, where the console's last lines had cut a question off at its first indented line.
- **A turn's meter says cached reads apart** (METER1). Under a finished turn, *in* is what the agent read anew and *cached* what it re-read from its cache, so a long turn no longer shows tens of millions of tokens "in" when it read a few hundred thousand.
- **A decision kept as its own file is listed by its heading** (DOC8c, D134). A record in a declared decisions, fixes or archive folder is titled by its first heading, or by its file name when it has none; a router folder keeps its file names.
- **A terminal command breaks only between its words** (LOOK5). Every code span on the window wraps at its spaces and never inside a flag, so `--no-keep` no longer splits as `--no-` / `keep` on a narrow settings card; the machine log's terminal command renders as code too.
- **Words written to a session that has stopped go on in the same conversation** (MSG1b, MSG1d, D137). Write to a parked or ended driven session and the next look resumes the agent's own conversation with your words, in the same row, on both doors; words written while a session winds up wait for it rather than being refused. Where a session can never take words (a teammate's, an intake, one stood down, an earlier session of a quest), the box says why and nothing is sent.
- **The install updates when its work allows** (UPDATE1, D139). `publish:desktop --stage` puts a checked build beside the running install; the desktop starts nothing new, installs it once no session's turn is running, and starts again, saying so once. A failed swap puts the old build back. *Update now*, *Not now* and `daoris update` choose when. The first install carrying this is a publish in place.
- **Right-click opens Daoris's own menu** (CTX1, D138). A session, a quest, an ask, a repository, a plugin or a document offers the acts its ⋯ already has; selected words offer copy, *Search Daoris for it* and *Ask Daoris about it*; a link offers open and copy. Text fields and the in-app browser keep the engine's menu, and the title bar opens the window's menu.
- **A chat that took a quest keeps that work's record** (CHATTAKE1). Its record is marked as having taken a quest, so *Delete…* is no longer offered for it.
- **Every session takes words, and the box says how they reach it** (MSG1f, MSG1c, MSG1e, D137). A running session hears them at its next step or its turn's end; a parked or ended one, a chat among them, goes on in its own conversation; where a session can never take words, a line says why. `daoris session say <id> "…"` is the terminal's door, and words said while no Daoris ran are taken up at the next start.
- **What Daoris says is in your language** (LANG1a, LANG1b, D142). Daoris's lines on a session's record are worded by the window in English or 中文; an agent's or your own words are shown as written; a record from before says *shown as recorded*.
- **A session language for the work** (LANG1c, D142). Set per repository or workspace (`daoris place language`, a repository's page, Settings → Workspace, or Ask Daoris), it asks driven sessions to write their questions and closing notes to you in that language; the window's own language stays yours, and chats answer in whatever language you write.
- **A page's content takes its pane's width** (LAYOUT11, D141). A quest's body, a plugin's detail and every other block wrap at the pane's edge rather than a fixed column, which in 中文 had held half the words.
- **The plugins page is a catalogue, and each plugin has its icon** (PLUGUI2, D140). Installed, Daoris's own and available plugins, each with an icon its manifest names or a generated monogram; boxes that ask once draw on their own sunken surface (LOOK6).
- **Settings says which account the next start takes, and why** (TOOL6e). Each workspace's accounts name the next pick and the step that chose it, what holds each other account, and when a cool-off ended.
- **A park's go-aheads are answered on its page, in one press** (KNOWUSE1a2, D135). Approving or refusing one there also answers the park, and the same session goes on.
- **A quest's page shows what you required and takes your yes** (DRIFT1d2, D133). Each requirement with the words it quotes and how the done answered it; a held departure takes *Accept the departure*, and Ask Daoris can propose it.
- **`daoris trace <commit|session|quest>` reads a change back to its ask** (TRACE1, D143), and **a session's page shows what it was handed**, section by section, with what each bound left out (CONTEXT1). Neither changes anything.
- **Settings → Driver shows the install's update** (UPDATE1b): what is staged, the drain, the last swap and the three words.
- **`daoris agent list` says the next start beneath each list** (TOOL6f): the walk's steps, each account cooling and until when, and where the screen names the account the next start takes.
- **Settings → Driver keeps the last update after the banner is dismissed** (UPDATE1d), and Ask Daoris names the update's doors without proposing them (UPDATE1f).
- **An answered park reads as going on** on the map and in Ask Daoris's waiting count (ANSWER1e), and a refused delete of a chat that took a quest says so instead of `#` (CHATTAKE1c).
- **The title bar behaves as a window's does** (FRAME2): a double-click maximizes and restores, a click on a maximized window leaves it maximized, and only a drag restores and moves it.
- **A session that goes on with your words gets the files you sent with them** (MSG1d3), **words you send as a session ends survive a restart** (MSG1d4), and the line saying a stopped turn may have read what you added is in your language (MSG1c3).
- **The review opens in seconds, and says what it is doing while it loads** (REVIEW3, REVIEW4). It reads a session's changes in one git process instead of one per file (a 61-file review went from about a minute to a couple of seconds), shows its frame and a skeleton at once with what it is reading and for how long, waits long enough instead of timing out at thirty seconds, keeps a finished session's review for a second open, and words each refusal with what to do next. A renamed file now shows its rename, and a path outside ASCII its changes.
- **Words to a session go on with the account it ran on** (MSG1g). If that account is cooling, the words wait for it, and *Go on in a new session* (`daoris session go-on-new`) starts over on another account instead, without the conversation's context.
- **Done work can land itself** (LAND2a, LAND2b, D145). A branch rule may *Accept automatically* (自动采纳; `--auto-accept` at the terminal, or through Ask Daoris). Each door says that the rule's plugin then pushes and opens a pull request without asking, or warns that with no plugin nothing leaves the machine. A merge rule refuses it. Under the rule, a session whose quest is done lands at the next look exactly as the review's *Accept* would. A plugin that cannot land leaves the branch and names the hand-off. The landing records who accepted it, `person` or `auto`.
- **A landing tidies every session branch its work holds** (LAND3). It removes each session branch the landed work contains, keeping and naming one that a running session holds, that has uncommitted work, or that is checked out elsewhere. `daoris tree remove <session|branch> --force` removes a failed attempt's branch, and `trees clean` offers it.
- **`daoris git branches` lists what each repository holds** (GIT1a, GIT1c, D147): its line and branches by kind (the line, session branches, landed branches with their push standing, your own, and origin's), each with the git command that read it.
- **Words a cooling account holds say so** (MSG1g2, MSG1f2). The page says the words wait for the account's reset and offers *Go on in a new session*. *Start a conversation with these words* is one act that moves the words off the old record. The session list says *going on* for a record whose run is planned, and *Resumes later* with what holds its words.
- **How this came to be** (TRACE1b): a session's page and a quest's page fold out the ask, quest, sessions, the rules each was handed and where its work landed. This is the same reading as `daoris trace`, and a link it could not read is marked missing.
- **One piece of work, one branch and one pull request** (LAND2c, D149). When a chain's later step finishes, its work moves the chain's landed branch on by fast-forward instead of making a second branch, and a follow-up ask's quest that *follows* the chain joins it. The pull-request plugins (1.1.0) push to the pull request that is still open and never open a second one. A branch whose pull request already merged is refused, and nothing moves.
- **An ask's page shows what a pause or an abandon reaches** (PAUSE1h): each of its quests with its state and why it sits, the questions its sessions asked other repositories, and those sessions as doors into Sessions.
- **Daoris no longer signs your accounts out, and says when one is** (TOOL6g). It asks an account's status one question at a time (shared with the terminal), never while a session runs on it, never at each look, and never your own sign-in unless you press refresh. A start held on accounts that are not signed in names each one and how to sign it in, in both languages, and `daoris agent list` shows Claude Code's accounts once, not once per way of running it.
- **A squash-merged pull request's branches are tidied on its plugin's word** (PLUGHOOK1a, D148). Where git sees no ancestor after a squash, the landing's tidy and the clean-up ask the branch's plugin, and remove the session branches only where git confirms the pull request's merge commit on the line. The Azure DevOps plugin (1.2.0) answers through `az`.
- **The shared doctrine says how often to verify** (CANON10): the checks a change can reach while working, the whole set once at the boundary, and after a fix only what failed.
- **What needs you leads Overview** (UX6c, D150): what is holding work, what waits for your word and what is ready for you, the longest waiting first, with go-aheads, departures and work to review among them. A row settles what one press can (*Publish to …*, *Try again*, *Accept the departure*) and asks once where a press would widen what Daoris may do; no row starts anything by itself.
- **A view you come back to opens on what is still live** (UX6b): a closed or deleted item you had chosen is no longer reopened, the side bar off Sessions follows only a session that is running or waiting on you, and a long note in the timeline folds to four lines with *Show all*.
- **`daoris tree state` asks a landed branch's plugin again** (PLUGHOOK1c), and bringing a repository up to date asks after its fetch; the clean-up, `trees land --plan`, `git branches` and `trace` say what the plugin last answered about the branch's pull request, or why nothing was asked.
- **Publishing the desktop app refuses a tree the full gates have not passed** (GATE3): `node tools/merge-branch.mjs --full` runs them, and `--force-ungated` publishes anyway, saying so.
- **A plugin declares the tools it runs** (PLUGTOOL1a, D150): `tools` in `plugin.json` names each one, the version it needs and why, with up to four readiness checks; `daoris plugin try` checks each before the handshake, and `daoris plugin list` names them. A malformed entry is shown, never a refusal of the plugin.
- **A repository's setup is on its own page** (UX6f, D150): Details and Setup tabs, with driving, line and landing, session language and standing answer, and reading and writing across, each section folded to one line when it holds Daoris's defaults. Settings keeps each workspace's default and a door to each repository that sets its own.
- **A workspace has its own page, and Settings is the machine's and yours** (UX6g, D150): Repositories groups by workspace; a workspace's page holds its repositories and accounts, its branches' clean-up and bring up to date, and its defaults, remote and rules. Settings → Workspace and Settings → Permissions are retired, and every door to them leads to the new pages.
- **Agents is a place, with one account list per agent** (UX6e, D150): each account's last known state and when it was read, its acts on its row, and how accounts are used, workspaces, ways in and what the agent may do folded beneath. Opening it asks no account; *Read again* reads one agent's. Settings → Agents is retired.
- **Daoris reads an account only when you ask** (ROSTER1): not at start, not at a look, not when a view opens. Each account keeps its last reading and when it was read across a restart, *Read again* reads one agent or one account, and changing a default or removing an account reads nothing.
- **A start refused for its sign-in no longer parks the work** (ROSTER1b): the account is marked signed out and the next start goes to another, the refusal never counts as a failure of the quest, and the record says which account needs signing in.
- **Every agent Daoris supports is on the Agents list** (AGENTS2), with *Install* where it is missing, including Codex and DeepSeek Harness (DeepSeek's own agent, on the protocol door).
- **An account is named by you, and signing in reaches the account you meant** (ACCT1, ACCT2, D125): a new account's id is `acct-` and eight hex characters, never reused, and its name is yours (`daoris agent account rename`), kept by every list, default, reading and record. A sign-in reaches an account already here or is refused before anything starts, joins the rotation lists you name in the same step (`--join`), and an account in no list says so.
- **A menu bar like an IDE's** (UX7a, D152): Workspace, Edit, View, Go, Run, Terminal and Help, from one table that the palette, the keys and Help → *Keyboard shortcuts* also read. Alt or F10 reaches it, Alt and a letter opens a menu, and Run's and Edit's acts are enabled exactly when the page offers them.
- **A quest has a short title** (SESSUX1j, D126): its publisher's, at most 40 characters, from the intake, `quest_publish`, the HTTP doors or the composer; otherwise one read from its own words, a ticket key such as `TK-2203` leading. Lists, heads, session names and a landing's branch use it.
- **A quest's head and a session's lead with what matters** (UX7c, D152): the state, the title, and one line of facts; ids and the rest fold into *Details*, and no title is said twice.
- **This workspace's agents get a knowledge server that starts** (ORIENT1c) and an index of where things are (ORIENT1, `docs/index/`), kept fresh at every merge.
- **Managed tools download, verify and lay out** (TOOLS4, D121). `daoris tool download|update|delete|locations|look` and `use <tool> managed` fetch a version from the resource list, check its size and SHA-256 at each address, unpack it whole and record it; a refusal names its check and leaves nothing behind. Starting a managed tool is next.
- **A plugin installs from its package** (PLUGDIST1a, D120). `daoris plugin install <file.nupkg>` reads a Daoris plugin package offline, refuses one that is not of the type, carries dependencies, or names a path outside its folder, and records where it came from.
- **Search finds what a long document says past its start** (SEM3, D123). The semantic tier embeds every part of an entry in pieces the deployment's window bounds (`DAORIS_EMBED_WINDOW`, default 2000), where it had cut each entry at its first 2,000 characters; a hit still names an entry once, and a refresh says how many entries were split.
- **The service reads the records a repository declares** (DOC5, D122), and this repository declares its own (DOC4): the decisions, fixes and archive at the paths `daoris.json`'s `documents` names, the router as a document, and a declared path judged where it lands rather than as spelled (DOC3a).
- **Every program Daoris starts is the tool you chose** (TOOLS5, D121). Daoris's own git, a hook's first word, a pin's npm, the tree guard's node and the terminal's shells start as the files the tools resolve, and every session, chat, hook, plugin and terminal is handed the tools' folders first on its `PATH`; a tool whose chosen way cannot run refuses rather than falling back to whatever `PATH` holds.
- **Search and Convergence are on the frame** (FRAME1f, D118). Search's list is the box, *each repository's own only* and the hits; the chosen entry is read in the main area. Convergence's list is the similarity and the findings; the chosen finding is read with each entry whole under the service's sentence. The reader drawer is gone, and the chosen item and the filters are remembered.
- **Settings → Tools** (TOOLS7, D121). Each tool Daoris runs has a card: why Daoris needs it, how it is run (the system's, a managed version, or a file you name), the file and the version it answers. Managed versions download with their console and a stop on the card, a switch of git first says what the two gits read differently, and resource locations are listed, added and looked at.
- **A driven session looks before it asks you** (WSSETUP9, D124). It reads the quest and its files, its repository's documents, code and history, and the workspace's knowledge first; what they settle it decides, a reading they lean to it takes and says, and it stops only for a sign-in, a go-ahead outside its repository or on a live system, or a preference nothing records. Every stop is now counted (WSSETUP11): the machine log records a park and each turn's tokens and calls, and the usage report shows parks per week by workspace and what each set-up cost.
- **A repository that has not adopted is searchable by its README** (WSSETUP8, D124), split at its headings, until it adopts; nothing is written into it.
- **A refresh says what it embedded** (SEM3b), and Settings → AI names `DAORIS_EMBED_WINDOW`. **Saving a declaration keeps what the repository uses** (MANAGE1): Repositories → Manage no longer erased its `uses` from the registry.
- **A repository is set up for agents by its own session** (LAYOUT7 as D124 amends it). `daoris-driver setup <repository> [--plan]` reads the repository's line as git objects (its layout, instruction files, tiers and rooms), says every reason it would refuse at once, and publishes one set-up quest as your ask: the doctrine tool's version checked first, the doctrine taken up, the knowledge a neighbour needs written (what it owns, its contracts and data, the computations others depend on, each with its place in the code), the brief, documents and safe work, in the repository's own tree and never pushed. The session is allowed exactly the `daoris` verbs it needs. The family rehearsal sets a repository up end to end (LAYOUT7a).
- **Sessions are listed by what they wait on** (SESSUX1c, D126): Waiting on you, To review, Working, Resumes later and Ended, with *Group by repository* in the list's ⋯, and the badge counts a parked quest. **Your stop holds its quest** (SESSUX1b, SESSUX1b2): it is not planned again until you press *Try again*, also `daoris quest retry --session` and Ask Daoris's `retry`.
- **The doctrine says a session pays for what it reads** (SESSOPT1a, D127): a backlog row, a router row and an archive outcome each take a short shape and point to their detail, and `verify` reports any that run over (SESSOPT1b).
- **Pause, resume and abandon an ask from its page** (PAUSE1d, PAUSE1e, D132): *Pause…* stops an ask's or a quest's work and keeps its place; *Abandon…* lists what would go and what stays, and with your reason declines its quests, discards only trees whose commits exist nowhere else, archives its sessions and shows *What went* with the command that brings a branch back; also `daoris ask abandon` and `quest abandon`. **A session's closing note keeps what needs you apart** (KNOWUSE1c, KNOWUSE1d, D135): *Needs you* holds only go-aheads, sign-ins and preferences; every reading names its ticket line, document line or code path; and your words quoted second-hand count only as someone's reading.
- **What you tell a working session reaches it at its next step** (STEER1, D136): on Claude Code's protocol door your words are handed over at once and read before its next model call, shown in the conversation as soon as you send them; other doors hold them to the turn's end and say so. **A go-ahead is asked once** (KNOWUSE1a, D135): a session asks for an act through one tool, a second request for the same act joins the first, and every session on the ask is handed your answer; answer on the ask's *Go-aheads* or with `daoris ask go-ahead`. **A standing answer per repository** (KNOWUSE1b): `daoris place standing <repo> "…"`, the repository's page or Ask Daoris keep one answer on this machine that every session there is handed.
- **An ask's work can be paused and resumed** (PAUSE1b, PAUSE1c, D132): `daoris ask pause|--resume <id>` and `quest pause|resume <id>` stop what it runs as your own stop and keep each quest's place, tree and strikes, and a paused quest says so before any other reason; a decline that applies only while a quest is open never overrides a teammate's take.
- **A quest's requirements are your words, and a done answers each** (DRIFT1c, DRIFT1d, D133): a quest from an ask carries requirements, each your words quoted with its check, and words you never said are refused; a session is handed them, a done must say for each whether it was met or departed from (with your words), and a departure holds the next step until `daoris quest accept`. **A conversation that served no quest can be deleted** (SESSUX1f, D126), from its header or row, asking once. **`daoris session list`** (SESSUX1g) lists sessions by group and stops, finishes, declines, archives or deletes one from a terminal.
- **Settings → Agents sets how your accounts are used** (TOOL4g, D130): each account's cool-off with *Try now*, its running sessions and what its agent last said; the machine's list and each workspace's own, with *Use accounts*, *Keep for conversations*, *Switch before the limit* and *Near at*; Settings → Driver sets the cool-off, and a quest waiting for an account says so. **Every session on an ask is handed your words** (DRIFT1b, DRIFT1a2, D133): beneath its quest, newest last, whatever account it starts on; a message you type into a running session is kept on its ask too. **An answered session reads as going on** (ANSWER1c): it moves to *Working* as *answered*, its card shows your answer, and the badge stops counting it.
- **Answering a session that asked you continues it** (ANSWER1b, D131): the session keeps your answer and, at the driver's next look, its own conversation resumes with your words, one row going on, on the same account and tree. **Everything you say on an ask is kept on the ask** (DRIFT1a, D133): its sentence, each answer and each message to a running session, verbatim, with when and to which session, in the ask's `words`.
- **What each account has left is read from its agent** (TOOL6c, D130): Claude Code's own report of each window's use and reset, on both doors, is kept per account; an account its agent says is near its limit is passed before it cuts a session off, the weekly pace ranks the rest, and `daoris agent list` and `profile use` show each account's last reading and its age. **An answer says why it starts a new session** (ANSWER1, D131): where the agent's own conversation can be resumed on the same account and tree, the answered session goes on; until the service keeps an answered park open (ANSWER1b), the new session's note names the reason.
- **Your accounts are used toward the most work** (TOOL6b, D130): by default each start goes to the listed account running the fewest of Daoris's sessions, then one whose weekly reset is within a day, then the one started least recently, so sessions running at once spread over your accounts and one limit cuts off fewer of them; `use order` keeps the one-by-one walk, and each start's first line says which step chose its account. **What needs you holds a parked quest** (SESSUX1i, D126): a quest parked on its failed sessions shows on Overview with a door to its page, and its park is said once. **The knowledge index is read on demand** (WSSETUP14a, D128, D129): `sync` writes `INDEX.md` beside the doctrine with the knowledge and skill tables, and the always-loaded region keeps the rules and a pointer to it, so a repository's knowledge no longer crowds out its rules.
- **How each account list is used is yours to set** (TOOL6a, D130): `daoris agent account use <agent> [goal|order] [--keep <account>|--no-keep] [--early on|off] [--near <percent>] [--workspace W]` keeps, per machine or per workspace, whether its accounts are used toward the most work or in your order, an account kept for conversations, and switching before a limit; `daoris agent list` shows them, and a default or a kept account outside its list is refused. **A Codex limit is read, and a weekday reset** (ACPDATA1, TOOL4k, D125): the protocol door keeps the sentence a refusal carries, so Codex's *usage limit* cools its account, and *resets Mon 12:00am* is read.
- **Every act on a session is where the session is** (SESSUX1d, D126): Sessions has a pinned page header with the session's primary act, *Stop…* (asking once) and ⋯, and a row's ⋯ offers the same acts, *Open folder* and *Open a terminal here* among them; the quest page's *Try again* also releases a stop. **A limit that resets later today is read as tomorrow's when its hour has passed** (D125 fix): an agent that says *resets 4pm* at 4:12pm keeps that account cooling until tomorrow, instead of two minutes.
- **A limit moves the next start to your next ready account** (TOOL4f, D125): a start whose default account is cooling runs on the next ready account of your order, and its record says which account it moved from; a carry-on is handed the cut-off session's last plan and last words. **Ended sessions are archived from the list** (SESSUX1e, D126): *Archive* on a row, and *Show archived* and *Archive what ended…* in the list's ⋯.
- **Your account order is kept, and set from a terminal** (TOOL4e, D125): `daoris agent account order|ready`, `daoris settings cooloff <minutes>`, and `daoris agent list` shows each cool-off; a sign-in or a key ends that account's cool-off.
- **An account limit no longer parks your work** (TOOL4a, TOOL4c, TOOL4d, D125). When an agent says its account hit a limit, that account cools off until the reset it named; the refused session is marked with the limit and is not a strike, and new starts on that account wait, said once, instead of being refused into a parked quest.
- **A whole workspace is set up one repository at a time** (WSSETUP6, D124): `daoris-driver setup --workspace <name>` orders the repositories by what other work touches, publishes one set-up at a time, and pauses after a pilot of two until you resume.
- **A plugin is switched on and off by 启用 / 停用** (NAME2, D116), a page header's line wraps whole, and *lane* is 泳道.
- **Daoris's sessions find the install's doctrine tool, and a repository registers itself once its set-up lands** (WSSETUP3, WSSETUP5, D124). Every program Daoris starts has the install's `app/bin/` first on its PATH, so a set-up session runs `daoris` by name; and after Daoris moves a repository's line (a merge landing, *Bring up to date*), once at start, or on `daoris repository register`, the driver reads `daoris.json` from the line and registers the repository as `connect` would, for its checkout, saying any refusal on the repository's row.
- **The install carries its doctrine tool** (WSSETUP2, D124): the CLI as the release packs it, in `app/cli/`, with `daoris` launchers for Command Prompt, PowerShell and Git Bash in `app/bin/`. **An older tool never rewrites a newer lock** (WSSETUP4): `sync` and `upstream` refuse a lock written by a newer canon, naming the version to run, and `status` says so instead of offering a downgrade.
- **The monitor and a detached session are on the frame** (FRAME1h, D118): the monitor's rail is a list that closes to a strip and is never hidden, and a detached window's console is the output panel, resized and hidden like the main window's.
- **Agents are told to look before they ask** (WSSETUP10, D124). The canon's `autonomous-development` says a question the task's own material, the repository's documents, code and history, or a neighbour's documents can settle is the agent's to settle, with its evidence kept; only what no source holds and only the person can give reaches them mid-run.
- **Settings is on the frame** (FRAME1g, D118). Its domains are its list, which closes to a strip like every other list rather than stacking above the domain on a narrow window, and each domain opens at its top.
- **A repository says where each kind of document lives** (DOC3, D122). `daoris.json`'s `documents` maps a role (the decisions, the backlog, the archive, the changelog, and the rest) to its path, and `sync` writes a *Where things are* table every agent reads, so a session stops searching for where something is written.
- **Shenora 0.19 and Lyntai 3.5.3** (SHEN2, LYN1). The window is on the desktop kit's 0.19; the service is on the model library's 3.5.3, with no change to what it answers.
- **A plugin's landing waits as long as the plugin may, and the rest of the night's leftovers** (LEFT3).
  Accepting into a plugin's pull request, and handing a branch to one, wait up to six minutes rather than
  thirty seconds. Ask Daoris's *Bring up to date* card says on the card what it could not fetch and what it
  left apart. `daoris agent account default <agent> --clear [--workspace <name>]` clears a default from a
  terminal, as the screen does. The usage report counts previews opened, and the landing record keeps
  each repository's newest fifty traces of gone branches.
- **The window says when the driver is up, and a landed session says where its work went** (LOOK2). Right after a start the status bar reads *starting* until the driver is ready, and every screen that asked too early asks again, so Settings no longer shows *no repository* for a moment that lasted. The session list names where a landed session's work went instead of a tree that is gone, and choosing a workspace default on the Agents screen says what sessions there will run as.
- **A plugin can push the branch and open the pull request** (WSR4, D100). A branch landing rule may
  name an installed plugin (`daoris place landing … branch <pattern> --plugin <id>`, or the *who
  pushes it* chooser in Settings → Workspace → *How work lands*). Once accepting has made the branch,
  the plugin is told it on the new `work/land` point, pushes it and opens the pull request for its
  platform, and answers with the pull request's address, which the review offers as a link and
  `trees land` prints. Nothing pushes unless a rule names a plugin; Daoris itself still never pushes. A
  plugin that is missing, off or lands nothing is refused when the rule is set and again at the press,
  before anything is made. One that fails once the branch is made leaves the branch, and the sentence
  says how to push it by hand. Two example plugins are tracked, inert until installed and named:
  `examples/plugins/github-pull-request` (`gh`) and `examples/plugins/azure-devops-pull-request`
  (`az repos`).
- **A kit to make a plugin with** (PLUG8, D101). `daoris plugin new <id> --point <point>…`,
  or *Make a plugin* in Settings → Plugins, writes a plugin's folder into one you name: a manifest, a
  wire script already answering each point in the right shape, a README carrying the wire and the rules,
  and a wire test that needs nothing of Daoris's, so `node --test` is a plugins repository's whole gate.
  It refuses a folder that holds anything, and installs nothing. `daoris plugin try <folder|id>`,
  or **Try** beside each plugin that speaks, starts a plugin as the driver would, sends the driver's own
  frames, and says each check in its own sentence: a wrong answer, a silent plugin, a crash, a stray
  line on stdout, a plugin that stays after shutdown. The sample frames name no repository, so a
  plugin that pushes first pushes nothing. `daoris plugin new|try` say where the kit is. A JSON line on
  a plugin's stdout that is not a frame no longer ends its wire.
- **`daoris tree land <session>`** accepts a session's work from a terminal, as the review's
  Accept does, by the workspace's rule; `--plan` says where it would go. A tidied landing no longer
  also says its tree is still there.
- **Session branches are cleaned up once their work lands** (WSR3, D88). They piled up: one repository
  had sixteen empty ones. A branch's work counts as landed when a branch of the person's holds every
  commit: the line, a feature branch, or one they pushed. Settings → Workspace → *Session branches*
  lists every session branch with what it holds, and one press removes those that hold nothing or
  whose work has landed, with their trees. Work nothing of the person's holds, uncommitted work, and a
  tree a session still uses are kept, and Projects names a repository whose branches hold such work.
  `daoris tree clean` is the same list from a terminal, and `--yes` is the press. A landing
  rule can say *tidy*, so the tree and branch go as soon as the work lands. A tree whose work is on a
  feature branch is now removed without `--force`.
- **How work lands is a workspace's rule** (WSR1, D87). Accepting a session's work merged it into
  the line on this machine, which skips a team's review. A workspace, or one repository, can now say
  **branch** with a pattern such as `feature/{quest}-{slug}`. Accepting then puts the work on that new
  branch, from the session's branch, with nothing merged and no checkout touched, for the person to push
  and open a pull request from. The review says where a press sends the work before it is pressed. A
  session whose work goes through review is told not to merge or push it. Set it with `daoris driver
  landing` or Settings → Workspace → *How work lands*. Daoris never pushes; that form is a plugin's
  (WSR4, above).
- **A repository's line can be set** (WSR2, D86). The branch its work grows from and lands on was
  only git's guess (`origin/HEAD`, else `main`, else `master`). A person now sets it per repository or
  as a workspace's default, with `daoris place line` or Settings → Workspace → *Lines*, and a
  repository's own setting wins. A session's tree, the merge, a tree's removal, sync's feed and a
  chain's next step all read it from one place. Projects shows each repository's line and what said
  so. A line only the remote has is grown from `origin/`, and one that is nowhere is refused, naming
  the verb that changes it.
- **Two conversations in one repository no longer break the driver.** A conversation in a checkout
  beside another in its own tree (D51) made every tick fail on a duplicate key, starting nothing
  until one ended.
- **Scrollbars follow the theme.** A scrollbar is painted by the browser, and with no
  `color-scheme` it stayed light down a dark drawer. The page now declares both schemes, and the
  bar wears the line token.
- **"Send it back as a quest" opens the composer again.** The review's door switched the window to
  Quests and opened nothing, because the composer consumed the draft during render and lost it to
  the parent's clear. The palette's *start a session* and *review* reached Sessions the same
  way. Both are now consumed once, by identity.

### The remote

- **Team mode: the same host, fed by the desktop.** The remote is a deployment of the existing HTTP
  host in **shared mode** (`DAORIS_MODE=shared`), not a second implementation — every route gated by
  **per-person per-machine minted keys** (`keys mint|list|revoke` on the binary; stored as a hash with
  a short non-secret audit prefix, shown once, expiring by default). It serves no page and answers no
  machine path, and a host asked to bind beyond loopback without shared mode refuses to start.
- **The quest lock is code.** A quest's transition table is enforced in the store itself — `Taken` only
  from `Open`, closed quests immovable — and the same table is replayed wherever a quest's history is,
  on every machine and at the remote. The same hardening runs in local mode.
- **A quest is its history, and the remote is where histories meet** (D68). Every verb — publish,
  take, done, decline — commits on the machine where it was made and always succeeds there, whether
  or not a remote is wired, reachable or down. Quest ids are twelve hex characters. The desktop's
  sync rides the driver tick. It feeds registrations and opted-in knowledge content **up**, and
  mirrors teammates' registrations **down**. **Session records travel both ways by cursor**: each is
  sent when it changes, and every machine sees the team's records, read-only and keyed by origin. A
  teammate's session is never this machine's lock. For quests it runs
  **fetch, rebase, push**: the remote orders what it accepts, the first push wins, and a move that
  lost is kept on the quest as a **conflict** rather than dropped. **A take claims by push** (D69).
  A take on a shared quest waits for the remote's answer, so a take that lost stands down before any
  work. Offline, the take stands unconfirmed, and a session whose take later loses is stopped by its
  own machine's driver. A quest leaves a machine only when its receiver is joined. What may leave a machine at all is two manifest declarations — **join**
  and **share knowledge** — and silence means local. Roots, transcripts and a file's bytes have no
  field in anything fed.
- **Proven by a two-machine rehearsal.** The family rehearsal grows a remote phase with a shared host
  and two simulated machines. A quest published on one is driven to done on the other and the closure
  crosses back. A machine that sees a quest already taken leaves it alone. When both machines take one
  quest online, the second stands down before any work. When both take it offline, the second's take
  is kept as a conflict everywhere. A session that took offline and lost is stopped before it lands
  anything. Verbs made while the remote is down are pushed when it returns. Knowledge crosses only where declared, keys are refused without
  being echoed, and the remote store is scanned to hold no machine path — no model in the gate.
  A two-workspace phase joins it: two circles on one machine, a search answering from one while the
  other holds the same lesson word for word, and a quest across the boundary refused with both sides
  named.

### Workspaces

- **The workspace is the unit of sharing.** Knowledge search, convergence, the registry, quests and
  session records all answer within one workspace and never across one — so a machine can hold a game
  family and a work family without either seeing the other. A machine that never names one runs exactly
  as before: everything lands in `default`, silently.
- **Membership is wiring, like a git remote — never a tracked declaration.** `daoris repository connect
  --workspace <name>` records it in this machine's registry and **writes nothing into the repository**,
  so a fork, a mirror and a second machine may each wire the same repository differently. Omitting the
  flag preserves whatever wiring already existed, because an ordinary `connect` runs on every sync tick
  and must not re-point anything; the command reports back the workspace that actually took.
- **A quest does not cross workspaces**, and the refusal names both sides, both circles, and the two
  things a person can do about it — re-wire one of them, or carry the request across by hand.
  Addressability offers only the asker's own circle.
- **A session's answers default to its own circle.** The MCP tools take an optional `workspace`; with
  none, the scope is the workspace of the repository the session is running in, resolved from the
  registry by path — an agent never has to know wiring that is not in its tree. Every answer says which
  scope ran, including when it spanned every workspace, and `all` is the spelled way to ask for that.
- **Nothing a feed claims decides where it lands.** Fed entries and fed session records take the
  *receiving* deployment's wiring, because a feed that could name its own workspace could write itself
  into someone else's.
- **One shared deployment serves one workspace**, and says which (`DAORIS_WORKSPACE`): every row it
  takes lands in that circle, and a registration declaring another is refused in a sentence naming
  both sides. A local host, which holds every circle the machine wired, refuses the variable outright
  rather than ignoring it. The machine's remotes became a **map** — `remotes.json` under the home, one
  deployment per workspace — with the sync running once per circle and the quest relay resolving by
  the quest's own workspace. A circle with no entry syncs nowhere, silently, which is what every
  machine does until someone says otherwise.
- **`daoris remote list|add|remove` and `status --machine`,** plus the desktop's new **Machine** view
  over the same file. Both are editors; the file is the truth, so hand-editing keeps working. A key is
  never printed back — only the audit prefix the deployment's own `keys list` shows — and the
  `remote` verbs are management commands that speak to nothing at all.
- **A feed carries the commit it speaks for.** Two checkouts of one repository are two points in its
  history, and wholesale replacement between them was a flapping generator: each tick, whichever fed
  last overwrote the other. Now the driver stamps `{ commit, committedAt, branch }` from git, a
  deployment takes knowledge **only from the repository's declared canonical line**, and a feed older
  than what it holds is refused. Deletion stays correct for free — an entry absent from the newest
  canonical view is one the repository deleted — and `/api/repositories` answers the commit each copy
  stands on, shown on Projects, because an index is a claim about a commit and staleness someone can
  see beats freshness they must assume.
- **Ancestry decides where git can say.** Before it feeds, the driver asks the deployment which commit
  it holds and asks git how its own commit stands to it. A descendant feeds with that commit as its
  base, and the deployment takes it as a fast-forward whatever its clock says. If another machine
  fed in between, the feed is refused as *moved*. A checkout that is behind, or has not fetched the
  held commit, feeds nothing and says whether a pull or a fetch would fix it. Commit time decides
  only for diverged histories.
- **The same commit is one reading.** A deployment hashes what it would store. The same commit with
  the same content is already held; read differently, the first reading stands and the second
  machine hears why, instead of the two replacing each other on every tick. And only a clean
  checkout feeds, because a feed speaks for a commit and work in flight is not yet that commit's.
- **A declaration is ordered the same way** (SYNC5b). A registration names the commit its manifest
  stands on, and a shared deployment orders it like knowledge. Before, the last machine to register
  won, so a checkout that was behind put its older declaration back on every tick. The first
  registration is taken from any line. After that, only the line the declaration calls canonical is
  taken, and a manifest with uncommitted changes names no commit and does not replace one that did.
- **Teammates' repositories stay current, and a retire travels.** The desktop used to copy a
  teammate's registration once and never again, and a retire reached no other machine. Now each pass
  rewrites a copy whose declaration changed, and removes a copy the circle no longer lists. A joined
  checkout that leaves a circle owes that circle a retire: removed, moved to another circle, or no
  longer joined. The store records the retire when the row changes, and the next pass carries it.
- **Sync when asked, and see where a circle stands** (SYNC6a). `daoris remote sync` runs the tick's
  own pass now, for every circle with a remote or the one `--workspace` names. `daoris remote sync
  status` prints where each circle stands on this machine: operations not yet pushed, quests left
  behind, quests in conflict, and when it last reached its remote. A pass that could not reach the
  remote keeps that time and names the wall as the last try. The status reads the machine's own
  host and never contacts the remote.
- **The status bar shows where a circle stands** (SYNC6b). A wired circle's remote item becomes a
  control: ↑ for work waiting to go up, ↓ for quests left behind, ⚠ for quests in conflict, `synced`
  when level, and `unreachable` when the last try hit a wall. Pressing it shows when the circle last
  synced, the wall in the host's own words, and the quests in conflict, each of which opens in its
  drawer. The desktop adds *Sync now*, the same pass `daoris remote sync` runs. A browser on this
  machine reads the same standing and has no *Sync now*. A quest's drawer now shows each move that
  lost the race to the remote, with that session's note.
- **Every wired circle syncs, and a wall no longer hides itself.** A circle where nothing on this
  machine is joined still gets its pass, so the team's repositories and quests come down to a
  machine that has only asks to make. When the feed hits a wall, the quest pass still runs, and that
  is where the try is recorded, so the status bar can no longer say `synced` while the sync is
  failing.
- **A conflict can be dismissed, everywhere** (SYNC6c). The quest's drawer has *Dismiss* beside each
  move that lost the race, and `daoris remote sync dismiss <quest>` dismisses every one a quest
  carries. A dismissal is an operation like a take, so the next pass carries it and every machine
  stops showing the conflict. It moves no status, and two people dismissing one conflict make one
  dismissal.
- **A refusal can be information.** A stale or branch feed is the rules working, not a fault, so it is
  flagged as such on the wire and the sync reports it as news rather than as a wall. Records and
  quests still travel from any checkout; only knowledge waits for the canonical line. A checkout git
  cannot answer for feeds no knowledge, and the machine that holds it says so itself.

### The working surface

- **A session's console, live.** The driver already captured every session's output to a transcript;
  that capture now tees into a bounded window the desktop streams to the session drawer as it
  happens — verbatim, never translated, and desktop-only: output is transcript-class material and has
  no HTTP route at all, so a browser over a keyed remote sees the record and never the stream. The
  window states what it dropped rather than showing two halves of a log as though they joined, and
  the transcript on the driving machine still holds everything.
- **A conversation is a session.** A person can open a chat with an agent in any repository: the same
  record the driver uses, the same observed lifecycle, and the same one-session-per-repository lock —
  because two agents in one working tree corrupt it regardless of who is typing, and the refusal names
  what holds it. A chat serves no quest by default; it may take one mid-conversation through its own
  connector, or end by publishing the work that came up, which is how work that was not yet an ask
  becomes one without anybody editing across. Ending it is two different verbs: finishing lets the
  harness wind up, stopping cuts it off, and the record says which happened.
- **The harness is the chat.** Daoris pipes the person's lines in and streams the session's out, and
  makes no model calls at all: which model answers is that repository's own harness configuration.
  The adapter seam grew one honest capability — an adapter that has not been wired for turn-taking
  says so rather than spawning something that will never answer.
- **Two doors, one conversation.** The desktop has a chat drawer over the live console; a machine with
  no screen has `daoris chat --repository <name>`, where stdin is the person and stdout is the
  session. Same runner, same lock, same record — what stays desktop-only is the *stream*, not the
  capability.
- **Daoris manages the harnesses, and never a credential.** It finds the agent tools on the machine,
  reports their versions, and installs or updates them **through their own official mechanisms, only
  when asked** — never automatically and never mid-session, because a tool that changed between two
  runs nobody diffed is a gate that stopped meaning anything.
- **One harness, many accounts — as named profiles.** A harness holds one login per configuration
  home, so switching accounts used to mean logging in again. Now an account is a named, isolated
  configuration directory whose *location* Daoris owns, selected at spawn through the environment
  variable each harness already has for exactly this. Choose one per machine, one per workspace — a
  work account for the work circle, a personal one at home — or one for a single conversation.
  **Daoris never sees, stores, or copies a credential**: logging in runs the harness's own flow inside
  that directory, and what it obtains stays in the harness's own store under your OS account. What
  Daoris keeps is a directory and a name.
- **A record says which tool and which account did the work.** Every session now carries the harness
  version observed at spawn and the profile it ran as — the same authorship instinct as stamping a
  release, applied to the tool that did the work. The version travels with the record; the account
  name stays on the machine that ran it, guarded like the transcript beside it.
- **A spawn that cannot work refuses before anything is recorded, naming the fix.** A harness that is
  not installed, or a profile nobody has signed into, holds the start with the sentence that says what
  to run — not a bare not-found. The quest stays open and nobody's, and doing what the sentence says
  releases it on the very next tick, with nothing restarted.
- **Two more commands, and both surfaces do the same thing.** `daoris agent list|install|update|
  login|profile …` and `daoris place list|drive|hold|resume|cap|adapter` set all of it from a
  terminal, because a server with no screen is still a machine; the desktop's roster edits the same
  files. Neither reaches a network.
- **Fixed: every refusal the desktop made reached you as a blank failure.** When the app could not do
  something — a remote missing half its pair, a declaration form pointed at a repository that has not
  adopted, a conversation asked for before the driver is up, an adapter it does not have — it had a
  sentence written for you, and you never saw one of them. Now you do, in your own language, and the
  driver's own wording travels word for word.
- **Fixed: `refresh` re-read the repositories but never the folder.** The root's subdirectories were
  listed once at startup, so a repository created afterwards was invisible to the index while being
  fully registered and quest-addressable — and the refresh reported success either way.

### The managed registry

- **The registry is the authority; being in a folder is not being a member.** The family used to be
  whatever a root folder happened to hold, and that failed the way scans fail: what a scan does not say
  governs as much as what it says, and nobody reviews a silence. Now it is an explicit list — name,
  workspace, declaration, and the checkout path, machine-locally. The index reads the registered paths,
  so a folder nobody added contributes nothing.
- **Two new commands, `retire` and `import`.** `daoris repository retire [name]` takes a repository off this
  machine's registry and **nothing else** — no file, no history, no doctrine — and says so; retiring
  something already retired is an answer, not a failure. `daoris repository import [folder]` is the old folder
  scan, demoted to a verb a person runs: safe to re-run, because it states no workspace and unstated
  wiring is preserved.
- **A store that has never been managed imports its root once, and says so.** Without it, a machine
  that had been running on `DAORIS_KNOWLEDGE_ROOT` would come up to an empty family after the upgrade —
  and an empty family is indistinguishable from a broken one. Once, because a second run would
  resurrect everything the person deliberately retired. A deployment that is fed rather than scanned
  imports nothing, by the same rule that keeps it off its own disk.
- **A registered checkout that vanished is named.** `refresh` reports it — moved, deleted, or
  registered from another machine — instead of quietly indexing nothing while the count still looks
  healthy. A registration with no path is not an absence: a teammate's mirrored row has no checkout
  here by construction.
- **The desktop manages the machine's repositories.** Projects gains add, re-wire, declaration and
  retire where a shell is attached — the shell supplies the folder (a browser may never learn a machine
  path) and the page registers through the ordinary loopback door. The two kinds of update are kept
  visibly apart: re-wiring edits one row here and touches no file; editing the declaration writes
  `daoris.json` in that repository and leaves the diff uncommitted for its own review. Adoption stays
  that repository's own act, shown as commands to run rather than a button. Doctrine stays unwritable.
- **The CLI's offline guarantee is now stated over a class, not a command.** `check`, `sync`,
  `upstream` and the rest are offline by construction; `connect`, `retire` and `import` are the opt-in
  management commands, and all three speak through one module — so the test still reads "exactly one
  file may touch the network, and nothing a doctrine command reaches may import it". `remote` joined
  the class and touches nothing at all: it edits a file under the profile, and a test walks its
  imports to keep it that way.

### Proven

- Daoris carries its own manifest and syncs core into its own `AGENTS.md` region and `.claude/`; a test
  asserts it stays clean.
- Adopted into **Lyntai** (a released .NET library): 4 collisions surfaced and resolved deliberately, a
  renamed twin found, 3 packs installed, its own 1337 tests still green — and the budget gate immediately
  caught a real 45% overage on first contact. Lyntai has since stepped back off the tool at its owner's
  request, keeping the synced files as local forks — the adoption remains the proof of the collision,
  twin and budget paths, and re-adoption is a decision that stays with that repository.
- The deployable service was driven live, not only tested: an unauthorized write answered 401,
  `daoris repository connect` registered through the real endpoint, the host was killed and restarted with the
  pushed registration and a taken quest both still served, and publishing to a non-adopter was refused
  naming who is addressable.
- **A deployment rehearsal** (`npm run rehearse:deploy`) that publishes the desktop shell to a folder
  and drives *that* — the artefact, not the checkout. The deployed window comes up with no help
  finding its service host, and a quest its own driver loop spawns is carried to done with the session
  transcript compared as bytes. Every other loop runs inside the workspace, where the workspace build
  and the console's own encoding hide exactly the defects the first real deployment found.
