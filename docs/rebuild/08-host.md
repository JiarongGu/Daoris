# Wave 4a, slice 1: the Host

Purpose: one process that composes the units over one home, runs their looks, recovers what a crash left, and answers
the owner's presses over a local pipe, proved by the owner's key. It has no window: the shell (wave 4b) hosts it, and
until then the owner's door is a command line. Ceiling 1,500 / 1,000 lines. There is no old code to read; the harvests of
units 2, 5 and 6 hold what matters about recovery and the owner's channel.

## Projects

`src/Daoris.Host` (an executable, `daoris-host`) and `src/Daoris.Host.Tests`. Host references every unit; nothing
references Host.

## The home

`DAORIS_HOME`, else `%LOCALAPPDATA%\Daoris`. A clean start (D379): nothing is read from the old install's home. Inside:
`host.lock` (one host per home, held for its life, naming the holder), `owner.key` (32 random bytes made at first start,
its file's access limited to the current Windows user), each unit's folder (`agents/`, `copies/`, `work/`, `delivery/`,
`lines/`), `repositories.json` (each registered repository: a name and its path), `risk.json` and `casting.json` (Work's), `host.log`
(a line for each look that threw, `look <stage>: <words>`, and each line npm printed) and `toolchain.json` with `toolchain/` (the agents'
programs and their installs, Agents'; the tests point a kind at the stub by writing the record).
`host.lock` holds `{ pid, pipe, since }` and stays readable to others while held.

## Serving

`daoris-host serve`: takes `host.lock` (refuses naming the holder if held), composes Agents, Copies, Work, Delivery and
Lines over the home with Work's implementations of the kernel's ports, recovers (Copies reconciles its slots, Lines
reopens its lines, Delivery's look resumes its runs), runs one look every 15 seconds and after every fact a press writes
(Delivery's then Lines'), and listens on a named pipe `daoris-<user>-<home hash>` whose access is limited to the
current user. A look never overlaps itself; a look that throws is logged with its stage and the next look runs.

## Presses

A press over the pipe is one JSON line: `{ verb, args, at, mac }`, where `mac` is an HMAC-SHA256 of the rest under
`owner.key`; the host refuses a press whose mac is wrong or whose `at` is more than two minutes from its clock, and keeps
the last 1,000 macs to refuse a replay. A verified press is the owner's channel (Work's `Channel` for the owner). Answers
are one JSON line back, `{ ok, text }`. On the wire `at` is milliseconds since the epoch and `mac` is the lower-case hex of the
HMAC over the UTF-8 of the JSON array `[verb, args, at]`; a refusal's words say `mac`, `stale` or `replay`. The pipe's
name is `daoris-<user>-<first 12 hex of SHA-256 of the home's path>`. `DAORIS_HOST_LOOK_SECONDS` sets the look's period
(15; a value that is not a positive number is ignored and said in `host.log`). Test knobs, honoured only with
`DAORIS_HOST_TESTING=1` (else ignored and said): `DAORIS_HOST_FAULT=<stage>` makes that stage throw at each look
(`delivery`, `lines`; `<stage>:hang` makes it never end) and `DAORIS_HOST_STAGE_SECONDS` sets the bound after which a stage is
cancelled and logged (300), and `DAORIS_HOST_REGISTRY=<folder>` makes `agent update` install from a folder standing for a registry, not from npm. A press stamped before the host started is refused, and a mac is remembered until its press would be
stale anyway. `owner.key` is trusted only at exactly 32 bytes (else remade and said), written through a temporary file whose
access is set first, then moved into place. A write to `host.log` that fails is swallowed, counted and said on the error stream.

| Verb | Does |
|---|---|
| `repo add <name> <path>` | registers a repository (its git root; refuses a path that is not one) |
| `account add <agent> <name>` / `account sign-in <account>` | Agents' accounts; sign-in runs the agent's ACP authentication (the owner completes it in the browser it opens) |
| `agent update [kind] [--version v]` / `agent rollback [kind]` | installs the latest (or the named) version of an agent's adapter and switches to it after a handshake, or goes back to the previous one; the act `agent.version` is judged by Work (seed: none), and a verdict naming a role refuses the press saying so |
| `ask <repo> "<words>"` | Work's ask, published as one quest in that repository, and a line started on it |
| `answer <question> yes|no "<words>"` | Work's answer on the owner's channel |
| `say <line> "<words>"` / `stop <line> "<why>"` / `hand-over <line> <agent>` | Lines' |
| `rows [kind]` | every row source's current rows, printed as text (id, kind, state, waits on, since, deadline, title), children indented |
| `policy propose|accept …` | Work's policy change on the owner's channel |

`daoris-host <verb> …` run while a host serves is the client: it reads `owner.key` (it can, being the owner), signs and
sends the press, prints the answer, exits 0 on success and 1 on a refusal with its words.

## Behaviours to prove (tests first, through the executable's entry and the pipe, with the stub agent)

1. A second host on the same home refuses, naming the first.
2. A press with a wrong mac, a stale `at` or a replayed mac is refused; the client's press is accepted.
3. `repo add`, `ask` and `rows` take M1's path end to end through the host: the quest lands and `rows` shows it Done.
4. A host killed in the middle of a run and served again recovers the run and the line, and the run lands once.
5. A look that throws is logged and the next look runs.

## Slices

1. The home, the lock, composition, recovery, the look timer, the pipe and the presses: behaviours 1 to 5.
2. Later, with the shell: the views service in place of `rows`' direct read; the update swap (a running host handing
   over to the next build).
