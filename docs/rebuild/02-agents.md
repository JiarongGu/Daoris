# Wave 1, the pilot: unit 2 (Agents) with the kernel's first slice

Agents runs another maker's agent as a process under one of root’s accounts, records what it says and what happens
to it as facts, and says which tier ran.
`tools/units.json` holds the current ceilings. The M1 pass began at 3,500 production and 2,800 test lines. The test
ceiling grew by 10 lines for a served tool's typed fields (`Field` in `05-lines.md`, *Daoris's own tools*) and by 8
for naming who commits in a builder's launch environment. The kernel slice counts toward the kernel's ceilings.
Builders read this note and its harvest sheet, `02-agents-harvest.md`. They leave the old desktop code alone.

## Projects

- `src/Daoris.Kernel/` and `tests/Daoris.Kernel.Tests/`: this slice's store, processes and clock (the processes' real side
  is in `src/Daoris.Hal/` since D413).
- `src/Daoris.Drivers/` and `tests/Daoris.Drivers.Tests/`; the stub agent, a small agent speaking ACP that the tests drive, is
  `StubAgent` in `tests/Daoris.Testing/` (D413, 1b): one logic that project's executable runs as a process and an in-memory process
  runs in the test's own; it counts as Agents test lines.
- `Daoris.Rebuild.slnx` at the root holds them. `net10.0`, nullable on, warnings as errors, no package beyond the SDK
  and the test framework the old tests use (xunit).
- A unit's public types are its contract; everything else is `internal`. Drivers references Kernel only.

## Kernel, slice 1

```csharp
// The clock is the BCL's TimeProvider (TimeProvider.System in the host; a test's FakeClock it moves); Clocks.UntilAsync waits for a time on it.

public sealed class FileStore            // one JSON document per file, written whole
{
    public FileStore(string root, bool spares = true);    // without spares (secrets'), no previous file is kept or read
    public T? Read<T>(string name);                       // the file, else its spare, else null
    public void Write<T>(string name, T value);           // temp + flush + rename; the previous file kept as the spare
    public IDisposable Lock(string name, TimeSpan wait);  // an exclusive lock file; throws naming the holder past `wait`
}

public sealed record ProcessSpec(string Program, IReadOnlyList<string> Arguments, string WorkingDirectory,
    IReadOnlyDictionary<string, string?> Environment, bool ClearInherited, string? Stdin)
{
    public int MaxLine { get; init; } = int.MaxValue;   // a longer line ends that stream's read with an InvalidDataException
}

// The process port (D413, docs/rebuild/35-core-and-hal.md); the Host composes Hal's HeldProcesses, which records pid, start time and
// owner beside each process for the toolchain's live programs.
public interface IProcesses
{
    IProcess Start(ProcessSpec spec, string owner);
    IReadOnlyList<string> LivePrograms();
}
public interface IProcess : IAsyncDisposable
{
    PipeWriter Input { get; }                              // its stdin (PipeText.WriteLineAsync: UTF-8, no BOM, awaited without a thread)
    IAsyncEnumerable<string> Lines { get; }                // stdout as lines, one reader for its life, each line at most the spec's MaxLine
    IAsyncEnumerable<string> ErrorLines { get; }
    Task<int> Exited { get; }
    ProcessUsage? Usage { get; }
    Task EndTreeAsync();                                   // the whole tree (a Windows job object), then the record goes
}
// ProcessRuns.RunAsync: the one bounded run, over the port.
```

Facts from the harvest it must hold: no console window; streams UTF-8 explicitly; an npm-installed program starts as
node plus its script, never the `.cmd` shim, and a bare name resolves only to an `.exe` on PATH; a failure between start
and wait still reaps the tree; one record per process.

## Agents: the contract

```csharp
public sealed record AgentId(string Value);              // claude-code (Claude's ACP adapter), codex-acp; the tests add a stub
public sealed record AccountId(string Value);

public sealed record StartRequest(AgentId Agent, AccountId? Account, string WorkingDirectory, string Prompt,
    string? Model, string? Effort, string? ResumeConversation, IReadOnlyList<Tool> Tools,
    Func<PermissionAsk, CancellationToken, Task<PermissionReply>> AskPermission, RunMode Mode = RunMode.Own);

// Own (the default) sets no mode: the agent runs its own default (Claude's `auto`, Codex's workspace-write with its own review). Each other is put as the agent's own mode before
// the prompt (ACP's `session/set_mode`; Codex's thread is opened with a sandbox and approvals): Ask its ask mode (Claude's `default`, Codex's read-only sandbox asking on request, so each change reaches AskPermission; Codex's `workspace-write` edits and runs in the copy unasked), whose asks reach AskPermission; Full its full access
// (Claude's `bypassPermissions`, Codex's `danger-full-access`); Read its read-only mode (Claude's `plan`, Codex's read-only sandbox never asking). An agent with no such mode
// refuses the start, naming itself. A mode that cannot be set fails the start; the permission callback is a second guard for Read.
// `Run.Mode` is the mode the agent reported once open (`ModeRan`: its id, what its asks come to, and whether its own settings allow some acts unasked),
// never the one asked for: a set mode the agent answered, unless an update it sent since says otherwise (Codex's: the policy its thread's open reply gives,
// a wider one failing the start); none where the open failed.
public enum RunMode { Own, Ask, Full, Read }

public enum ReplyKind { AllowOnce, Deny }
public sealed record PermissionReply(ReplyKind Kind, string? Reason = null);   // who answers, and whether it waits on root, is the caller's

public interface IAgents
{
    IReadOnlyList<AgentInfo> Known { get; }               // what exists, with the models each offers and its family name, which a declaration's reader picks match (stated by its adapter: anthropic, openai; no rule reads it; empty: not known to Daoris)
    Task<Run> StartAsync(StartRequest request, CancellationToken ct);  // refuses an unknown agent, a model or mode not offered, an account of another agent or one off, naming what exists;
                                                           // refuses a resume under an account other than the conversation's, naming both (a conversation lives in its account's home)
    Task<Used?> ReadUsageAsync(AccountId account, CancellationToken ct);  // no model turn; one per account at a time, timed out, never at its limit; null when nothing was read
    Task<UsageRead> ReadAsync(AccountId account, bool owner, CancellationToken ct); // the reading or the failure of this attempt, with its source
    Task<bool?> SignInAsync(AccountId account, CancellationToken ct, Action<SignInPhase>? phase = null, Action<SignInAsk>? asked = null);   // through the kind's transport (ITransport.SignInAsync): signed out (Codex: always, in a home of Daoris's own), the agent's own login runs; `phase` hears Starting, then (only where a login runs) Browser and Checking
                                                           // (root completes it in their browser), then asks again; records SignedIn or SignedOut; null: could not be asked;
                                                           // AgentUnstarted: no adapter is installed (a sign-in never installs) or the program did not start; SignInStopped: it ended with no word from the agent on the card (no login offered, the browser login unable to start with no device-code login either, the login failing, the process ending, nobody finishing it in time, or another account of a kind that signs in one at a time signing in)
}

public sealed class Run
{
    public AccountId Account { get; }                      // the account the start chose or was given
    public string Conversation { get; }                    // for resume, valid in this account's home only
    public ModeRan? Mode { get; }                          // the mode the agent reported once open (above); a later one is a ModeChanged fact
    public IAsyncEnumerable<RunFact> Facts { get; }        // handed on as it is reported, in order; a fact that changes the account (a limit, an end, a sign-in, a usage read) is recorded into Accounts first and what follows waits behind it, so a locked store lags the stream only then; a run's end waits for the record queue, at most 15 s; read once, by the starter
    public Task SayAsync(string words, CancellationToken ct);  // the next turn; throws once ended or while a turn runs
    public Task CancelAsync();                             // reaps the tree; ends Cancelled
    public Task FinishAsync();                             // after the last turn (in the middle of one, waits for its end); ends Done
}

public abstract record RunFact(DateTimeOffset At);
public sealed record Said(DateTimeOffset At, string Text) : RunFact(At);
public sealed record TierRan(DateTimeOffset At, string? Asked, string? Acknowledged, string? Ran) : RunFact(At);
public sealed record ModeChanged(DateTimeOffset At, ModeRan Mode) : RunFact(At);         // the agent says it runs in another mode after the open
public sealed record Notice(DateTimeOffset At, string Key) : RunFact(At);               // a word the transport has for root as the run goes, by its catalogue key, once
public sealed record Used(DateTimeOffset At, IReadOnlyList<WindowUse> Windows, UsageSource Source, string? Plan = null,
    ExtraUsageBalance? Extra = null, IReadOnlyList<PrepaidBalanceEntry>? Prepaid = null) : RunFact(At);
public sealed record Limited(DateTimeOffset At, string? Family, DateTimeOffset? ResetsAt, string Raw) : RunFact(At);
public sealed record SignedOut(DateTimeOffset At, string Raw) : RunFact(At);
public sealed record SignedIn(DateTimeOffset At) : RunFact(At);                          // recorded by SignInAsync only; a run never says it
public sealed record TurnEnded(DateTimeOffset At) : RunFact(At);
public sealed record Ended(DateTimeOffset At, EndKind Kind, string? Raw) : RunFact(At);  // Done, Limit, Access, Transient, Fatal, Cancelled
public sealed record WindowUse(TimeSpan? Length, double UsedShare, DateTimeOffset? ResetsAt, string? Label = null,
    UsageBucket? Bucket = null, bool Extra = false);
public sealed record UsageBucket(string Name, string? Group = null);
```

