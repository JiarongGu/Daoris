# Wave 4a, slice 1: the Host

> **History (2026-12-19).** The old design of the Host, the previous executable, replaced when the Host was rebuilt. Current truth: [note 46](46-thin-window.md#opening-and-quitting).

Historical design of the previous executable. [Note 46](46-thin-window.md#opening-and-quitting)
describes the current Host, lock, record and lifetime. [Note 51](51-surface.md#3-console)
describes the console. [Note 72](72-drivers.md) locates the shared Host library and the executable in Daoris.Drivers.

Purpose: one process that composes the units over one home, runs their bus, recovers what a crash left, and answers
presses from root’s seat and, anonymously, over a local pipe. It has no window of its own: `Daoris.Desktop`, a Shenora app (D7), runs its composition (`HostRuntime`) in process and shows the page, and `daoris-host serve` is the same composition headless. Ceiling 1,500 / 1,035 lines, the tests raised by the measured 35 of the desk's read tools and the reader's yes or no (one test that reads who holds each role with its mode, the declaration and the accounts through the desk's agent, sets whether changes are read and applies with a skipped step unmarked, its desk call shared with the tools' test). There is no old code to read; the harvests of
units 2, 5 and 6 hold what matters about recovery and root’s channel. `11-actors.md` holds who acts.

## Projects

`src/Daoris.Host` (an executable, `daoris-host`) and `tests/Daoris.Host.Tests`. Host references every unit; nothing
references Host.

## The home

`DAORIS_HOME`, else `%LOCALAPPDATA%\Daoris`. A clean start (D4): nothing is read from the old install's home. Inside:
`actors/` (the Kernel's record of every actor), `bus/` (the bus's journal, the due times of its requests and timers, and its subscribers'
cursors), `host.lock` (one host per home, held for its life, naming the holder), each unit's folder (`agents/`, `copies/`, `work/`, `delivery/`,
`lines/`), `repositories.json` (each registered repository: a name and its path), `policy.json` (Access's) and `casting.json` (Work's), `host.log`
(a line for each subject the bus stalled, each long-running task that ended with a fault, and each line npm printed) and `toolchain.json` with `toolchain/` (the agents'
programs and their installs, Agents'; the tests point a kind at the stub by writing the record).
`host.lock` holds `{ pid, pipe, since }` and stays readable to others while held.

## Serving

`daoris-host serve`: takes `host.lock` (refuses naming the holder if held), composes Drivers, Copies, Work, Delivery and
Sessions over the home with Work's implementations of the kernel's ports, recovers (Copies reconciles its slots, Sessions
reopens its lines and looks at each once, Delivery judges each open run once, and each session opened and not exited whose line never began, a
start a host's end cut short, is started), runs the bus's waiter and Work's holder runner, and listens on a named pipe `daoris-<user>-<home hash>` (the user's name only keeps two homes' names apart;
it limits nothing). There is no periodic look: a fact, a holder's answer, an account's change or a bus timer wakes the run or the line it makes due. A
subject whose subscriber throws, or runs past its bound, is stalled alone and shown as one `stalled` row (`rows stalled`) until the bus
delivers it again. Each long-running task (the start's look at the runs, the pipe, the bus's waiter, the holder runner) is logged the moment
it ends with a fault.

## Presses

Who pressed is the channel a press came through, never a word in it (D5). The **seat** is the window's own page: Views is an IPC module of the desktop app, only the page the app loaded reaches it, and a press through it is root’s actor (`13-window.md`). The headless `serve` has no window and no seat unless it is started as `serve --seat console` (D8): then each line on its standard input is one press in the command line's words (`answer q1 yes "fine"`), answered by one line `{ ok, text }`, root’s because the host opened that channel to its own console, which belongs to whoever launched the process; without the flag a line there is answered that the host has no console seat. A press that arrives while the runtime stops is refused ("the host is stopping"); stopping lets go of the units and the home's lock even when a task faulted. Closing the window leaves the seat empty and the work goes on. The **pipe** carries `daoris-host <verb>` from any other process as one JSON line `{ verb, args }` and is anonymous: it reads `rows`, and every other verb is refused saying it is the seat's, so no agent's shell changes the agents it runs under. Nothing in it rests on the operating system's accounts or settings (root decided, 2026-12-01): no key, no signature, no per-user limit on the pipe, since agents run under root’s own account and would pass any of them; an agent has no pipe, its tools ride its own ACP connection (`10-real.md`). Answers on either are one JSON line, `{ ok, text }`. A start opens a new epoch of the actors' record (`actors/`), which ends the previous one's live actors as interrupted. The pipe's
name is `daoris-<user>-<first 12 hex of SHA-256 of the home's path>`. A test knob, honoured only with `DAORIS_HOST_TESTING=1`
(else ignored and said): `DAORIS_HOST_REGISTRY=<folder>` makes `agent update` install from a folder standing for a registry, not from npm.
A write to `host.log` that fails is swallowed, counted and said on the error stream.

| Verb | Does |
|---|---|
| `repo add <name> <path>` | registers a repository (its git root; refuses a path that is not one) |
| `account add <agent> [--machine]` / `account sign-in <account>` (the account's id, its tag `Claude Code 1`, or the command form `claude-code #1`) | Agents' accounts: one of its own home under this home, whose sign-in runs the agent's own login (Codex's app-server login, Claude's through its ACP adapter; root completes it in the browser), or with `--machine` one that uses the agent's own sign-in on this machine (its own folder, whose sign-in reads the agent's state there). No two accounts keep one folder |
| `agent update [kind] [--version v]` / `agent rollback [kind]` | installs the latest (or the named) version of an agent's adapter and switches to it after a handshake, or goes back to the previous one; the seat's only, root's own press and never evaluated |
| `open <repo> "<words>"` | The words said, then one session in that repository by Work's one path (`PartAsync`), answered at once with its id; its line starts after the press returns and no question is asked; a repository not registered opens nothing |
| `answer <question> yes|no "<words>"` | Work's answer as root’s actor (the seat's) |
| `say <line> "<words>"` / `stop <line> "<why>"` / `hand-over <line> <agent>` | Sessions' |
| `map refresh [repository]` | the map (`33-map.md`) reads every registered repository (or the one named) again at its line's tip, only the files whose blob moved; what could not be read is said. Triggers are coalesced (one refresh at a time, at most one behind it) and also run at the host's start, when a repository is registered and at a session's end in Work; a repository that could not be read is listed as `not read: <name>: <why>` |
| `rows [kind]` | every row source's current rows, printed as text (id, kind, state, waits on, since, deadline, title), children indented |
| `policy set [--role r] <act> <place> allow, deny, root or ask:<role> [paths…]`, `policy remove …` | Root's direct write to the policy (Access) as root’s actor (the seat's), at once, each a `rule.*` fact; an act is `land`, `ask.part`, `*` or `run:<pattern>`, a harness pattern as one word |

`daoris-host <verb> …` run while a host serves is the anonymous client: it sends the press over the pipe, prints the answer, exits 0 on success and 1 on a refusal with its words.

## Behaviours to prove (tests first, through the executable's entry, its seat and the pipe, with the stub agent)

1. A second host on the same home refuses, naming the first.
2. A verb typed at the seat is root’s; the same verb through the command line from another process is anonymous, and an root’s verb there is refused as the seat's.
3. `repo add`, `open` and `rows` take M1's path end to end through the host: the quest lands and `rows` shows it Done.
4. A host killed in the middle of a run and served again recovers the run and the line, and the run lands once.
5. A fact its subscriber cannot take is one `stalled` row, and the host serves on.

## Slices

1. The home, the lock, composition, recovery, the pipe and the presses: behaviours 1 to 5 (the look timer it had is gone with bus slice 2).
2. Later, with the desktop: the update swap (a running host handing
   over to the next build).
