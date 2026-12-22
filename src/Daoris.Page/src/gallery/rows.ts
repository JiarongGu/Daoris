import type { AccountView, CastVerdict, OpenReply, Permission, PermissionReceipt, PressReply, RoleCast, RolePermissions, Row, ScopeGroup, SessionSection, ResolvedSetting, WindowStatus, Words } from "../gen/views.ts";
import { Store, type Pane } from "../core/store.ts";
import { homes } from "./frames.ts";
import { sessionEdits } from "../core/press.ts";

export const held = "2026-12-01T12:00:00Z";
export const impactReads = new Map<string, () => Promise<string[]>>();
const at = "2026-12-01T11:52:00Z";
const orchard = { provider: "Orchard", model: "Spring", effort: "high", account: "team" };
const wait = { key: "state.waiting-for-exit" };
const earlier = { seq: 11, commit: "b6208def", tree: "697cf3fe", head: "b8d3a14c", merged: false };
const pin = { seq: 22, commit: "d1ec391e", tree: "b1517cd4", head: "a63021fc", merged: true, command: "ship" };
const result = { commit: pin.commit, tree: pin.tree, round: 1 };
const proof = { state: { key: "views.land.landed" }, line: "main", commit: pin.commit, tree: pin.tree,
  head: "f367b275", paths: [], proof: { key: "views.land.content" } };
const dates = { name: "dates", run: "check dates", minutes: 10 };

// Runtime replies for the saved roles and the edits in the accounts interaction.
const incomplete = { discovered: false, models: [], canSave: false, saveProblem: "roles.resolve" };
const autumn = { discovered: false, canSave: true, problem: "accounts.signingIn",
  models: [{ name: "Autumn", unavailable: "accounts.signingIn" }] };
const night = { account: "night", discovered: true, canSave: true, models: [{ name: "Spring" }, { name: "Summer" }] };
const day = { ...night, account: "day", problem: "accounts.notOffered",
  models: [{ name: "Spring" }, { name: "Summer", unavailable: "accounts.notOffered" }] };
const builder = (account: string, model?: string): RoleCast => ({
  role: "builder", cast: { provider: "Meadow", account, model: "Summer" },
  next: [{ provider: "Grove", model: "Autumn" }, { provider: "Meadow", model }],
});
const defaults: RoleCast = { cast: {}, next: [] };
const saved = builder("day", "Summer");
const castKey = (value: RoleCast) => JSON.stringify(value, ["role", "cast", "next", "provider", "account", "model", "effort"]);
const casts = new Map<string, CastVerdict[]>([
  [castKey(defaults), [incomplete]],
  [castKey(saved), [day, autumn, day]],
  [castKey(builder("night", "Summer")), [night, autumn, night]],
  [castKey(builder("night")), [night, autumn, { ...night, canSave: false, saveProblem: "roles.resolve" }]],
  [castKey(builder("night", "Spring")), [night, autumn, night]],
]);

const fix = { before: earlier, checks: [dates], session: "7", submitted: pin };
export function row(id: string, kind: string, fields: Partial<Row> = {}): Row {
  return { id, kind, words: { key: "views." + kind }, version: 1, children: [], acts: [], at, since: at, evidence: { seq: 9 }, ...fields };
}
function session(session: string, brief: string, latest: string, section: SessionSection, state: string): Row {
  const request = { session, role: "reviewer", lessons: [], brief, folder: "/work/garden", place: { names: [] }, readOnly: false, readerDoors: [], readerMay: [], avoid: [] };
  return row("session/" + session, "session", {
    text: brief, latest, folder: request.folder, section, detail: { key: "views.state." + state },
    evidence: { seq: 14, request, resolved: orchard, attemptNumber: 1, profileHash: "e8c101", givenHash: "c615d7" },
  });
}

// Capture and server-rendered tests start with the same place, drafts and replies.
export async function openFixture(id: string, frame: (paint: () => void) => void = requestAnimationFrame) {
  const store = fixture(id, frame);
  await store.open({ place: id.startsWith("settings") ? "settings" : homes.includes(id) ? "home" : "session/7" });
  if (id === "machine" || id === "usage") store.actions.edit("monitor", { kind: id });
  if (id.startsWith("inspect-")) {
    const tab = id === "inspect-changed" ? "file" : id.slice(8) as Pane["tab"];
    store.choosePane({ tab, path: ["changes", "preview", "file"].includes(tab) ? "calendar.md" : undefined });
    store.actions.edit("session/7", { text: "Keep the greenhouse dates." });
  }
  if (id.startsWith("settings")) {
    const panel = id.slice("settings-".length);
    if (["roles", "accounts"].includes(panel)) store.actions.edit("settingsSearch", { kind: panel });
    if (["permissions", "grants", "history"].includes(panel)) {
      store.actions.edit("settingsSearch", { kind: "permissions", key: panel === "history" ? "history" : "" });
      await store.editor.inspect(panel === "grants" ? "machine.grants" : "machine", undefined,
        { permissionRole: "builder", requestKind: panel === "permissions" ? "act.publish@1" : undefined });
    } else await store.editor.inspect(["settings-conflict", "settings-rejected"].includes(id) ? "workspaces/garden" : "machine");
    if (id === "settings-conflict") store.editor.edit({
      scope: "workspaces/garden", replaces: "earlier", text: '{"version":1,"defaults":{"instructions":"夏天"}}',
    });
  }
  if (id === "preview" || id === "missing" || id.startsWith("meadow-")) {
    store.actions.edit("home", id.startsWith("meadow-")
      ? { role: "builder", folder: "/garden", text: "Remember the word violet. Call hand_back once with the result violet." }
      : { role: "reviewer", folder: "/garden", text: "Check the planting calendar" });
    await store.actions.run("home", 1, "preview");
  }
  if (["queued", "ask", "refused", "retry", "receipt"].includes(id))
    store.actions.edit("session/7", { text: "Also check the dates in the greenhouse log." });
  if (id === "refused" || id === "retry") await store.actions.run("session/7", 1, "send");
  if (id === "task-open") {
    const destination = { repository: "garden", folder: "/work/garden", branch: "main" };
    store.actions.edit("home", { ...destination, task: true, role: "writer", title: "Repair the calendar", text: "Keep last year's dates." });
    await store.tasks.requirements("home", destination).preview();
  }
  if (id === "task-steer") store.actions.edit("task/2", { kind: "redirect", subtree: true, tree: 18, text: "Use the dates in the log." });
  if (id === "task-split") store.actions.edit("task/2", { kind: "split", ordered: true, parts: [
    { title: "Frost", role: "writer", brief: "Add the first frost." },
    { title: "Update", role: "reviewer", brief: "Check the changes.", tasks: ["4"] },
  ] });
  if (store.read().status?.ready && store.read().refusal) throw new Error("Could not open the fixture.");
  return store;
}