Where a line goes next (moves, hand-over, retries in the same conversation) is unit 5's; whether a permission is granted
is unit 6's (the request's `AskPermission`). This unit reports facts and never decides either.

## Agents: inside

- **Two transports (D406).** Codex is driven natively over its CLI's `app-server` (`CodexTransport`, below); every other agent through one ACP client (`AcpTransport`). The two share `ProcessTransport`: the process under the
  run's place, the run's served tools, the turn settled once however it ends, what an exit or an error reply says, and an ask handed to the gate. `AgentAdapter.Transport` says which a kind opens, and
  `AgentAdapter.Native` the command a native transport starts in place of the adapter's program (Codex's `codex app-server`, from the CLI of the install the toolchain record names, `cli`). The ACP transport is as follows.
- **The ACP transport.** Every run of the other agents goes through one ACP client (initialize with `clientCapabilities`, `sessionFailure`
  negotiated; session/new or resume or load with replay discarded; set_config_option for model and effort before the first
  prompt; prompt; cancel). `claude-code` runs as Claude's ACP adapter (`claude-code-acp`), whose permission asks the transport
  answers through `StartRequest.AskPermission`. Claude's native pipe (`claude -p`, stream-json) is kept only for the usage
  read (`get_usage`); it has no run path. Each agent is a configuration of the transport plus its adapter.
- **Three kinds of agent shipped**: Claude through `claude-code-acp`; Codex through its own CLI (`codex app-server`, its sign-in included; until the native
  install, the `codex-acp` package is still what is installed and updated, its ACP handshake checking an install, and where the CLI comes from); and
  Gemini CLI, the first provider built as one driver (design 44), signed in by a key the owner pastes. The OpenAI-compatible
  kind (DeepSeek) is not shipped: it returns as a driver born from a recording.