export function fixture(state: string, frame: (paint: () => void) => void = requestAnimationFrame) {
  const exiting = state === "exit";
  const evidence = state === "evidence";
  const handBack = state.startsWith("hand-back");
  // Meadow's driver reports no context limit and delivers no refusal reason; Orchard's does both.
  const meadow = handBack || state.startsWith("meadow-");
  const limit = meadow ? undefined : 8192;
  const resolved = meadow ? { provider: "Meadow", model: "Spring", effort: "high", account: "day" } : orchard;
  const active = session("7", "Check the planting calendar", "The autumn dates have moved.", "active", exiting ? "Stopping" : "Working");
  active.acts = ["send", "interrupt", "stop"];
  if (exiting || state === "stopped") {
    active.acts = ["resume"];
    active.detail = exiting ? wait : { key: "views.state.Stopped" };
    if (!exiting) active.section = "earlier";
  }
  if (state === "queued") active.queue = ["offered", "queued"].map((stage, i) => ({
    number: 8 + i, text: i ? "Include the late frost." : "Check last year's notes.",
    state: { key: "status." + stage }, author: { key: "views.entry.message" },
  }));
  const next = state === "probe" ? "2026-12-01T12:07:00Z" : "2026-12-01T13:00:05Z";
  if (evidence || state === "limit" || state === "probe") {
    const probe = state === "probe";
    active.acts = ["send", "stop"];
    active.detail = { key: probe ? "views.probe" : "views.reset" };
    active.attemptAt = { key: probe ? "views.probeAt" : "views.attemptAt" };
    if (probe) active.missingReset = { key: "views.unreported" };
    active.evidence.waitReason = { key: "status.limit" };
    active.until = next;
    active.limit = active.evidence.waiting = { session: "7", account: "team", reason: "limit", next,
      until: probe ? undefined : "2026-12-01T13:00:00Z", attempt: 1, probe };
  }
  const sessions = state === "empty" ? [] : [active,
    session("4", "整理花园笔记", "Should I include the greenhouse?", "needsYou", "WaitingOnPerson"),
    session("2", "Irrigation log", "Recorded the new readings.", "earlier", "Done"),
    session("1", "Seed inventory", "Missing stock count", "earlier", "Failed")];
  if (state === "navigation") for (const row of sessions) {
    const id = row.evidence.request!.session;
    row.navigation = { position: 8, archived: id === "1", pinned: id === "7", muted: id === "2", group: "Green team",
      seen: id === "4" ? 0 : 8, completed: 8, unread: id === "4" };
    row.evidence.request!.place.repository = "garden";
  }
  const always = { key: "always", args: { scope: handBack ? "machine" : "garden" } };
  const settled = (choice: Words) => ({
    revocations: [],
    retained: [],
    outcome: { key: choice.key === "refuse" ? "views.declined" : "views.allowedOnce" },
    grant: choice.key === "always" ? { key: "views.allowedAlways", args: choice.args } : undefined,
  });
  const card: Permission = { seq: 28, version: 101, gate: 27, held: 26, kind: "act.publish@1", subject: "calendar",
    action: { key: "views.action", args: { name: "publish" } },
    deliversRefusalReason: !meadow,
    session: state === "home" ? "4" : "7", input: "Publish the autumn planting dates.", doors: ["all"],
    deadline: "2026-12-01T12:10:00Z", choices: [{ key: "once" }, { key: "refuse" }, always] };
  if (handBack) {
    active.evidence.resolved = resolved;
    card.kind = "act.hand_back@1";
    card.subject = "7";
    card.doors = ["hand_back"];
    card.action = { key: "door.handBack" };
    card.prompt = { key: "views.handBack" };
    card.input = "Move the autumn planting date to March 21.";
  }
  const closedCard = { ...card, version: 0, choices: [], prompt: undefined };
  const expired = state === "expired", pending = state === "pending";
  const choice = state === "denied" || state === "hand-back-refused" ? { key: "refuse" }
    : state === "hand-back-allowed" ? { key: "once" } : always;
  let status: WindowStatus = {
    stream: 1, revision: 1, ready: state !== "replay" && state !== "approval-replay",
    restart: state === "restart" ? { revision: 1, text: "Session 7 · Record unavailable" } : undefined,
    asks: ["home", "ask", "approval-replay", "hand-back"].includes(state) ? [card] : [],
  };
  let receipts: PermissionReceipt[] = ["pending", "receipt", "denied", "reduced", "late", "expired", "hand-back-refused", "hand-back-allowed"].includes(state) ? [{
      card: closedCard, choice: expired ? undefined : choice, late: state === "late" ? 33 : undefined,
      ...(expired || pending ? { revocations: [], retained: [], outcome: { key: expired ? "views.ended" : "views.pending" } }
        : settled(state === "reduced" ? { key: "once" } : choice)),
      word: expired ? "kernel.timed_out" : undefined,
      text: state === "denied" ? "Check the dates first." : state === "reduced" ? "The scope changed during approval. Allowed once." : undefined,
    }] : [];
  if (state === "settings-history" || state === "settings-permissions") {
    const answer = { key: "always", args: { scope: "machine" } };
    receipts.push({ ...settled(answer), choice: answer, author: { key: "views.entry.message" },
      card: { ...closedCard, askedAt: at, role: "builder", declarations: { all: { kind: "act.*", is: "own" } } },
      answeredAt: "2026-12-01T11:52:27Z", decidedAt: "2026-12-01T11:52:28Z", grantedAt: "2026-12-01T11:52:28Z",
      revocations: [{ door: "all", seq: 52, at: held }] });
  }
  if (state === "hand-back-allowed") {
    const earlier = { ...closedCard, seq: 18, gate: 17, held: 16, input: "Move the date to April 1." };
    const refusal = { key: "refuse" };
    receipts.push({ card: earlier, choice: refusal, ...settled(refusal) });
  }
  const entry = (kind: string, text: string, n: number) => row("entry/" + n, "entry", {
    text, words: { key: "views.entry." + kind }, evidence: { seq: n, entry: { n, kind, text, pinned: false } },
  });
  let retries = 0, groupBy = "attention", revision = 18, seq = 1;
  let continuations = 0, proofs = 0;
  const store = new Store(async ({ place, tail }): Promise<OpenReply> => {
    if (!status.ready) return { status, refusal: { words: { key: "views.replaying" } } };
    if (state === "restart" && tail) {
      if (++retries === 1) return { status, refusal: { words: { key: "views.restarting" } } };
      if (retries === 2) throw Error("timeout");
      if (retries === 3) status = { ...status, stream: 2, revision: 2 };
    }
    const selected = sessions.find(s => s.id === place);
    const session = selected?.evidence.request?.session ?? "";
    const transcript = !selected ? [] : [
      ...(!tail ? [row("earlier", "earlier", { words: { key: "views.earlier", args: { number: "1" } } })]
        : [entry("instructions", "Read the garden log first.", 1)]),
      entry("brief", selected.evidence.request!.brief, 2),
      row("attempt", "attempt", { words: { key: "views.attempt", args: { number: "1" } }, evidence: {
        seq: 3, attempt: { session, consumer: 4, role: "reviewer", attempt: 1, serves: false, place: { names: [] }, fallback: false },
        resolved, profileHash: "e8c101", givenHash: "c615d7" } }),
      row("run", "run", { words: { key: "views.run", args: { number: "1" } }, state: { key: "status.open" },
        wait: exiting ? wait : undefined, evidence: { seq: 4, how: { key: "status.cold" }, opening: { session, run: 1, provider: resolved.provider,
          cast: resolved, how: "cold", seeding: "plain", sent: [], window: [], pinned: true, seeded: true, fill: 127, limit } } }),
      row("turn", "turn", { words: { key: "views.turn", args: { number: "1" } }, state: { key: "status.yielded" },
        detail: { key: "views.ran", args: { model: "Summer", effort: "medium" } },
        evidence: { seq: 5, turn: { session, run: 1, turn: 1, input: 2 }, requested: resolved,
          ran: { ...resolved, model: "Summer", effort: "medium" }, usage: { input: 213, output: 87 } } }),
      entry("thought", "Compare both sides of the equinox.", 3),
      row("act", "act", { state: { key: evidence ? "status.cutoff" : "status.done" }, detail: evidence ? { key: "views.unknown" } : undefined,
        evidence: { seq: 7, action: { key: "status.read" }, caught: { key: "status.seen" }, intent: { session, class: "read", caught: "seen",
        act: { id: "check", run: 1, turn: 1 }, input: "calendar.txt" }, entry: { n: 4, kind: "result", text: "March 21", pinned: false } } }),
      entry("text", selected.latest!, 5),
      { ...entry("message", "Check the notes for March too.", 6), state: { key: "status.taken" } },
      state === "stream" ? row("stream", "stream", { text: "I found the first frost date in…" }) :
        entry("partial", "The two dates differ by", 7),
      ...(active.limit ? [row("limit", "limit", { words: { key: "views.limit.waiting" }, wait: active.detail, until: next,
        attemptAt: active.attemptAt, missingReset: active.missingReset,
        evidence: { seq: 10, waiting: active.evidence.waiting, waitReason: active.evidence.waitReason } })] : []),
    ];
    if (selected === active && handBack) {
      const answer = receipts[0]?.choice;
      const returned = answer && answer.key !== "refuse";
      active.detail = { key: returned ? "views.state.Done" : answer ? "views.state.WaitingOnPerson" : "views.state.Acting" };
      active.acts = returned || !answer ? [] : ["send", "stop"];
      active.section = returned ? "earlier" : answer ? "needsYou" : "active";
      if (returned) active.evidence.close = { session, result: card.input };
      const run = transcript.find(r => r.kind === "run")!;
      const turn = transcript.find(r => r.kind === "turn")!;
      if (returned) {
        run.state = { key: "status.closed" };
        run.evidence.exit = { session, run: 1, reason: "closed by the runtime", cause: "runtime", runtimeReason: true };
        run.evidence.cause = { key: "status.runtime" };
        run.evidence.exitReason = { key: "status.closed by the runtime" };
      }
      if (!answer) turn.state = { key: "status.running" };
      transcript.splice(transcript.indexOf(turn) + 1);
      transcript.push(entry("text", active.latest!, 3),
        row("return", "act", { state: { key: returned ? "status.done" : answer ? "status.refused" : "status.pending" },
          evidence: { seq: 26, action: { key: "status.door" }, caught: { key: "status.decided" },
            entry: answer ? { n: 4, kind: "result", text: returned ? "handed back" : "Please check April.", pinned: false } : undefined,
            intent: { session, class: "door", door: "hand_back", input: card.input!, caught: "decided",
              act: { run: 1, turn: 1, id: "door:c" } } } }));
    }
    if (selected && state === "turns") {
      transcript.splice(-1, 1,
        row("model-only", "turn", { words: { key: "views.turn", args: { number: "2" } },
          detail: { key: "views.modelOnly", args: { model: "Autumn" } }, state: { key: "status.yielded" },
          evidence: { seq: 11, turn: { session, run: 1, turn: 2, input: 6 }, requested: resolved,
            ran: { provider: resolved.provider, model: "Autumn" } } }),
        entry("text", "The March notes agree.", 7), entry("message", "Check April too.", 8),
        row("unreported", "turn", { words: { key: "views.turn", args: { number: "3" } },
          detail: { key: "views.noReport" }, state: { key: "status.running" },
          evidence: { seq: 14, turn: { session, run: 1, turn: 3, input: 8 }, requested: resolved } }));
    }
    if (selected && state === "history") {
      const history = Array.from({ length: 82 }, (_, n) => entry("text", `Observation ${n + 1} · March log`, n + 8));
      transcript.shift();
      transcript.push(...history);
      const omitted = transcript.length - (tail ?? 50);
      if (omitted > 0) transcript.splice(0, omitted, row("earlier", "earlier",
        { words: { key: "views.earlier", args: { number: String(omitted) } } }));
    }
    if (selected === active && state === "hand-over") {
      // The person handed the waiting conversation to the role's next maker; the first report names who took over.
      active.acts = ["send", "stop", "move"];
      active.section = "needsYou";
      active.detail = { key: "views.state.WaitingOnPerson" };
      active.evidence.resolved = { provider: "Meadow", model: "Spring", effort: "high" };
      transcript.push(row("handover", "limit", { words: { key: "views.limit.handover" },
        detail: { key: "views.move.ran", args: { from: "Orchard · Summer", to: "Meadow · Spring" } },
        evidence: { seq: 30, move: { session, from: resolved, to: active.evidence.resolved, why: "agent", pinned: false, except: [], byPerson: true } } }),
        entry("text", "April matches March; the autumn dates stand.", 9));
    }
    if (state === "ask") active.acts = status.asks.length ? ["stop"] : ["send", "interrupt", "stop"];
    const rows = [row("sessions", "list", { groupBy, children: sessions.map(s => s.id) }), ...sessions, ...transcript,
      row("place/" + place, "page", { children: transcript.map(r => r.id),
        detail: state === "empty" ? { key: "empty" } : undefined })];
    if (state === "navigation" && place === "session/7")
      rows.push(row("panels", "panels", { children: ["panel/journal"] }), row("panel/journal", "panel", {
        panel: { title: "Planting journal", text: "# March\nCheck the greenhouse.", file: "journal.md", target: "session/4" },
      }));
    if (selected && state.startsWith("inspect-")) rows.push(row("task/2", "task", { text: "Review the changes" }));
    if (place === "settings") rows.push(row("settings", "settings", { acts: ["read", "write"] }));
    if (selected && state === "inspect-terminal") rows.push(row("terminal/7", "terminal", {
      terminal: { operation: "command-1", argv: ["node", "calendar.js"], truncated: false },
      text: "Checking the calendar…\n24 entries.\nWhich month?", acts: ["input", "eof", "cancel"], state: { key: "terminal.running" },
    }));
    if (state === "usage") rows.push(row("usage/2", "usage", { usage: {
      day: at.slice(0, 10), provider: "Grove", account: "day", repository: "garden", role: "builder",
      model: "Autumn", input: 213, output: 0, readings: [
        { session: "7", turn: 1, at, ended: at, input: 213, output: 0, cost: { currency: "USD", amount: "0.0081" } },
        { session: "7", turn: 2, ended: at },
      ],
    } }));
    if (["account-menu", "settings-accounts", "settings-roles", "usage", "machine"].includes(state)) {
      const base: AccountView = { name: "day", enabled: true, phase: "signedIn", identity: "Garden", readAt: at,
        ready: true, busy: false, canConnect: true, models: ["Spring", "Summer"], usage: [] };
      rows.push(row("accounts", "accounts", { acts: ["inspect", "login", "cancel", "refresh"], providers: [
        // Four drivers that differ in what they can do: Meadow reports windows in percent that reset together, Grove reports a
        // quota with overage and signs in by a link, Brook has no sign-in at all, and no installed driver serves Heath.
        { provider: "Meadow", ignoreCase: true, variables: ["PATH"], reported: [], sharedResets: [{ at: next, accounts: [
          { name: "day", windows: ["meadow/300m"], turn: false }, { name: "night", windows: ["meadow/10080m"], turn: true },
        ] }], homeVariable: "MEADOW_HOME", accounts: [
          { ...base, models: ["Spring"],
            usage: [{ at, percent: true, quota: { window: "meadow/300m", status: "allowed", blocks: false, utilization: .35, resets: next } }] },
          { ...base, name: "night", identity: "Orchard", phase: "limited", ready: false, limit: { at, resets: next },
            usage: [{ at, percent: true, quota: { window: "meadow/10080m", status: "rejected", blocks: true, utilization: 1, resets: next } }] },
        ] },
        { provider: "Brook", ignoreCase: false, variables: ["PROFILE"], reported: [], sharedResets: [], accounts: [
          { ...base, name: "local", canConnect: false, phase: "noSignIn", identity: undefined, models: undefined },
        ] },
        { provider: "Heath", ignoreCase: false, variables: [], reported: [], sharedResets: [], problem: { key: "accounts.noDriver" }, accounts: [
          { ...base, name: "dawn", ready: false, canConnect: false, phase: "unchecked", identity: undefined, models: undefined },
        ] },
        { provider: "Grove", ignoreCase: false, variables: ["PATH"], reported: [], sharedResets: [], homeVariable: "GROVE_HOME", accounts: [
          { ...base, identity: undefined, ready: false, phase: "signingIn", busy: true, models: undefined,
            prompt: { link: "https://example.org/login", code: "ABCD" } },
          { ...base, name: "night", ready: false, phase: "expired", models: ["Autumn"],
            usage: [{ at, percent: false, quota: { window: "five_hour", status: "allowed_warning", blocks: false, utilization: .89, overage: "allowed" } }] },
          { ...base, name: "extra", ready: false, identity: undefined, enabled: false, phase: "signedOut", models: undefined },
        ] },
      ] }));
    }
    if (!selected && (state === "dependencies" || state === "task-output")) {
      const fresh = { key: "map.fresh" };
      const location = { repo: "garden", path: "package.json", line: 8, source: "npm", freshness: fresh, commit: "a12b345", blob: "ab7819f" };
      const coverage = { repo: "garden", analysed: true, excluded: 4, notes: [], readers: { npm: 1 }, unreadable: [], unread: { ".ts": 5 } };
      const list = { kinds: ["package", "api"], providers: ["seeds"], unmatched: [], ambiguous: [], uses: [], usedBy: [], page: 0, pages: 1 };
      rows.push(row("map", "map", { children: ["map/garden", "map/seeds", "map/tools"] }),
        row("map/garden", "repository", { text: "garden", acts: ["refresh", "add"], state: { key: "map.analysed" },
          dependencies: { ...list, coverage: { ...coverage, at, commit: location.commit }, uses: ["map/edge"],
            unmatched: [{ surface: { kind: "package", key: "npm/rain" }, location, candidates: [] }] } }),
        row("map/edge", "dependency", { text: "seeds", acts: ["reject", "restore"], dependency: { id: "map/edge",
          edge: { consumer: "garden", provider: "seeds", surface: { kind: "package", key: "npm/seed-kit" } },
          consumed: [location], provided: [{ ...location, repo: "seeds", line: 2, commit: "cef243d" }],
          freshness: fresh, rung: { key: "map.pinned" }, locationPage: 0, locationPages: 1,
          history: [{ author: { key: "views.entry.message" }, action: { key: "map.pin" }, reason: "keep {raw}" }],
        } }),
        row("map/seeds", "repository", { text: "seeds", state: { key: "map.analysed" }, acts: ["refresh"],
          dependencies: { ...list, coverage: { ...coverage, repo: "seeds", commit: "cef243d", at }, usedBy: ["map/reverse"] } }),
        row("map/tools", "repository", { text: "tools", state: { key: "map.pending" }, acts: ["refresh"],
          dependencies: { ...list, coverage: { ...coverage, repo: "tools", analysed: false, readers: {}, excluded: 0, unread: {} } } }));
      const edge = rows.find(item => item.id === "map/edge")!;
      rows.push({ ...edge, id: "map/reverse", text: "garden", dependency: { ...edge.dependency!, id: "map/reverse" } });
    }
    if (!selected && (state === "board" || state.startsWith("task-"))) {
      const task = { repository: "garden", role: "reviewer", lessons: [], notes: [], branch: "main", folder: "/work/garden",
        affected: ["garden"], coverage: { key: "map.pending" }, retrospectives: [], noteCount: 0,
        revision: 18, passed: 0, steering: [], blockers: [], targets: [], materials: [] };
      const splitting = state === "task-split";
      const steering = ["pause", "stop", "redirect"].map(action => ({ action, single: true, count: 5 }));
      const acts = ["note", "split", "wait", ...steering.map(s => s.action)];
      if (state !== "task-output")
        rows.push(row("map/garden", "repository", { repository: { name: "garden", folder: task.folder, line: task.branch } }));
      const garden = rows.find(r => r.id === "map/garden")?.dependencies;
      const impact = garden && { affected: ["garden", "seeds"], coverage: garden.coverage, status: { key: "map.analysed" }, page: 0, pages: 1,
        edges: [rows.find(r => r.id === "map/edge")!.dependency!] };
      const holder = { key: "views.entry.session", args: { name: "7" } };
      rows.push(row("board", "board", { children: ["task/2", "task/1", "task/1.proposal"], words: { key: "views.board", args: { number: "7" } } }),
        row("task/2", "task", { text: "Planting calendar (#2)", children: ["task/4", "task/3", "task/5", "task/6"],
          acts: splitting ? acts : ["note", "pause", "stop", "redirect"],
          state: { key: splitting ? "views.task.working" : "views.task.waiting" }, detail: holder,
          task: { ...task, revision, brief: "Check the planting dates against the weather log.", holder: "session/7", steering, noteCount: revision > 18 ? 3 : 2,
            materials: [{ name: "weather.csv", text: "day,low\nSaturday,6\nSunday,3\n", revision: 2 }],
            targets: splitting ? ["4", "3", "5", "6", "1"] : [],
            blockers: splitting ? [] : [{ words: { key: "tasks.wait.task" }, target: "task/4" }, { words: { key: "tasks.wait.task" }, target: "task/3" }],
            notes: [...(revision > 18 ? [{ action: { key: "views.task.redirect" }, author: { key: "views.entry.message" }, text: "Check the frost dates." }] : []),
              { action: { key: "views.task.redirect" }, author: { key: "views.entry.message" }, text: "Keep the greenhouse dates." },
              { author: holder, text: "The autumn dates have moved." }] } }),
        row("task/4", "task", { text: "Soil readings (#4)", state: { key: "views.task.checking" },
          task: { ...task, brief: "Check the soil log against npm/seed-kit.", pin, previous: earlier, fix, impact, passed: 2,
            landings: [{ state: { key: "views.land.unknown" }, line: "main", commit: "b6208def",
              tree: "697cf3fe", head: "b8d3a14c", paths: ["garden/soil.csv"] }], requirements: [
            { ...result, name: "soil", run: "check soil", state: { key: "views.check.passed" } },
            { ...result, ...dates, state: { key: "views.check.failed" }, reason: "check exited 1.",
              output: "garden/soil.csv:3\n  02 Dec  8.2\n  <date>  7.9\nMissing date on line 3." },
            { ...result, name: "报表", run: "report", state: { key: "views.check.running" } },
            { ...result, name: "review", role: "critic", scope: "wide", state: { key: "views.check.passed" },
              review: { session: "7", provider: "orchard", family: "oak", model: "oak-4", effort: "high", revision: "761a", patch: "ac52",
                verdict: { key: "views.review.pass" }, findings: "The planting order fits the forecast.", fallback: false } },
            { ...result, name: "review", role: "critic", scope: "close", state: { key: "views.check.failed" },
              review: { session: "4", provider: "orchard", family: "oak", model: "oak-4", revision: "761a", patch: "ac52",
                verdict: { key: "views.review.fix" }, findings: "请保留第 3 行的日期。", fallback: true } },
          ] } }),
        row("task/3", "task", { text: "整理花园笔记 (#3)", state: { key: "views.task.waiting" },
          task: { ...task, brief: "请保留温室记录。", predecessor: "task/4",
            blockers: [{ words: { key: "tasks.wait.task" }, target: "task/4" }],
            after: { key: "views.task.after", args: { task: "Soil readings (#4)" } } } }),
        row("task/5", "task", { text: "Weather report (#5)", state: { key: "views.task.working" },
          detail: { key: "views.entry.session", args: { name: "4" } },
          task: { ...task, role: "writer", holder: "session/4", brief: "Record the frost dates.",
            blockers: [{ words: sessions.find(s => s.id === "session/4")!.detail!, target: "session/4" }] } }),
        row("task/6", "task", { text: "Harvest log (#6)", state: { key: "views.task.ready" }, acts: ["claim", ...acts],
          task: { ...task, role: "builder", brief: "Record the harvest.", targets: ["4", "3", "5", "1"], steering: steering.map(s => ({ ...s, count: 1 })),
            blockers: [{ words: { key: "tasks.wait.failed" }, target: "session/1", text: "No account ready for Orchard" }] } }),
        row("task/1", "task", { text: "Irrigation log (#1)", state: { key: "views.task.done" },
          task: { ...task, brief: "Review the missed readings from last week.", retrospective: { key: "views.record.retrospective" },
            proposal: "task/1.proposal" } }),
        row("task/1.proposal", "task", { text: "Irrigation log (#1.proposal)", state: { key: "views.task.done" },
          acts: ["note", "retrospective"], task: { ...task, brief: "Document the date format in the irrigation guide.",
            pin, previous: earlier, landings: [proof], passed: 1, requirements: [
              { ...result, ...dates, state: { key: "views.check.passed" }, output: "All dates present." },
            ] } }));
    }
    for (const receipt of selected ? receipts.filter(r => r.card.session === session) : receipts.slice(0, 1))
      rows.push(row("receipt/" + receipt.card.seq, "receipt", { receipt, evidence: { seq: receipt.card.seq } }));
    return { status, snapshot: { place, seq, rows } };
  }, frame, async () => ({
    fill: 127, limit, waiting: [], entries: [{ n: 2, source: "brief", words: { key: "views.entry.brief" }, text: active.text!, size: 17 }],
  }), async ({ row, version, verb, payload, operationId }): Promise<PressReply> => {
    const ok = { retryable: false };
    function update(current: Row, fields: Partial<Row>, from = current.version) {
      store.receive({ stream: status.stream, change: { seq: ++seq, remove: [],
        upsert: [{ ...current, ...fields, version: from + 1 }] } });
    }
    if (row === "terminal/7") {
      const current = store.read().rows.get(row)!;
      const next = verb === "cancel" && (payload as { operation: string }).operation === current.terminal?.operation
        ? { acts: ["run"], state: { key: "terminal.stopped" } }
        : verb === "run" && (payload as { text: string }).text === "node"
        ? { acts: ["input", "eof", "cancel"], state: { key: "terminal.running" }, text: "ready",
            terminal: { operation: operationId, argv: ["node"], truncated: false } } : undefined;
      if (!next) return { ...ok, refusal: { words: { key: "views.invalid" } } };
      update(current, next, version);
      return ok;
    }
    if (verb === "load") return { ...ok, load: {
      at, total: 17179869184, available: 8589934592, processors: 8, idle: 5.6, headroom: { memory: 8053063680, processors: 5.1 },
      places: [{ kind: "program", key: "check", repository: "garden", session: "7", groups: ["check"],
        estimate: { memory: 1073741824, processors: 1 }, reserved: { memory: 536870912, processors: .5 }, state: { key: "machine.holding" } }],
      programs: [{ pid: 1248, tree: "check", program: "node", started: at },
        { pid: 742, tree: "read", program: "git", started: at, end: "Finished", code: 0, ended: at }],
    } };
    if (verb === "disk") return { ...ok, readAt: at, disk: { bytes: 14942332, budget: 8589934592,
      returns: [{ id: "garden", save: "/work/saved", atRisk: [] }] } };
    if (verb === "inspect" && row.startsWith("session/")) {
      const { mode, path } = payload as { mode: string; path: string };
      if (state === "inspect-changed") return { ...ok, refusal: { words: { key: "inspect.changed" } } };
      const text = "# Garden calendar\n\n## Autumn\n\nPlant bulbs in March.\nCheck the greenhouse log.\n";
      const patch = "@@ -2,3 +2,3 @@\n ## Autumn\n-Plant bulbs in April.\n+Plant bulbs in March.\n Check the greenhouse log.";
      if (mode === "plan") return { ...ok, index: {
        stamp: "plan/7", artifacts: [],
        steps: [{ text: "Check the planting dates", status: "completed" }, { text: "Update the calendar", status: "inProgress" }],
        tasks: [{ id: "task/2", version: 1, title: "Review the changes", depth: 0, blockers: [], state: { key: "views.task.working" } }],
      } };
      if (mode === "index") return { ...ok, index: {
        stamp: "artifacts/7", steps: [], tasks: [],
        artifacts: [
          { seq: 7, turn: 2, at, kind: "handBack", text: "Dates corrected." },
          { seq: 6, turn: 2, at, kind: "patch", text: patch },
          { seq: 5, turn: 1, at, kind: "output", path: "calendar.md", line: 3 },
        ],
      } };
      if (mode === "artifact") return { ...ok, page: { text: path === "6" ? patch : "Dates corrected." } };
      if (path === "missing.md") return { ...ok, refusal: { words: { key: "inspect.missing" } } };
      const diff = mode === "changes" || mode === "committed";
      return { ...ok, readAt: held, page: {
        ...(diff ? { base: earlier.commit, head: pin.head, candidate: pin.commit, destination: "main" } : {}),
        ...(!path ? { items: [{ path: "calendar.md", folder: false, untracked: false }] } :
          diff ? { text: patch } : { text, modified: at, bytes: text.length }),
      } };
    }
    if (verb === "impact") {
      const { text } = payload as { text: string };
      const read = impactReads.get(text);
      impactReads.delete(text);
      return { ...ok, impact: { affected: read ? await read() : ["garden", "seeds"], coverage: { key: "map.analysed" } } };
    }
    if (verb === "record") {
      const cursor = (payload as { cursor?: string }).cursor;
      const current = store.read().rows.get(row)!;
      const bookmark = { revision: version, start: cursor ?? "opening",
        previous: cursor === "second" ? "first" : cursor === "first" ? "opening" : undefined };
      update(current, { task: { ...current.task!, bookmark } });
      // The visit reached the watch, but the first continuation and the reopened proof lost their replies.
      if (state === "task-timeline" && (cursor === "first" && ++continuations === 1 || cursor === "second" && ++proofs === 2))
        return { retryable: true, refusal: { words: { key: "views.pressTimeout" } } };
      if (cursor === "first") return { ...ok, history: { start: cursor, entries: [], cursor: "second" } };
      if (cursor === "second") return { ...ok, history: { start: cursor, entries: [
        { seq: 27, at, state: { key: "views.task.checking" }, pin, landing: proof },
      ] } };
      return { ...ok, history: { start: "opening", cursor: "first", entries: [
        { seq: 12, at, state: { key: "views.task.checking" }, pin: earlier, claim: 10,
          checks: [{ ...dates, round: 1, commit: earlier.commit, tree: earlier.tree, state: { key: "views.check.failed" }, output: "Missing date" }] },
        { seq: 17, at, state: { key: "views.task.working" }, session: "7", fix: { ...fix, submitted: undefined } },
        { seq: 22, at, state: { key: "views.task.checking" }, pin, fix },
      ] } };
    }
    if (verb === "split" && state === "task-split") return { ...ok, refusal: { words: { key: "tasks.cycle" } } };
    if (verb === "redirect" && state === "task-steer") {
      if (version !== revision || !(payload as { subtree: boolean }).subtree) throw Error("Wrong preview");
      if (revision > 18) return ok;
      revision++;
      await store.retry();
      return { ...ok, refusal: { words: { key: "tasks.changed" } } };
    }
    if (verb === "requirements") return { ...ok, inherited: { head: "7a1b940", checks: [
      { name: "dates", run: "node --test", minutes: 15 },
      { name: "review", role: "critic", scope: "wide", minutes: 15 },
    ] } };
    if (verb === "casting") {
      return { ...ok, casting: casts.get(castKey((payload as { value: RoleCast }).value)) };
    }
    if (verb === "read") {
      const { scope = "machine", workspace, permissionRole, requestKind } = payload as {
        scope?: string; workspace?: string; permissionRole?: string; requestKind?: string;
      };
      const scopes: ScopeGroup[] = [
        { kind: "person", canCreate: false, choices: [
          { kind: "person", id: "machine", file: "settings/machine.json", grants: false },
          { kind: "person", id: "machine.grants", file: "settings/machine.grants.json", grants: true },
        ] },
        { kind: "workspace", canCreate: true, choices: [
          { kind: "workspace", id: "workspaces/garden", name: "garden", file: "settings/workspaces/garden.json", grants: false },
          { kind: "workspace", id: "workspaces/field.grants", name: "field", file: "settings/workspaces/field.grants.json", grants: true },
        ] },
        { kind: "repository", canCreate: true, choices: [
          { kind: "repository", id: "repositories/orchard", name: "orchard", file: "settings/repositories/orchard.json", grants: false },
        ] },
        { kind: "room", canCreate: true, choices: [] },
      ];
      const selected = scopes.flatMap(g => g.choices).find(c => c.id === scope)!;
      const file = selected.file, personal = scope === "machine";
      const general = { language: "system", theme: "light", notifications: true, layout: "reading" };
      const options: Record<string, string[]> = {
        language: ["system", "en", "zh-Hans"], theme: ["system", "light", "dark"],
        layout: ["reading", "wide"], notifications: ["true", "false"],
      };
      const path = "defaults.instructions", wider = { file: "settings/machine.json", path, value: "autumn" };
      const rejected = state === "settings-rejected" && scope === "workspaces/garden";
      const instructions = personal ? "autumn" : "春天";
      const setting: ResolvedSetting = { key: path, path: ["defaults", "instructions"], modified: true, additive: false,
        declarations: personal ? [] : [{ source: wider, effect: "overridden" }],
        effective: { file, path, value: instructions } };
      const choices = Object.entries(general).map(([name, value]): ResolvedSetting => {
        const key = "general." + name;
        return { key, path: personal ? ["general", name] : undefined, modified: personal && name === "theme",
          effective: { file: name === "theme" ? wider.file : "", path: key, value: String(value) },
          choices: options[name], json: JSON.stringify(value),
          additive: false, declarations: name === "theme" ? [{ source: { file: "", path: key, value: "system" }, effect: "overridden" }] : [] };
      });
      const rows = personal ? [...choices, setting] : [setting, ...choices];
      let permissions: RolePermissions | undefined;
      if (permissionRole !== undefined) {
        const prefix = permissionRole ? ["roles", permissionRole] : ["defaults"];
        const declaration = { kind: "act.*", is: "tool" } as const;
        const source = { file: "/work/limits.json", path: "rules.act.pub*" };
        const by = [{ kind: "act.pub*", name: "limit", source }];
        const decision = { kind: "act.publish@1", verdict: "refused", by, restricted: false, lacking: false } as const;
        const scoped = (path: string[], value: string, json: string, modified = true): ResolvedSetting =>
          ({ key: path.join("."), path, json, effective: { file, path: path.join("."), value }, declarations: [], modified, additive: false });
        if (!selected.grants) rows.push(scoped([...prefix, "askSeconds"], "120", "120"),
          scoped(["doors", "publish"], JSON.stringify(declaration), JSON.stringify(declaration)));
        rows.push(scoped([...prefix, "doors", "publish"], selected.grants ? "allow" : "ask",
          selected.grants ? JSON.stringify(declaration) : '"ask"'),
          { ...scoped([...prefix, "doors", "limit"], "false", "false", false), path: undefined, effective: { ...source, value: "false" } });
        permissions = { role: permissionRole, companion: selected.grants ? "machine" : "machine.grants",
          request: requestKind ? { ...decision, kind: requestKind } : undefined,
          doors: [
            { name: "publish", declaration, source: { file: wider.file, path: "doors.publish" },
              constraint: false, cell: selected.grants ? "allow" : "ask", decision },
            { name: "limit", declaration: { kind: "act.pub*", is: "own" }, source, constraint: true, cell: "refused" },
          ] };
      }
      return { ...ok, settings: {
        casts: [defaults, saved],
        selected, scopes, workspace, workspaces: selected.kind === "repository" ? ["garden", "field"] : [], general,
        problems: rejected ? { [file]: "defaults.instructions is false, where a text is expected" } : {},
        text: JSON.stringify({ version: 1, defaults: { instructions: rejected ? false : instructions },
          general: personal ? { theme: general.theme } : undefined }, null, 2),
        hash: "current", activeHash: rejected ? "earlier" : "current",
        settings: rows, permissions, revision: "current", excluded: [], repairAtSource: false,
      } };
    }
    if (verb === "write") return { ...ok, inForce: true, outcome: { key: "settings.saved" } };
    if (verb === "select" || row === "accounts") return ok;
    const text = (payload as { text?: string } | undefined)?.text;
    const item = sessions.find(s => s.id === row);
    if (verb === "groupBy" && text) {
      groupBy = text;
      await store.retry();
      return ok;
    }
    if (item?.navigation && sessionEdits.includes(verb)) {
      const nav = { ...item.navigation };
      if (verb === "rename") nav.name = text || undefined;
      if (verb === "group") nav.group = text;
      if (verb === "pin" || verb === "unpin") nav.pinned = verb === "pin";
      if (verb === "archive" || verb === "unarchive") nav.archived = verb === "archive";
      if (verb === "mute" || verb === "unmute") nav.muted = verb === "mute";
      if (verb === "seen" || verb === "unread") {
        nav.unread = verb === "unread";
        nav.marked = nav.unread ? nav.position + 1 : undefined;
        if (!nav.unread) nav.seen = version;
      }
      sessions[sessions.indexOf(item)] = { ...item, text: nav.name ?? item.evidence.request!.brief, navigation: nav, version: item.version + 1 };
      await store.retry();
      return ok;
    }
    if (verb === "folder") return { ...ok, folder: "/work/garden" };
    const policy = {
      harness: { key: "status.full" },
      askSeconds: 300,
      pinned: false,
      steps: ["account", "agent", "wait"].map(step => ({ key: "status." + step })),
      plugins: [],
      rules: [],
      next: [],
    };
    if (verb === "preview" && meadow) {
      const complete = state !== "meadow-incomplete";
      const file = "machine.json";
      return { ...ok, preview: {
        ...policy, cast: resolved, doors: ["hand_back"], asking: ["hand_back"], queues: [],
        origins: {
          "cast.account": { file, path: "accounts.Meadow[0].name", value: "day" },
          "cast.model": { file, path: "roles.builder.cast.model", value: resolved.model },
          "declared.doors.hand_back": { file, path: "doors.hand_back", value: "act.hand_back@1 · tool" },
          "doors.hand_back": { file, path: "roles.builder.doors.hand_back", value: "ask" },
          "env.MEADOW_HOME": { file, path: "accounts.Meadow[0].env.MEADOW_HOME", value: "/cast" },
          ...(complete && { "env.PATH": { file, path: "roles.builder.env.PATH", value: "/tools" } }),
        },
        missing: complete ? undefined : { key: "views.needEnvironment", args: { variables: "PATH" } },
      } };
    }
    if (verb === "preview") return { ...ok, preview: {
      ...policy, doors: ["plugin.garden.pick"], asking: ["plugin.garden.pick"], queues: ["garden"],
      plugins: [{ name: "garden", source: "daoris.json", tools: [
        { name: "plugin.garden.pick", description: "Pick fruit", schema: '{"type":"object","required":["fruit"]}',
          permission: { key: "status.ask" } },
      ] }],
      rules: [{ kind: "act.plugin.*", permission: { key: "status.ask" }, source: "orchard.json" }],
      cast: state === "missing" ? {} : resolved,
      origins: { role: { file: "garden.json", path: "roles.reviewer" } },
      missing: state === "missing" ? { key: "views.needProvider" } : undefined,
    } };
    if (verb === "start") return { ...ok, session: "7", outcome: { key: "views.started" } };
    if (verb === "answer") {
      if (row !== "ask/" + card.seq || version !== card.version) return { ...ok, refusal: { words: { key: "views.stale" } } };
      const choice = card.choices.find(c => c.key === (payload as { answer: string }).answer)!;
      receipts = [{ card: closedCard, ...settled(choice), choice }, ...receipts];
      status = { ...status, revision: status.revision + 1, asks: [] };
      store.status(status);
      await store.retry();
      return ok;
    }
    if (state === "retry" && verb === "send" && retries++ === 0) throw Error("Lost reply");
    if (state === "refused" && verb === "send" && retries++ === 0)
      return { ...ok, refusal: { words: { key: "views.denied" } } };
    return { ...ok, outcome: { key: "views.done." + verb } };
  });
  return store;
}