- **Gemini CLI** (`gemini-cli`): everything of it is in `src/Daoris.Drivers/Providers/Gemini/` (adapter, ACP dialect, key check, takeover);
  nothing outside names it but the registration line in `AgentAdapter` and the catalogues. The npm package `@google/gemini-cli` pinned at
  0.72.1 (`AgentAdapter.Pin`: an update takes it, another version named is refused before anything installs), run under Node as
  `gemini --acp`. **Its key**: pasted on the provider's row (a confidential field; the row's one Sign in is the form's send) with the model
  to check it with, or again on a keyed account's card (the card's form: a key given replaces the account's, left empty the one it has is
  checked again); `Accounts.GiveKey` seals it in Daoris's own store (`Kernel/SecretStore`: one document a key through a `FileStore` that
  keeps no spare, so a replaced key never survives on disk nor is read back, in a folder beside the accounts' records under no home,
  holding only the bytes the kernel's `IProtection` port sealed; the Host wired Windows's DPAPI for the current user, a call now the platform's
  Windows system slot under its one keeper (`Dpapi`, D416), which the Host wires again once it is rebuilt, and with none wired it keeps nothing and says so; a file it cannot read is passed over with a
  fault traced and tried again at its next use, only what was read kept), the model among the records; a second gift replaces the first,
  *Remove* deletes it. DPAPI stops a plain read of the file, not a process of the same user, which can ask Windows to open it as Daoris
  does: the boundary against that is design 46's gate on reads of Daoris's home. Only the transport reads the key (`TransportStart.Key`), into ACP
  `authenticate` `_meta["api-key"]`; never an environment, a file, an argument, a log, a row or a fact. Gemini keeps it there in memory
  alone: 0.72.1's `authenticate` (`acpRpcDispatcher.ts`) holds it in the dispatcher and passes it to `refreshAuth`, which saves nothing,
  and writes only `security.auth.selectedType` to the home's settings; `saveApiKey` (the system keychain's `gemini-cli-api-key`) is called
  by its interactive dialog alone (`AppContainer.tsx`). A run of a keyed kind with no key held never starts its agent and signs the account out: Gemini would read that keychain
  instead (`contentGenerator.ts` createContentGeneratorConfig, `apiKey || GEMINI_API_KEY || loadApiKey()`). The sign-in checks key and model
  by Daoris's own `generateContent` of one token (never following a redirect) and reads three ways (`KeyRead`): taken; refused, saying
  which (`SignInWhy`): the key (401, 403, a 400 whose body names the key), the region (a 400 "location is not supported"), the key's tier
  for the model (a 429 with `limit: 0`), a rate limit now (another 429), the model (404); or no reading (a 400 for anything else, any other
  answer, none in time), where the sign-in could not be asked and no agent starts. Only a refused key signs the account out; an account
  with no key says so (`NoKey`) and starts no agent. Gemini's -32000 on `authenticate` or `session/new` (which wraps whatever its auth or
  its session's setup threw: `acpRpcDispatcher.ts`, `acpSessionManager.ts` newSession) is read one way (`AcpTransport.SignsOut`, for a run's
  opening and a sign-in alike): a sign-out only where its words refuse the key ("API key not valid", "Gemini API key is missing or not
  configured"); any other is a failed start in its words; and with a key given the transport never falls to another sign-in of the agent's
  (Google's own login). **The seal's first form** (design 46), one `Seal` a run, over the values the store holds as it starts and since (a
  key removed while it runs stays masked), searched for in an agent's text as Daoris writes what it keeps or shows, never by editing what
  the agent asks: the stream of its words in `RunCore` (the end that may begin a value is held until it is found whole, and handed on at
  a message's end, the turn's, the run's or a cancel's, a value's first eight characters or more left unfinished masked; a value split
  across two messages is not a case it covers), its error stream's lines as they arrive, before the tail is cut (another stream of the same
  seal), and the words the transport puts together (`TransportStart.Clean`: a last message, a refusal's words, a sign-in's words the fleet logs). An
  ask whose request, serialized whole (its title, its arguments, a property's name; a value looked for as the writer escapes it), holds a value is refused by the transport before the gate
  or the run's mode answers it ("this request carries a key Daoris holds"): no stage rewrites the act the gate decides on (design 46), and
  no agent needs its key in a command or a path. Every occurrence of every value is masked as one, so a short value inside a longer one
  unmasks none of it. An echo the agent encodes (base64 and the like) is not found: that is design 46's slice 6.
  **Takeover**: home `GEMINI_CLI_HOME` (the account's folder); folder untrusted (`GEMINI_CLI_TRUST_WORKSPACE=false`); `--approval-mode
  default`; an ask-all admin policy (refusing `save_memory`) by `--admin-policy` from the fleet's run area (`AgentFleetOptions.Scratch`,
  the Host's `agents/launch`; a launch without one is refused), never the home or the copy; `--allowed-mcp-server-names daoris`;
  `--extensions none` (0.72.1 ignores an `admin` node read from a settings file, `settings.ts`; `-e none` disables every extension,
  `extensionEnablement.ts`); `GEMINI_CLI_NO_RELAUNCH=true`. Gemini skips a system settings file its user owns (0.72.1 `settings.ts` loadSystemFile, `security.ts`),
  so what closes its own loading (updater, skills, hooks, sub-agents, `.env` by `advanced.ignoreLocalEnv`, usage statistics)
  is the home's user settings, rewritten at each launch (of Gemini's own `security` node only `auth.selectedType` is kept); the launch also removes the home's `GEMINI.md` (global memory loads whatever
  the trust) and `.env` files. Its machine policy folder (`C:\ProgramData\gemini-cli\policies` and the like; no variable moves it) makes
  it drop `--admin-policy` when it holds a `.toml`, and its machine settings and defaults (`settings.json`, `system-defaults.json` beside
  it; their variables start `GEMINI_`) outrank or fill the home's: such a machine refuses a start and a sign-in in words naming the file. Each ask names no tool: the dialect lowers
  it from its kind, places and title (a read or search over one place `Read`, an edit, delete or move over one `Edit`, one over several
  keeping its kind and every place, so an allow for one cannot cover the rest; a shell call the shell's command, its title
  being the command, an MCP call `mcp__server__tool`); Full allows each once, Read reads alone, Ask hands it to the gate, and the mode
  read back (`default` for all three) is recorded as the run's mode asked it. A launch of any agent drops the union of the variables
  each driver declares of its maker (`AgentAdapter.MakersVariables`; Gemini's `GEMINI_` prefix and Google's keys, not
  `GOOGLE_CLOUD_PROJECT`), and a Gemini launch also those that move where it sends its key or how it signs in
  (`AgentAdapter.AuthVariables`: `GOOGLE_GEMINI_BASE_URL`, `GOOGLE_VERTEX_BASE_URL`, `GOOGLE_GENAI_USE_VERTEXAI`, `GOOGLE_GENAI_USE_GCA`,
  `GOOGLE_GENAI_API_VERSION`, `CLOUD_SHELL`, Google Cloud's location and projects, `CODE_ASSIST_ENDPOINT` and its API version; read from
  0.72.1's `contentGenerator.ts`, `acpSessionManager.ts`, `code_assist/server.ts` and `oauth2.ts`). **Models and usage**: `gemini-4-neon`, `-carbon`, `-hydrogen` passed by name (`-m`); the model acknowledged is
  `models.currentModelId`, the one that ran the `_meta.quota.model_usage` entry that used the most; snake_case usage (cached said apart,
  thinking as output); a retry's `_meta.reset` drops the words before it; its 429 is "Rate limit exceeded. Try again later.", a limit with
  no reset. **Declared absent**: Daoris's served tools (no `acp` MCP server; a loopback HTTP one is later), a resume across accounts, the
  remaining quota, a reset time, a thinking level, a run without Node. Unproven until the owner's first run: the policy and settings keys
  (read from source, never run).
- **Sign-in is read through the kind's transport** (`ITransport.SignInAsync`, the program and home a run of the account has). Through ACP, `initialize` says whether the agent offers `auth/status` (`agentCapabilities.auth.status`);
  `{state: "authenticated" | "unauthenticated"}` is the answer (an adapter that says `"unknown"` for its first
  moments after `initialize` is asked again every 100 ms, for the status wait (10 s), and past it the agent could not be asked, null,
  and no `authenticate` runs), because Claude's adapter takes a
  session while signed out and refuses only at the prompt (-32000, "Authentication required"). An agent with no
  `auth/status` is asked for a session instead, refused as needing authentication (-32000). Signed
  out, a sign-in's `initialize` declares terminal login (`auth.terminal`, `_meta["terminal-auth"]`), which a run's does not (recorded 2026-12-04):
  Claude then lists `claude-ai-login` (and `console-login`, pay-per-use, never used) as terminal methods whose `_meta["terminal-auth"]` is the command to run; the transport runs it in the
  account's home, hands the first https address it writes to the card (`SignInAsk`), and on its end starts the agent again and asks. Codex signs in through its app-server's own login
  (`CodexTransport.SignInAsync`, in the account's home as `CODEX_HOME`; the schema's shapes, as the stub answers them). The owner asked, so it logs in though the server may still name an account
  whose stored sign-in was revoked (Orca always runs its login too); only an account on the machine's own sign-in is read first (`account/read {refreshToken: false}`) and logs in where it
  names none, as `account add --machine` promises. The browser login (`account/login/start {type: "chatgpt"}` → `{loginId, authUrl}`; the server completes it on its own localhost callback)
  hands its address to the card, and where it cannot start (its port held) the device code (`{type: "chatgptDeviceCode"}` → `{loginId, verificationUrl, userCode}`) hands its address and
  code. The `account/login/completed {loginId, success, error}` naming this login (or none) ends it: successful, the account is signed in, and who it is is the usage read's that follows
  the sign-in; unsuccessful, `SignInStopped` LoginFailed with the server's error in the log line; the server ending first, Ended. A cancel, the owner's or the time limit's, before the
  login ended sends `account/login/cancel {loginId}`; one that comes as it ends leaves its end standing; the server is ended on every path, a step's listener failing included. A
  device-code start the server refuses in the Codex binary's words "device code login is not enabled" (for this Codex server; the one place they are read) stops as `DeviceCodeOff`, whose
  card says to close what holds the browser sign-in and press *Sign in again*. Every Codex browser login takes one localhost port, and a second login cancels the first, so Codex signs in
  one account at a time on the machine (`AgentAdapter.OneSignInAtATime`; Orca serializes its account logins): a second stops at once as `Busy`, its card saying so. The card's browser
  step carries the words and offers *Open the sign-in page* (the host opens the address the agent gave; no press names one). A `SignedOut` fact and the account's state follow, in a run and in
  `SignInAsync`. No agent status command runs (`auth status`, `login status` are gone).
- **The stored sign-in is guarded** (CREDRACE1, SIGNOUTRACE1, SIGNOUTSHARED1, SIGNOUTSEEN1). Claude's refresh token is single-use, so
  sessions started together on one account each refresh it and the refused ones empty the file (`.credentials.json`, a silent
  sign-out). The file is read for its shape alone (each token there or not, the expiry; never a value), and both tokens empty reads as
  cleared. A start on an account whose access token expires within ten minutes waits its turn under that account's lock and renews it
  once, by the usage question (a renewal's refresh is its own); where that did not renew it, starts on the account go one at a time,
  `RefreshStagger` (10 s) apart, for as long as it is still expiring. A usage read never runs on such an account, and where a read left
  the file cleared the bytes seen just before it (parsed and kept from one read) are put back through a copy in the file's folder,
  renamed over it only after the file is read again and still reads cleared, never over a sign-in made meanwhile and never over a
  credential file that is a link (the account is then recorded signed out, saying so). A copy a killed put left is removed at the next
  read's start. A file that holds no stored sign-in is a sign-out only where tokens were held before the read (then the account is
  recorded signed out). Only Claude names a credential file (`AgentAdapter.CredentialFile`). **The limit:** the guard's lock covers this
  product's starts only. A Daoris-owned account home (signed in through ACP, which is the only way Daoris reaches an agent) is covered
  whole by the lock, since no other program shares it; only a `--machine` account shares its folder with programs outside Daoris, the
 root’s own Claude Code, which may still renew the token meanwhile (the re-read before the move is the whole defence there). A
  renewal's own refresh has no restore, so a refresh the agent is refused leaves the file cleared and the account signed out.
- **Adapters, one per agent** (the two kinds; the tests register a stub): its launch (program, arguments, home
  variable, the variables it needs), its failure table (limit, access, transient, fatal by recorded words; unread is
  fatal), its usage read. Each table is tested on recorded messages from the harvest sheet. The
  shipped list holds only the two kinds; a fleet and its accounts take extra ones through an internal constructor.
- **Reading a failure.** Transient and fatal words are read from error replies and process exits only. On a turn that
  ends normally, only the limit and sign-out tables are applied to the turn's last message, and only when the message
  begins with the recorded form (anchored); any other prose, "temporarily unavailable" or "overloaded" mid-sentence
  included, is the agent's answer and the turn ends Done.
- **The Codex transport** (D406; the frames are the recorded turn `Recordings/codex-app-server-0.172.0.jsonl` and the schema `codex app-server generate-json-schema --experimental` prints; Orca's `src/main/codex/` was read first).
  The process is `codex app-server` with the account's `CODEX_HOME`, and on Windows `-c windows.sandbox="unelevated"` before `app-server`; the server's frames carry no `jsonrpc` field, and its schema takes the one `JsonLinesPeer` writes. `initialize {clientInfo, capabilities: {experimentalApi: true}}`,
  `initialized`, then `thread/start {cwd, sandbox, approvalPolicy, approvalsReviewer, model?, dynamicTools?}` or `thread/resume {threadId, …}` (it has no `dynamicTools` field: a resumed thread keeps the tools it was started with, so a resume gives none and reports no `ServerGiven` for them; a call the thread makes is answered by this run's handler, or refused as unknown where this run has none of that name; a run that needs tools the thread lacks is a new thread, briefed, by the caller),
  `turn/start {threadId, input, effort?}` for each prompt (its reply's turn id is kept for a stop only while that turn is still the one running), and `turn/interrupt {threadId, turnId}` for a stop (waited for five seconds, then the process is ended). The thread is persisted (not ephemeral) so a resume finds it.
  - **Every setting stated per session, nothing written** (design 44, full takeover; trials of 2026-12-07 on 0.172 and 0.174): Daoris writes nothing into the account's home or the copy. Codex
    itself marks a folder trusted in the home (`[projects.'<path>'] trust_level = "trusted"`) when a thread opens writable there, and then loads the folder's own `.codex/config.toml`; so each
    open states, in `thread/start`'s `config` (`CodexShapes.Stated`), the copy's folders (its top, found by walking up from where the session starts, and the repository it is a worktree of)
    untrusted, which stops that write and keeps their config out. A folder the account's home already trusts (Codex marked it at an earlier open, or the owner did) still loads its own
    config: what Daoris states at the open (the sandbox and its fields, the approvals, the reviewer, git's variables) is stated over it, but a setting it adds that Daoris does not state (its
    model's effort, say) applies. The same `config` states workspace-write's every field (`sandbox_workspace_write`: no root beyond the copy, no network, the system's temporary folders
    writable as Codex's default has them), so an account's own settings widen none. What differs by system is a row of data in `CodexAdapter`, keyed by the system, never a branch in the transport:
    on Windows the sandbox is the unelevated one (a restricted token from the user's own, needing no administrator's setup), without which read-only and workspace-write refuse every command;
    and because that token does not own the copy, git, which refuses a repository whose owner is not the caller, is told the copy's top and the repository it is a worktree of are safe, each by
    its exact path, in git's own variables after any the host had (`GIT_CONFIG_COUNT`, `GIT_CONFIG_KEY_n = safe.directory`; `LaunchEnvironment.SafeToGit`), never a wildcard, never a file:
    in the process environment, and again in the shell's own set (`shell_environment_policy.set.*` in the open's `config`), so an account whose shell keeps only its core variables still
    passes them on. Several sessions share one home with no queue, since none writes there.
  - **Modes** (`CodexShapes.PolicyOf`): Ask read-only, approvals on request, reviewed by the user (each write or network act is an ask; one the gate allows runs outside the sandbox and lands); Read read-only and
    never asking (a write is refused); Full `danger-full-access` and never asking; Own `workspace-write` and on request with Codex's own `auto_review`, which asks only about what it finds unsafe.
    The table is the transport's: no `session/set_mode` is sent. `Run.Mode` is what the thread's open (or resume) reply says it runs with, never the mode asked: its id is the sandbox, approvals and reviewer
    in Codex's words (`read-only, on-request, user`), and what its asks come to follows from them (`CodexShapes.AskingOf`). Every field of the reply's sandbox is compared: a reply wider than asked
    (a wider sandbox, a field of it left out, a root beyond the copy, the network, asks where none were asked, or a reviewer that is not the user) stops the start with both named and sends no turn;
    a narrower one runs and is reported as what ran. Own's reviewer is Codex's: in the trial it let a write outside the copy, which the sandbox refused, run on its own approval, with nothing
    asked of the gate. On Windows the first workspace-write command in a home was slow in the trial (one turn timed out at four minutes on 0.172, another took two on 0.174, neither
    showing a frame meanwhile); later ones ran at once. So, an aid and never a stop: when a workspace-write session's first turn has shown nothing (no words, no call) for
    `AgentFleetOptions.QuietWait` (30 s) and no command has started, the transport gives a `Notice` once, the Windows row's `agents.codex.sandbox-preparing` ("Codex is preparing its Windows
    sandbox for this account. The first run can take a few minutes."), which the line's story shows (`PartNoted`).
  - **Asks** are server requests: `item/commandExecution/requestApproval` (`Bash`, detail the command), `item/fileChange/requestApproval` (`Edit`), `item/permissions/requestApproval` (`Permissions`) and the v1
    `execCommandApproval` and `applyPatchApproval`, each to `AskPermission` as ACP's `session/request_permission` is. An allow is once (`accept`, `approved`, the requested permissions for the turn), never `acceptForSession`;
    a deny is `decline`, `{denied: {rejection}}`, or no permissions. An ask of another thread (a helper's) names that thread as its opener. `item/tool/requestUserInput` and `mcpServer/elicitation/request` are refused as not supported.
  - **Served tools** ride the connection (D380 point 3 kept): the run's tools are the new thread's `dynamicTools` (`ServedTools.Listed`), and a call is the server request `item/tool/call {tool, arguments}`, answered
    `{contentItems: [{type: "inputText", text}], success}` from `ServedTools.HandleAsync`; no endpoint is opened. `ServerGiven` is said at the open and again connected at the first call.
  - **Facts from typed frames.** `item/agentMessage/delta` is `Said` (the thread's own; a message is cut where a command, file change or tool call begins); `item/started` and `item/completed` of those calls are `ToolCalled`;
    `account/rateLimits/updated` is the account's windows (`Used`, by `UsageReads.CodexWindows`, the probe's own rule), kept for a limit's reset; `thread/tokenUsage/updated` is `ContextNow` (the last call's tokens of the
    window) and, when the turn ends, `TurnTokens` (the thread's running total less what it held before the turn's first call); `turn/completed` is the turn's end, with the model the thread answered with as the tier
    that ran. A turn that ends `failed` is read from its `error.codexErrorInfo` (`CodexShapes.Failed`): a usage or spend limit, or any error while the last snapshot says a limit was reached, is a limit that lifts at the latest reset
    of its used-up windows; `unauthorized`, or a 401 on a connection, is a sign-out; an overload, a lost stream or a server error is transient; anything else is fatal. `interrupted` outside a stop is fatal. Stderr is a log, never a
    signal: it is read only for a process that exited. Codex's regex rows for a limit are gone with this; its `not logged in` and transient rows read only what an exit wrote.
- **Resume.** The fleet keeps which account each conversation was started under (a `conversations` file beside the
  accounts) and refuses a resume under another account; a resume with no account goes to the conversation's own.
  Carrying a conversation across accounts is unit 5's, added later as a new member.
- **Launch environment**, in order: inherited variables cleared; every other agent's credential and home dropped; every
  variable named for an agent or its maker dropped by its prefix (`CLAUDE`, `ANTHROPIC`, `CODEX`, `OPENAI`, `DEEPSEEK`, `GEMINI`)
  and the keys a maker names apart from its plain settings (Google's `GOOGLE_API_KEY`, `GOOGLE_GENAI_API_KEY`,
  `GOOGLE_APPLICATION_CREDENTIALS`, `GOOGLE_CLOUD_ACCESS_TOKEN`): so an owner's own Gemini key reaches no agent's shell, and a session never
  bills pay-per-use; the variables that move where the launched agent sends its credential (`AgentAdapter.AuthVariables`); every `DAORIS_` variable stripped; the account's home
  variable; the pin and update switches; `ENABLE_TOOL_SEARCH=false`; the agent's own program from its install
  (Claude: `CLAUDE_CODE_EXECUTABLE` and the program of its usage command; Codex: the program of its usage command); and for a run given who commits (`StartRequest.CommitAs`, a builder's: Copies' `CommitIdentity` of its copy) `GIT_AUTHOR_NAME`, `GIT_AUTHOR_EMAIL`, `GIT_COMMITTER_NAME` and `GIT_COMMITTER_EMAIL`, so a commit in the agent's own shell is by the repository, never the machine's global identity (it limits nothing). Homes are created before the start.
- **Accounts** keep the latest facts in `agents/accounts/accounts.json` through `FileStore`.
  The account keeps its identity, switches, sign-in, wait and note. Its optional `usage` holds its plan, windows and balances.
  Each window and balance observation carries its time and source. Older account records open with their sign-in and settings
  and start with empty readings. A successful read refills them. Older builds opening the rewritten store are unsupported.
  State is derived, never stored, first match wins: Off, Signed out, Extra billing, Spend capped, Limited, Unclear, Near limit, Ready.
  Spend capped is the provider's own word on a read (Codex: `spendControlReached`, or an `individualLimit` with nothing remaining): a hard
  block with no reset, so the account is never chosen and no limit moves work to it, until a later read says otherwise. It is no balance, and the card says it in its own words.
  Five events change facts: switch, limit message, readout, start result, clock. Off is one flag and tears nothing down;
  on clears failCount and retryAt and is choosable at once. "Extra usage allowed" is a per-account root boolean,
  default off. A provider's explicit extra-usage share triggers that opt-in. Headroom comes from quota shares of any
  duration. Choice takes the most headroom among accounts on, signed in and unblocked, with ties within five points
  broken by the weekly window that lapses first. A failed start waits one backoff step before its next try.
- **What a reading holds.** Orca's durations and named buckets fit `WindowUse`, with a share from 0 to 1, a reset,
  and a provider label for an unknown duration. `UsageReads` maps Claude's five-hour and weekly keys to 5 h and 7 d
  and puts its per-model weeks in the `models` group. Codex gives each duration in minutes. A reading names its
  channel as `cli` (Claude's usage command), `app-server` (Codex's rate-limits read) or `session` (the windows Claude's
  `usage_update` carries during a turn); a provider's own endpoint is added with its first producer. For the slots and the
  closed line a window of five hours or less (outside any bucket) is the short one and a longer one the weekly, whatever its
  exact length; its title still says its real length. `CurrencyBalance` carries the currency, balance, spending and limit,
  while `CreditBalance` carries the credit balance and whether it is unlimited. A prepaid reading carries total,
  granted and topped-up amounts for each currency. A balance is read only when it says something (a non-zero balance, a
  spend limit or unlimited; Codex's zero credits and a Claude extra-usage block with no limit read as none), and balances
  belong to the reading that carried them: a read with none clears the stored ones. The account rows show the balances
  that remain. `AccountJudge` bases account decisions on quota shares, sign-in and waits.
  No usage page beyond the account rows exists yet.
- **Usage reads** pull one per account at a time, with a timeout, only for accounts in use or asked about, with backoff
  on failure; a failed read keeps the old value with its age; unknown is not full. Claude by `get_usage` over
  stream-json (`--system-prompt-snapshot off`), Codex by the app-server's rate-limits read (and, in the same session, its account read).
  Reads run only at these times: after a turn (at most one in five minutes for an account); at sign-in's end; on the owner's press (*Read usage* for one account, *Read all* for every one that can be read);
  and, only while the accounts page is in front (`ViewService.Looking`: none while the window is behind or on another place), as one sweep at a time (`AccountRows.Look`): at the page's first open, and again at a beat when 5 minutes
  (`SweepEvery`, Orca's minimum refetch) have passed since the last sweep, never sooner, so leaving the window and returning starts nothing. A sweep reads each on, signed-in account of a kind that has a usage probe, not at its limit,
  whose reading is older than 15 minutes (`StaleAfter`, Orca's own cadence), three at a time across sweeps. Nothing reads in the background while the page is not open.
  An automatic read never runs on an account at its limit or in the failure backoff; the owner's press (`ReadNowAsync`) is refused by neither, and a press that gets nothing leaves the automatic backoff as it was.
  A sign-in near expiry is renewed first, under `SignInGuard` as a start does (`Renewed`), for every read, on an account home Daoris owns, and never skipped: Orca never refreshes a login from a usage read, because a Claude refresh token is
  single-use and a process it does not own may hold it. Daoris's own homes differ: every Claude process on them goes through the guard, which serializes renewals per account, and the bytes held before a renewal are put back if it emptied the
  file (an emptied, restored file is never a sign-out); an idle account's login is almost always near expiry, so skipping it would leave every reading stale. The machine account (the owner's own Claude Code folder, which an interactive
  Claude Code shares and the guard does not serialize) is Orca's case: it is read while its token is fresh, and while it is expiring it is not renewed, the press included, and says it updates the next time Claude runs.
  A login that cannot be renewed (the access token lapsed and no refresh token, or its `refreshTokenExpiresAt`, in milliseconds or, below the year 2001 in them, seconds, passed; `SignInShape.Dead`) is recorded signed out, says to sign in again, and is never retried.
  A read that gets nothing carries a `UsageFailure` and its attempted source where there is a probe.
  `UsageFailureKind` holds the outcomes something produces today: a dead sign-in, one that needs a refresh, a limit, an
  unstartable CLI, an empty answer and unknown. A provider slice adds its transport, server and parse kinds with their first producer. Its `agents.read.*` words give the local reason in English and Chinese, including the
  account's wait, a backoff with the last failure, an exit code and redacted error line, and the read timeout.
  `UsageRead.Why` supplies those same words to the card's refusal, the `<id>/read-failed` row and the host log.
  `IAgents.WhyNoUsage` gives the last failure. `Redaction.Line` masks userinfo, token-shaped strings and machine paths
  in an exit's error line, up to 200 characters.
  The rows use the five-hour and weekly titles for those periods and say other durations in days, hours, minutes or seconds.
  Claude's per-model window titles keep their provider wording.
  A window past its reset reads free since then (a `window` row reading "Free", reset {at}, share 0, from `AccountJudge.Lapsed`),
  say until when a limited account waits (`WaitsOn`, `agents.account.waits.limit-until`) and when each window resets (`ResetWords`: a countdown in floored units and the clock in the machine's zone, the time alone today, else the weekday or date, in the row's `WaitsOn`; the page redraws
  it as the 30-second beat changes the words, which is at a minute, or past a day an hour), say the reading's age once for the account (`<id>/age`, `agents.window.age.*`, beside the plan), show a read in flight as
  `<id>/reading` and a read that gave nothing as `<id>/read-failed` beside the last reading, and mark the account `Accounts.Choose` would move to with the figure `next` on its row, which the line draws as a tag
  (only where a kind has two accounts that are on and signed in). The cards stand by the least `used` within a rank. The read many callers wait on runs under the fleet's own token and each caller
  waits with its own, so one caller's cancel never fails another's.
- **Who an account is signed in as** is read, for a signed-in account, from the profile the agent's own sign-in keeps beside its credential (`AgentAdapter.Identity`):
  Claude's `.claude.json` in the account's home (and, for the machine's own sign-in, the one beside its folder in the user's profile, the newer wins), its
  `oauthAccount`'s name, address and organisation, nothing else of the file; never the credential (`.credentials.json`, Codex's `auth.json`), so Codex, whose
  only file is its credential, is asked instead: its usage read sends the app-server `account/read` (`refreshToken: false`) and takes `result.account.email` (`UsageReads.CodexWho`; no display name, so the address names the card); a null account or an error is a word of none, and the plan stays the rate-limit read's. It is read when the account rows are built (Claude, again only once the file changed) or by the last usage read (Codex, kept in memory by `Accounts.Told`, gone with the process and forgotten at a sign-out or a new sign-in; the read waits for both answers in either order, within its bound, and takes the address even where the rate-limit read fails), and goes only to
  the account card (`AccountRows`); no fact, log or prompt holds it, and a missing or unreadable file or a failed read says nothing.
- **Limits** push: a recorded limit message makes the window full until its reset (reset plus two minutes; fifteen
  minutes of grace for a date-only reset; nothing past eight days; else sixty minutes). A model family's limit holds
  that family only.

```csharp
public sealed class Accounts                              // over FileStore, the clock and the adapters
{
    public IReadOnlyList<AccountView> List();               // facts plus the derived state; a view never carries the account's folder (a machine path)
    public AccountId? Choose(AgentId agent, string? family);
    public void Switch(AccountId account, bool on);
    public void AllowExtra(AccountId account, bool allowed);
    public Task ReadUsageAsync(AccountId account, CancellationToken ct);
    public void Record(AccountId account, RunFact fact);     // limit, signed out, start result
}
```

## Behaviours to prove (tests first, through the contract)

1. Each adapter's failure table, on the harvest's recorded messages: limit with each reset form, spend cap, signed out,
   transient, unread is fatal.
2. State derivation and choice, as tables, including the tie rule, off, extra billing and a stored wait.
3. The launch environment for each agent: what is dropped, what is set, the program resolved from an npm install.
4. Against the stub: a start says, ends its turn and ends Done; a resume continues the conversation (under its own
   account only); a limit, a sign-out and a crash each end with their kind, and a final answer that only mentions a
   failure ends Done; a cancel reaps the tree; a say after the agent exited between turns reads the exit and ends the run (a turn is the only thing a transport waits on); the tier asked, acknowledged and ran
   is reported.
5. The store: a write is whole or absent; a torn file reads its spare; a held lock names its holder.
6. The real set (tests marked `Real`, skipped unless `DAORIS_REAL_AGENTS=1`; programs from the toolchain of the home
   `DAORIS_HOME` names; the machine's own sign-in): Claude through its ACP adapter builds on a
   scratch repository, commits and ends its turn with its tier reported; Codex through its adapter reads read-only and
   answers `PASS` last; Claude's usage read answers its windows. Each recorded shape is also a table test from
   `Recordings/` (played back through the stub), never from a sentence a test author wrote.

## The toolchain (the agents' programs, updated by Daoris itself)

- `toolchain.json` in the home records per kind `{ package, version, path, cli, previous }`; `Toolchain` reads it at every launch (a switch is
  seen by a running host's next start) and `AgentFleetOptions.Toolchain` is how a fleet finds each kind's program. A kind that ships as a
  package (`AgentAdapter.Package`: Claude's and Codex's adapters) with no record cannot start a run and says `agent update <kind>`; a sign-in of
  such a kind does not install it (`UnstartedKind.NotInstalled`, said on its card): the provider list does, through `AdapterJobs` (the toolchain's own update, one job per kind with its cancel, its
  version, and its failure in catalogue words, whatever the installer threw being the host log's); a kind that has none starts its program as it is named. `cli` is the agent's own program found in the same install (`FindCli`: Claude's platform package
  of its SDK, Codex's CLI package, which the adapter depends on).
- `ToolchainUpdater` over an `IToolInstaller` (`NpmInstaller`: `npm view <package> version` and `npm install --prefix <folder>
  <package>@<version> --ignore-scripts`, no shell, each bound by a timeout, every line to the host log; `FolderRegistry`, the tests' folder
  standing for a registry) installs into `<home>/toolchain/<kind>/<version>/`, starts the program for an ACP `initialize` handshake alone
  (no session, no model turn), and only after it answers switches the record, keeping the version it replaces as `previous` and removing
  every older one except a version a running agent was started from (the process records name the programs; it goes at the first update
  after that agent ends). A version is a plain semver, from `--version` or from `npm view` alike, and its folder must resolve inside
  `toolchain/<kind>/`; every delete of the updater checks the same first, and an update that fails the check refuses and deletes nothing. A
  failed install or handshake removes what it installed, leaves the record as it was and says why. `RollbackAsync` shakes hands with the
  previous version first (a refusal changes nothing), then swaps `previous` and current, so a second one undoes the first. Changes of one kind (a
  console `agent update`, the provider list's install and update, a rollback) go one at a time, so the second reads the record the first left.

## Slices

1. Kernel slice 1; the Agents contract; adapters' tables; accounts state and choice; the launch environment. Pure or
   file-level, no agent process.
2. The transports, the stub, runs, usage reads, resume; the real smoke.

Slice 2 as built (`AgentFleet : IAgents`, `AcpTransport`, the stub agent, now `StubAgent` in `Daoris.Testing`; the served tools are `ServedTools`, which every transport uses and none duplicates):

- A run ends when its agent fails (the failure's facts, then `Ended`), when the caller cancels (`Cancelled`) or finishes
  (`FinishAsync`, `Done`); a clean turn is `TurnEnded` and the run waits for `SayAsync`. `TurnEnded` is emitted first;
  the account's usage is then read off the turn path, at most once per five minutes per account, and its `Used` fact comes
  after (dropped if the run has closed by then; the read is recorded into the account either way).
- The last message of a turn with no tool step after it is read as above (anchored, limit and sign-out only). The ran
  model comes from the prompt result's `_meta.quota.model_usage[]`: the entry that used the most tokens (a side call to a
  small model may come beside it); both adapters and the stub send it. The config ids are the ones the session's
  `configOptions` name by category (`model`, `thought_level`): Claude `model` and `effort`, Codex `model` and
  `reasoning_effort` (a session open, new or resumed, returns them); an agent that offers none leaves the tier asked and not
  acknowledged, as does one that rejects `set_config_option` (-32602), and the open goes on. `Acknowledged` is the
  option's `currentValue` in the answer. An ask names its tool by
  name (`_meta.claudeCode.toolName`, else `name`). A call with neither is asked with no name, never by its title, a label anyone may write. A call of a tool the run serves, which Claude's ask mode asks
  about too, is Daoris's own: the transport allows it and `AskPermission` never hears it. The ask must show the server is the one the session was given
  (`AcpShapes.Served`): on Claude `mcp__daoris__<tool>` with `_meta.claudeCode.mcpServer {name: "daoris", source: "dynamic"}`, so a server named
  `daoris` the agent configured itself is asked. A name the run does not serve is asked.
- What a turn reports as it runs (window slice 15): `ContextNow` from `usage_update`, `ToolCalled` as a call moves (one reading of its
  status, `AcpShapes.Call`, `Opener` names the call that started the helper which made it, for tracing only: a helper is the session, `32-helpers.md`), `ServerGiven`, and Claude's live windows as `Used`. A prompt result that holds
  usage is `TurnTokens` whatever its stop (a refusal, a limit, the agent's own cancel), and so is one that comes after another ending settled its turn;
  a turn that gave none adds nothing. A window read, the probe's or a live one, is placed by one rule (`UsageReads`): no reset and nothing
  used resets a full length from now, no reset with use is left out, and a reset that is no time in unix seconds (milliseconds, say) leaves
  its window out, said once, never thrown.
- A program the toolchain records starts as it is named: a `.js` as node plus the script, an extensionless path as the `.cmd` (an npm
  shim, resolved to node plus its script) or the `.exe` beside it on Windows.
- Recorded (claude-agent-acp 0.109.1 and codex-acp 2.12.1, 2026-12-01, the latter now kept only for its `account/rateLimits/read` answer in `codex-usage-2.12.1.json`: Codex is driven over its app-server; re-read on claude-agent-acp 0.113.0, unchanged, so its file is now `claude-acp-0.113.0.json`,
  whose `askMode` (the ask mode and a served tool's ask) was recorded on 0.114.0, 2026-12-02; the harvest sheet): `authMethods`, the auth-required
  error, the config ids, Claude's `get_usage` answer (the windows are under `rate_limits`) and Codex's
  `account/rateLimits/read` answer and the plan each names, the tier a turn reports, and (2026-12-02, under `turns`) what a turn reports as it runs: `usage_update` (the context; Claude's live windows), `tool_call` (MCP calls by server and tool) and the result's tokens. Not recorded, so guessed and tested against a scripted
  stand-in only: the shape of the `sessionFailure` capability (a boolean under
  `clientCapabilities`; the adapters ignore it), the words of a refusal on a turn. Models of the two kinds are not listed (empty means any); the stub offers two.
- The stub is not in the shipped adapter list: the tests register it (with a second stub agent and one that
  offers no model list and plays back a recording from `replay.json`).
- On Windows a process is made inside its job, the job named at its creation, suspended until its record is written (`Child` in Hal, from
  the old `HeldChild`), so neither it nor a child it makes is ever outside the job, and a host that ends mid-start leaves nothing (one made
  first and joined after was left suspended in no job by a host that ended between the two); its three streams are the host's own pipes.
  Elsewhere there is no job and the process starts as the platform starts it.
- The Daoris assistant (`Assistant`, window slice 8, `13-window.md`, D393) is root’s conversation with one agent cast as the `assistant` role: the tools it is
  served act when called and answer in text, its harness runs in the mode its row says (`Modes.Of`, which a line's builder uses too), and its permission asks are her line's asks (`Asking.PermitAsync`, the one ruler); it also judges *Get started*.
- `StartRequest.Mode` is Own (the default), Ask, Full or Read, each but Own set as the agent's own mode
  (above); a start in a mode the agent has not is refused with its reason. What a mode's asks come to is, for an ACP agent, the adapter's (`AgentAdapter.Ran`): Claude's `auto`
  and any mode it does not name decide alone; for Codex, what its thread's open reply gives (`CodexShapes.AskingOf`, the Codex transport above), where its own `auto_review`
  lets through what it finds safe. Whether its own settings allow some acts unasked is read where Claude's adapter reads them (`settings.js` in claude-agent-acp):
  the account's `settings.json`, the working directory's `.claude/settings.json` and `.claude/settings.local.json`, and the managed policy file. A
  `current_mode_update` or `config_option_update` after the open is a `ModeChanged` fact. A run also hands on
  `MessageEnded` when the agent's message is cut by a call, so a starter can read its last message alone.

## Cut-over (after slice 2, on root-agreed rebuild rule D379)

Deleted in one change: `src/Daoris.Desktop/Daoris.Desktop.Driver/Agents/` and the account parts of `Settings/`, their
tests in every project, their fixtures, `docs/areas/agents-and-harnesses.md`, and every open backlog row that repairs
them. From this change the old tree no longer builds and is not checked. The census records the cut-over.

## The scheduler's door (kernel slice 8, landing (b), `30-scheduler.md`)

`AgentFleet.Admit(request, Seating)` (session, repository, role, patience) refuses first what the start would be refused for (and, where no account is named or owed, a start
with none of its agent open), then queues a `session` ask with the scheduler and gives its `Ticket`, which nobody need await; `AgentFleetOptions.Scheduler` is the host's. A start
given the granted place (`StartRequest.Admitted`) holds it until the run ends (`RunCore.End`: a cancel, a finish or a failure; a line parks a part that has nothing to tell by finishing its run, and a say to an agent that
exited between turns reads the exit and ends the run) and gives it back where it fails; a start nobody admitted (the assistant's turn) is never asked and never waits. A session teaches what it took (its memory and processors) at a
cancel or a finish, never at a failure. Readers and holders ask through `InquiryAsk` (`Session`, `Repo`, `Role`, `Patience`) and await the grant.
An account's limit is not the scheduler's. A run that ends cancelled clears its account's failure count, as one that finishes does.

## Accounts, the owner's way

An account has no name to add: its key is an id (`acct-xxxxxxxx`) and `Accounts.Add(agent, folder)` takes none. `AccountFact` holds `Label` (the owner's, set by `Rename`, empty clears it) and `Number` (its place among its kind, 1 and up; numbers are not reused: the file keeps the highest each kind issued, so a removed account's number stays spent). `Accounts.Remove` deletes the record and the account's own folder (Daoris's copy of its sign-in), and for an account that uses the machine's own sign-in only the record, never the agent's folder; a start pinned to a removed account is refused as one switched off is, so a line falls back as its Decider does; `AccountView.Tag` (the agent's display name and the number: `Claude Code 1`, `Codex 1`; the command form `claude-code #1` finds it too) is what names it outside the window: the host log, fleet errors, facts and part rows of the lines (`SessionManagerOptions.AccountTag`), the console's sign-in words and rows, the assistant's brief and tools, the set-up rows. The name the card takes from the sign-in is the display name, else the address (`AccountIdentity.Label`); the organisation is in the full "Signed in as" row alone. A label is at most 60 characters with control, bidi and line characters removed. Who it is signed in as (`AccountIdentity`) and the label appear only in the account card's `<id>/name` and `<id>/identity` rows' details. A record is read as it is (D379's rebuild keeps no reader for an older shape): one with no number sits beside the others and hides none of them, and a write keeps them all. A sign-in stopped at the fleet's time limit (`AgentFleetOptions.SignInTimeout`) says that limit (`SignInStopped.Limit`), and one backoff (`Backoff`, 1, 2, 4, 8, 16 minutes) serves the account's retry time and the fleet's read.

Where a kind ships as an adapter package, its card says it is not installed and offers no sign-in: the provider list installs it first (`AdapterJobs`: *Install*, then *Update*, each with progress and *Cancel*; a cancel deletes what the install laid down, so no record is made) and then signs in. A sign-in that ends with no word from the agent says why on its card (`SignInStopped`: no login offered, the browser login unable to start with no device-code login either, the login failing, the agent ending, no completion in the ten minutes, another Codex account signing in). `AgentInfo` carries the package and whether the kind keeps a sign-in of the machine's own.

Can Claude Code speak ACP itself? Not as measured: `claude --version` (2.1.336) and `claude --help` name no ACP mode; its non-interactive protocol is its own `stream-json` over stdio (`-p --input-format stream-json --output-format stream-json`), which is what the usage read uses. ACP comes from the adapter package `@agentclientprotocol/claude-agent-acp`, which wraps Claude's agent SDK. The adapter is plain npm files installed with `--ignore-scripts` into `toolchain/<kind>/<version>/`, so it could be shipped with the app or installed ahead (a first-run copy into the toolchain, with the handshake as now); it needs Node at run time either way.
