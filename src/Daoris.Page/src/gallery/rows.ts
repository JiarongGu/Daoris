import type { EntryNavigation, OpenReply, Permission, PermissionReceipt, PressReply, RoleCast, Row, SessionSection, Signal, WindowStatus, Words } from "../gen/views.ts";
import { Store, type Pane } from "../core/store.ts";
import { begun, type Definition } from "../core/accounts.ts";
import { sessionEdits } from "../core/press.ts";
import { filed, parseMarkdown, toWord } from "@daoris/documents";
import { draftOf, lastLine } from "../core/branches.ts";
import { linesOf } from "../core/navigation.ts";
import { handingDraft, withDelegates } from "../core/delegating.ts";
import { castDraft, change, companionDraft } from "../core/settings.ts";
import { formOf } from "../core/tasks.ts";
import { openAccounts } from "./accounts.ts";
import { casting, providers, settings } from "./settings.ts";
import { judged, manyProviders } from "./models.ts";
import { installed } from "./extensions.ts";
import { journal } from "./displays.ts";
import { placeOf } from "./frames.ts";
import { impacted, mapped } from "./map.ts";
import { at, held, row } from "./row.ts";
import { dates, earlier, fix, garden, hasTasks, pin, proof, started, type World } from "./tasks.ts";

/// The drafts whose impact was asked for, in order, and the replies a check holds back.
export const impact = { asked: [] as string[], held: new Map<string, () => Promise<string[]>>() };
/// What the host does by itself while a check runs.
export let watch: { change: (id: string, fields: Partial<Row>) => void; ask: () => void; work: (lines?: number) => void };
const orchard = { provider: "Orchard", model: "Spring", effort: "high", account: "team" };
const wait = { key: "state.waiting-for-exit" };

const signals: Record<string, Signal> = { WaitingOnPerson: "you", Working: "live", Done: "ok", Failed: "fail" };
function session(session: string, brief: string, latest: string, section: SessionSection, state: string): Row {
  const request = { session, role: "reviewer", lessons: [], brief, folder: "/work/garden", place: { names: [] }, readOnly: false, readerDoors: [], readerMay: [], avoid: [], sources: [] };
  return row("session/" + session, "session", {
    text: brief, latest, folder: request.folder, section, detail: { key: "views.state." + state },
    who: [orchard.provider, orchard.model].join(" · "), groups: { repository: request.folder, role: request.role },
    signal: signals[state] ?? "rest",
    question: section === "needsYou" ? latest : undefined, navigation: { position: 8, seen: 8, unread: false, pinned: false, archived: false, muted: false },
    evidence: { seq: 14, request, resolved: orchard, attemptNumber: 1, profileHash: "e8c101", givenHash: "c615d7" },
  });
}

/// What one edit of a list entry leaves on it. Every sample's host answers these the same way.
export function navigated(prior: EntryNavigation, verb: string, version: number, text?: string): EntryNavigation {
  const nav = { ...prior };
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
  return nav;
}

// Capture and server-rendered tests start with the same place, drafts and replies.
export async function openFixture(id: string, frame: (paint: () => void) => void = requestAnimationFrame) {
  const store = fixture(id, frame);
  if (id === "machine" || id === "usage") store.actions.edit("monitor", { kind: id });
  if (id === "settings-back") {
    store.actions.edit("session/7", { text: "Also check the frost dates." });
    await store.open({ place: "session/7" });
  }
  await store.open({ place: placeOf(id) });
  if (id.startsWith("inspect-")) {
    const tab = ["inspect-changed", "inspect-preview"].includes(id) ? "file" : id.slice(8) as Pane["tab"];
    store.choosePane({ tab, path: ["changes", "file"].includes(tab) ? "calendar.md" : undefined, raw: id === "inspect-file" || undefined });
    store.actions.edit("session/7", { text: "Keep the greenhouse dates." });
  }
  if (id.startsWith("settings")) await openSettings(store, id.slice("settings-".length));
  if (id === "preview" || id === "missing" || id.startsWith("meadow-")) {
    store.actions.edit("home", { direct: true });
    store.actions.edit("home", id.startsWith("meadow-")
      ? { role: "builder", folder: "/garden", text: "Remember the word violet. Call hand_back once with the result violet." }
      : { role: "reviewer", folder: "/garden", text: "Check the planting calendar" });
    await store.actions.run("home", 1, "preview");
  }
  if (id === "context") store.choosePane({ tab: "context" });
  if (id.startsWith("direction")) store.actions.edit(draftOf("session/7"), { from: { entry: lastLine(linesOf(store.read().rows, store.read().rows.get("session/7")!))! }, text: "Try the shorter calendar." });
  if (["queued", "ask", "refused", "retry", "receipt"].includes(id))
    store.actions.edit("session/7", { text: "Also check the dates in the greenhouse log." });
  if (id === "refused" || id === "retry") await store.actions.run("session/7", 1, "send");
  if (id === "task-open") {
    const destination = { repository: "garden", folder: "/work/garden", branch: "main" };
    store.actions.edit("home", { ...destination, role: "writer", title: "Repair the calendar", text: "Keep last year's dates." });
    await store.tasks.requirements("home", destination).preview();
  }
  if (id === "task-steer") {
    store.actions.edit("task/10", { subtree: true, text: "Use the dates in the log." });
    store.actions.edit(formOf("task/10"), { kind: "stop", subtree: true, tree: 18 });
  }
  if (id === "task-split") store.actions.edit(formOf("task/10"), { kind: "split", ordered: true, parts: [
    { title: "Beds", role: "builder", brief: "List what is planted in each bed." },
    { title: "Map", role: "builder", brief: "Draw the beds from that list.", tasks: ["4"] },
  ] });
  if (store.read().status?.ready && store.read().refusal) throw new Error("Could not open the fixture.");
  return store;
}

async function openSettings({ actions, editor, read }: Store, panel: string) {
  if (panel === "conflict") actions.edit("settingsSearch", { scope: "workspaces/garden" });
  await (["accounts", "sign-in", "account"].includes(panel) ? editor.visit("accounts") : panel === "project" ? editor.visit("roles", { scope: "workspaces/garden" }) : panel === "all" ? editor.visit(panel, { key: "roles.builder" })
    : panel === "conflict" ? editor.visit("roles", { key: "*" }) : panel.startsWith("role") || panel === "models" || panel === "handing" ? editor.visit("roles", { key: "builder" })
    : panel.startsWith("companion") || panel === "posts" ? editor.visit("companions", { key: "wren" })
    : panel === "permissions" ? editor.visit(panel, { role: "builder" })
    : panel === "extensions" ? editor.visit(panel, { key: "plugin/tidy" })
    : ["grants", "history"].includes(panel) ? editor.visit("permissions", { key: panel, role: "builder" }) : editor.visit("general"));
  const view = read().settings!;
  if (panel === "account") {
    // A second account, as its form opens.
    const provider = read().rows.get("accounts")!.providers!.find(p => p.provider === "Meadow")!, list = view.settings.find(r => r.key === "accounts.Meadow")!;
    const items: Definition[] = JSON.parse(list.json!);
    editor.begin(change(view, list, JSON.stringify([...items, begun(provider, items)])), "Meadow/" + items.length);
  }
  if (panel === "role") editor.begin(castDraft(view, view.casts.find(c => c.role === "builder")!));
  if (panel === "handing") {
    const draft = handingDraft(view, "builder");
    editor.begin(draft);
    editor.edit({ text: withDelegates(view, "builder", draft.text, [{ role: "reviewer", workspace: "field" }]) });
  }
  if (panel === "models") {
    const item = view.casts.find(c => c.role === "builder")!;
    editor.begin(castDraft(view, item));
    editor.edit({ text: JSON.stringify({ ...item, cast: { ...item.cast, effort: "high" } }) });
  }
  if (panel === "companion") editor.begin(companionDraft(view, view.companions.find(c => c.id === "wren")!));
  if (panel !== "conflict") return;
  // Another window saves the setting while this one is typing.
  const row = view.settings.find(r => r.key === "defaults.instructions")!;
  editor.begin(change(view, row));
  editor.edit({ text: '"夏天"' });
  await actions.query("settings", 1, "write", change(view, row, '"秋天"'));
  await editor.inspect();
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
    state: { key: "status." + stage }, author: { key: "views.entry.message" }, acts: i ? ["revise", "unsay"] : [],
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
  const tasked = hasTasks(state), asking = ["home", "ask", "approval-replay", "hand-back"].includes(state);
  const first = state === "empty" || state === "sign-in" || state === "task-open";
  const sessions = first ? [] : tasked ? [active, session("1", "Seed inventory", "Missing stock count", "earlier", "Failed")] : [active,
    session("4", "整理花园笔记", "Should I include the greenhouse?", "needsYou", "WaitingOnPerson"),
    session("2", "Irrigation log", "Recorded the new readings.", "earlier", "Done"),
    session("1", "Seed inventory", "Missing stock count", "earlier", "Failed")];
  if (state === "navigation") for (const row of sessions) {
    const id = row.evidence.request!.session;
    row.navigation = { position: 8, archived: id === "1", pinned: id === "7", muted: id === "2", group: "Green team",
      seen: id === "4" ? 0 : 8, completed: 8, unread: id === "4" };
    row.groups = { ...row.groups, repository: "garden" };
  }
  if (state === "settings-posts") {
    Object.assign(active, { text: "Greenhouse log", groups: { role: "builder", workspace: "garden", room: "Greenhouse" } }).evidence.request!.companion = "wren";
    Object.assign(sessions[3]!, { text: "Bulb order", groups: { role: "reviewer", repository: "orchard" } }).evidence.request!.companion = "wren";
  }
  const always = { key: "always", args: { scope: handBack ? "machine" : "garden" } };
  const settled = (choice: Words) => ({
    revocations: [],
    retained: [],
    state: choice.key === "refuse" ? "refused" as const : "allowed" as const,
    outcome: { key: choice.key === "refuse" ? "views.declined" : "views.allowedOnce" },
    grant: choice.key === "always" ? { key: "views.allowedAlways", args: choice.args } : undefined,
  });
  const card: Permission = { seq: 28, version: 101, gate: 27, held: 26, kind: "act.publish@1", subject: "calendar",
    action: { key: "views.action", args: { name: "publish" } },
    deliversRefusalReason: !meadow,
    session: tasked ? "25" : "7", input: "Publish the autumn planting dates.", doors: ["all"],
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
    asks: asking ? [card] : [],
  };
  let receipts: PermissionReceipt[] = ["pending", "receipt", "denied", "reduced", "late", "expired", "hand-back-refused", "hand-back-allowed"].includes(state) ? [{
      card: closedCard, choice: expired ? undefined : choice, late: state === "late" ? 33 : undefined,
      ...(expired || pending ? { revocations: [], retained: [], state: expired ? "expired" as const : "pending" as const, outcome: { key: expired ? "views.timedOut" : "views.pending" } }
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
  const ran = resolved.provider + " · Summer";
  // A line carries the words. Its evidence only says where they came from.
  const entry = (kind: string, text: string, n: number, who = ran) => {
    const voice = kind === "brief" || kind === "message" ? "person" : "agent";
    return row("entry/" + n, "entry", { text, voice, who: voice === "agent" ? who : undefined,
      words: { key: "views.entry." + kind }, evidence: { seq: n, entry: { n, kind, text: "", pinned: false } } });
  };
  let retries = 0, groupBy = "repository", revision = 18, seq = 1;
  const later: Row[][] = [];
  let continuations = 0, proofs = 0, opened: World | undefined;
  const home = settings(state), signIns = openAccounts(state, providers(state)!, home.accounts), added = installed(state);
  function update(current: Row, fields: Partial<Row>, from = current.version) {
    store.receive({ stream: status.stream, change: { seq: ++seq, remove: [],
      upsert: [{ ...current, ...fields, version: from + 1 }] } });
  }
  watch = {
    change: (id, fields) => update(store.read().rows.get(id)!, fields),
    ask: () => store.status(status = { ...status, revision: status.revision + 1, asks: [card] }),
    // Says so many more lines in the conversation and goes to work again. A reader who is elsewhere finds the last of it as something new.
    work: (lines = 0) => { later.push([...Array.from({ length: lines }, (_, n) => entry("text", `Later observation ${n + 1}`, 100 * (later.length + 1) + n)),
      row("going/" + (later.length + 1), "work", { who: ran, children: ["act/1"] })]); },
  };
  const store = new Store(async ({ place, tail, anchor, machine }): Promise<OpenReply> => {
    if (!status.ready) return { status, refusal: { words: { key: "views.replaying" } } };
    if (state === "restart" && tail) {
      if (++retries === 1) return { status, refusal: { words: { key: "views.restarting" } } };
      if (retries === 2) throw Error("timeout");
      if (retries === 3) status = { ...status, stream: 2, revision: 2 };
    }
    const world = tasked ? garden(state, revision, state === "task-checks" ? impacted() : undefined) : opened;
    const talks = [...sessions, ...world?.agents ?? []];
    const selected = talks.find(s => s.id === place);
    const session = selected?.evidence.request?.session ?? "";
    // What stands under a line: the acts of a stretch of work, and what launched a turn.
    const under: Row[] = !selected ? [] : [
      row("attempt", "attempt", { words: { key: "views.attempt", args: { number: "1" } }, evidence: {
        seq: 3, attempt: { session, consumer: 4, role: "reviewer", attempt: 1, serves: false, place: { names: [] }, fallback: false },
        resolved, profileHash: "e8c101", givenHash: "c615d7" } }),
      row("run", "run", { words: { key: "views.run", args: { number: "1" } }, state: { key: "status.open" },
        wait: exiting ? wait : undefined, evidence: { seq: 4, how: { key: "status.cold" }, opening: { session, run: 1, provider: resolved.provider,
          cast: resolved, how: "cold", seeding: "plain", sent: [], window: [], pinned: true, seeded: true, fill: 127, limit } } }),
      entry("thought", "Compare both sides of the equinox.", 3),
      row("act", "act", { words: { key: "act.read" }, did: { does: "read", path: "calendar.txt", line: 3 }, ended: at,
        state: evidence ? { key: "status.cutoff" } : undefined, detail: evidence ? { key: "views.unknown" } : undefined }),
    ];
    const transcript = !selected ? [] : [
      !tail ? row("earlier", "earlier", { words: { key: "views.earlier", args: { number: "1" } }, text: "Read the garden log first." })
        : entry("message", "Read the garden log first.", 1),
      entry("brief", selected.evidence.request!.brief, 2),
      row("work", "work", { who: ran, children: ["entry/3", "act"], ended: at }),
      entry("text", selected.latest ?? selected.question ?? "The spring beds are in the calendar. The greenhouse column is next.", 5),
      row("turn", "turn", { who: ran, children: ["attempt", "run"], ended: at,
        words: { key: "views.turn", args: { number: "1" } }, state: { key: "status.yielded" },
        detail: { key: "views.ran", args: { model: "Summer", effort: "medium" } },
        evidence: { seq: 5, turn: { session, run: 1, turn: 1, input: 2 }, requested: resolved,
          ran: { ...resolved, model: "Summer", effort: "medium" }, usage: { input: 213, output: 87 } } }),
      { ...entry("message", "Check the notes for March too.", 6), state: { key: "status.taken" } },
      state === "stream" ? row("stream", "stream", { voice: "agent", who: ran, text: "I found the first frost date in…" }) :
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
      const run = under.find(r => r.kind === "run")!;
      const turn = transcript.find(r => r.kind === "turn")!;
      if (returned) {
        run.state = { key: "status.closed" };
        run.evidence.exit = { session, run: 1, reason: "closed by the runtime", cause: "runtime", runtimeReason: true };
        run.evidence.cause = { key: "status.runtime" };
        run.evidence.exitReason = { key: "status.closed by the runtime" };
      }
      if (!answer) Object.assign(turn, { state: { key: "status.running" }, ended: undefined });
      transcript.splice(transcript.findIndex(r => r.kind === "work"));
      transcript.push(entry("text", active.latest!, 5), row("handing", "work", { who: ran, children: ["return"], ended: answer && at }), turn);
      under.push(row("return", "act", { words: { key: "door.handBack" }, text: card.input, did: { does: "other", excerpt: answer && !returned ? "Please check April." : undefined },
        state: returned ? undefined : { key: answer ? "status.refused" : "status.pending" }, ended: answer && at, evidence: { seq: 26 } }));
    }
    if (selected && state === "turns") {
      transcript.splice(-1, 1, entry("text", "The March notes agree.", 7),
        row("model-only", "turn", { ended: at, words: { key: "views.turn", args: { number: "2" } },
          detail: { key: "views.modelOnly", args: { model: "Autumn" } }, state: { key: "status.yielded" },
          evidence: { seq: 11, turn: { session, run: 1, turn: 2, input: 6 }, requested: resolved,
            ran: { provider: resolved.provider, model: "Autumn" } } }),
        entry("message", "Check April too.", 8),
        row("unreported", "turn", { words: { key: "views.turn", args: { number: "3" } },
          detail: { key: "views.noReport" }, state: { key: "status.running" },
          evidence: { seq: 14, turn: { session, run: 1, turn: 3, input: 8 }, requested: resolved } }));
    }
    if (selected && state === "history") {
      const history = Array.from({ length: 82 }, (_, n) => entry("text", `Observation ${n + 1} · March log`, n + 8));
      transcript.shift();
      transcript.push(...history);
      if (later.length) transcript.push(...later.slice(0, -1).flat(), row("new", "new"), ...later.at(-1)!);
      under.push(...[1, 2, 3, 4, 5].map(n => row("act/" + n, "act", { words: { key: "act.read" }, did: { does: "read", path: `march-${n}.txt` }, ended: at })));
      const reached = transcript.findIndex(({ id, children }) => id === anchor || !!anchor && children.includes(anchor)), last = transcript.length - (tail ?? 50);
      const omitted = reached < 0 ? last : Math.min(last, reached);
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
        entry("text", "April matches March; the autumn dates stand.", 9, "Meadow · Spring"));
    }
    if (selected && (state === "reading" || state === "find")) {
      const step = (n: number, key: string, did: Row["did"], fields: Partial<Row> = {}) =>
        row("step/" + n, "act", { words: { key: "act." + key }, did, ended: at, ...fields });
      under.push(step(1, "read", { does: "read", path: "garden/calendar.md" }, { folded: true }),
        step(2, "read", { does: "read", path: "garden/frost.csv" }, { folded: true }),
        step(3, "run", { does: "run", code: "node check.ts --year 2026", excerpt: "frost.csv:14 has no date" }, { folded: true, text: "Check the dates", state: { key: "status.failed" } }),
        step(4, "edit", { does: "edit", path: "garden/frost.csv", line: 14 }, { delta: { added: 3, removed: 1 } }),
        step(5, "run", { does: "run", code: "node check.ts --year 2027" }, { ended: undefined, state: { key: "status.pending" } }));
      transcript.splice(2, Infinity,
        row("work", "work", { who: ran, since: "2026-12-01T11:50:00Z", ended: at, children: ["step/1", "step/2", "step/3", "step/4"], delta: { added: 3, removed: 1 },
          counts: [{ key: "did.changed.one", args: { number: "1" } }, { key: "did.read", args: { number: "2" } }, { key: "did.ran.one", args: { number: "1" } }],
          trouble: { key: "did.failed.one", args: { number: "1" } } }),
        entry("text", "## What to plant\n\nThe **first frost** comes late, so two dates move:\n\n| Bed | Plant | Days |\n| :-- | :-- | --: |\n| North | `tulip \\| late` | 12 |\n| 南侧 | 郁金香 | 9 |\n\n" +
          "1. Lift the bulbs.\n   - Keep them dry.\n2. Mark [the beds](garden/calendar.md:12).\n\n```csv\nday,low\nSaturday,6\n```\n\n> 霜冻日期以温室记录为准。", 5),
        row("turn", "turn", { who: ran, since: "2026-12-01T11:50:00Z", ended: at, children: ["attempt", "run"], words: { key: "views.turn", args: { number: "1" } },
          state: { key: "status.yielded" }, detail: { key: "views.ran", args: { model: "Summer", effort: "medium" } } }),
        row("new", "new"), row("handover", "limit", { words: { key: "views.limit.handover" }, detail: { key: "views.move.ran", args: { from: ran, to: "Meadow · Spring" } },
          evidence: { seq: 30, move: { session, from: { ...resolved, model: "Summer" }, to: { provider: "Meadow", model: "Spring" }, why: "agent", pinned: false, except: [], byAgent: true } } }),
        entry("message", "明年的日期也核对一下。", 6), row("next", "work", { who: "Meadow · Spring", children: ["step/5"] }),
        row("stream", "stream", { voice: "agent", who: "Meadow · Spring", text: "明年的霜冻比今年早**两天**，" }),
        row("live", "turn", { who: "Meadow · Spring", words: { key: "views.turn", args: { number: "2" } }, state: { key: "status.running" } }));
    }
    if (asking && !tasked) {
      const covered = status.asks.length > 0;
      if (state === "ask") active.acts = covered ? ["stop"] : ["send", "interrupt", "stop"];
      active.section = covered ? "needsYou" : active.section;
    }
    if (asking || handBack || state === "hand-over") active.signal = active.section === "needsYou" ? "you" : active.section === "earlier" ? "ok" : "live";
    const tasks = world?.open(place);
    const order = [...world?.order ?? [], ...sessions.map(s => s.id)];
    const waits = world?.attention ?? talks.filter(s => s.section === "needsYou" && !status.asks.some(ask => "session/" + ask.session === s.id)).map(s => s.id);
    const rows = [row("sessions", "list", { groupBy, children: order }), row("attention", "attention", { children: waits }), ...talks, ...transcript, ...under,
      ...tasks?.rows ?? [], row("place/" + place, "page", { children: tasks?.children.length ? tasks.children : transcript.map(r => r.id),
        detail: order.length || place !== "home" ? undefined : { key: "home.hint" } })];
    if (state === "sign-in") rows.push(row("notice/signIn", "notice", { words: { key: "views.signIn" } }));
    if (state === "navigation" && place === "session/7")
      rows.push(row("panels", "panels", { children: ["panel/journal"] }), row("panel/journal", "panel", { panel: journal }));
    if (selected === active && state === "context") {
      // The agent began with one lesson that was corrected since. The correction waits for the next assignment.
      const lesson = { role: "reviewer", source: "task/2", author: { key: "views.entry.message" }, audience: { key: "views.lesson.role" }, at };
      const old = { ...lesson, id: "31", text: "Count from the last frost.", why: "The log starts in April.", replacedBy: "36",
        state: { key: "views.lesson.replaced" }, sessions: [active.id] };
      active.within = "task/2";
      active.who = "Orchard · Spring";
      active.evidence.request!.lessons = [{ id: "31", task: "2", repository: "garden", role: "reviewer", author: "person", personSaid: true,
        text: old.text, why: old.why, withdrawn: false, at }];
      rows.push(row("task/2", "task", { text: "Planting calendar", acts: ["redirect", "learn"], detail: { key: "views.now.working", args: { who: "Orchard" } }, task: {
        repository: "garden", role: "reviewer", brief: active.text!, branch: "main", folder: "/work/garden", revision: 18, passed: 0, noteCount: 1,
        notes: [{ author: { key: "views.entry.message" }, action: { key: "views.task.redirect" }, text: "Include the greenhouse." }],
        materials: [{ name: "calendar.md", text: "March 21", revision: 2 }], affected: ["garden"], coverage: { key: "map.pending" },
        steering: [{ action: "redirect", single: true, count: 1 }], blockers: [], targets: [], retrospectives: [],
        lessons: [{ ...lesson, id: "36", text: "Count from the first frost.", why: "The log starts in October.", replaces: "31",
          state: { key: "views.lesson.inForce" }, sessions: [] }, old] } }));
    }
    if (selected && state.startsWith("inspect-")) rows.push(row("task/2", "task", { text: "Review the changes" }));
    // The host sends this row wherever one is, so that a part of the page can ask what is set for its own place.
    rows.push(row("settings", "settings", { acts: ["read", "write"] }));
    if (place === "settings") rows.push(...added.rows(row));
    if (selected && state === "inspect-terminal") rows.push(row("terminal/7", "terminal", {
      terminal: { operation: "command-1", command: "node calendar.js", start: 0 },
      text: "Checking the calendar…\n  8%\r 52%\r\x1b[32m100%\x1b[0m\n24 entries.\nWhich month?", acts: ["input", "eof", "cancel"], state: { key: "terminal.running" },
    }));
    if (machine) rows.push(row("machine", "machine", { machine: {
      at, total: 17179869184, available: 8589934592, processors: 8, idle: 5.6, headroom: { memory: 8053063680, processors: 5.1 },
      places: [{ kind: "program", key: "check", repository: "garden", session: "7", groups: ["check"],
        estimate: { memory: 1073741824, processors: 1 }, reserved: { memory: 536870912, processors: .5 }, state: { key: "machine.holding" } }],
      programs: [{ pid: 1248, tree: "check", program: "node", started: at },
        { pid: 742, tree: "read", program: "git", started: at, end: "Finished", code: 0, ended: at }],
    } }));
    if (state === "usage") rows.push(row("usage/2", "usage", { usage: {
      day: at.slice(0, 10), provider: "Grove", account: "day", repository: "garden", role: "builder",
      model: "Autumn", input: 213, output: 0, readings: [
        { session: "7", turn: 1, at, ended: at, input: 213, output: 0, cost: { currency: "USD", amount: "0.0081" } },
        { session: "7", turn: 2, ended: at },
      ],
    } }));
    if (state === "settings-posts") for (const [name, workspace] of [["orchard"], ["seeds", "garden"]])
      rows.push(row("map/" + name, "repository", { repository: { name: name!, folder: "/work/" + name, line: "main", workspace } }));
    if (state.startsWith("settings") || ["account-menu", "usage", "machine"].includes(state) || state.startsWith("direction"))
      rows.push(row("accounts", "accounts", { acts: ["inspect", "login", "return", "cancel", "refresh"], providers: state === "settings-models" || state.startsWith("direction") ? manyProviders() : signIns.all() }));
    if (place === "home" && state === "dependencies") rows.push(...mapped());
    if (place === "home" && (tasked || state === "task-open"))
      rows.push(row("map/garden", "repository", { repository: { name: "garden", folder: "/work/garden", line: "main" } }));
    for (const receipt of selected ? receipts.filter(r => r.card.session === session) : receipts.slice(0, 1))
      rows.push(row("receipt/" + receipt.card.seq, "receipt", { receipt, evidence: { seq: receipt.card.seq } }));
    return { status, snapshot: { place, seq, rows } };
  }, frame, async () => ({
    fill: 127, limit, waiting: [], cuts: state === "context" ? [{ step: { key: "context.cut.heads" }, turn: 2, entries: 3 }] : [],
    runs: [{ run: 1, cast: resolved, whole: true, entries: 2, sent: 2, brought: [
      { part: "instructions", from: "project", name: "AGENTS.md", path: "/work/garden/AGENTS.md" }, { part: "skills", from: "personal", name: "tidy", path: "/desk/skills/tidy" }] },
      ...state === "context" ? [{ run: 2, cast: { provider: "Meadow", model: "Spring" }, whole: true, entries: 5, sent: 5, brought: [
        { part: "instructions" as const, from: "personal" as const, name: "CLAUDE.md", path: "/desk/CLAUDE.md" },
        { part: "instructions" as const, from: "project" as const, name: "AGENTS.md", path: "/work/garden/AGENTS.md" },
        { part: "mcp" as const, from: "personal" as const, name: "almanac", state: "failed" as const, detail: "almanac is not on this computer." },
        { part: "mcp" as const, from: "project" as const, name: "weather", path: "/work/garden/.mcp.json", state: "unchosen" as const }] }] : []],
    entries: [
      { n: 1, source: "instructions", part: "setting", words: { key: "views.entry.instructions" }, text: "Read the garden log first.", own: "Read the garden log first.", sizeSource: "estimate", size: 7 },
      { n: 2, source: "brief", part: "request", words: { key: "views.entry.brief" }, text: active.text!, sizeSource: "estimate", size: 17 },
      ...state !== "context" ? [] : [
        { n: 3, source: "message", part: "person" as const, words: { key: "views.entry.message" }, text: "Check the notes for March too.", sizeSource: "provider" as const, size: 8 },
        { n: 4, source: "result", part: "work" as const, words: { key: "views.entry.result" }, text: "March 21\nMarch 28", sizeSource: "provider and estimate" as const, size: 48 },
        { n: 5, source: "continue", part: "handover" as const, handed: true, words: { key: "views.entry.continue" }, sizeSource: "estimate" as const, size: 31,
          text: "continue\n\nThe agent before you (Orchard/Spring) handed this work over to you:\nMarch is checked. April is left." },
      ],
    ],
  }), async ({ row, version, verb, payload, operationId }): Promise<PressReply> => {
    const ok = { retryable: false };
    if (row === "terminal/7") {
      const current = store.read().rows.get(row)!;
      const next = verb === "cancel" && (payload as { operation: string }).operation === current.terminal?.operation
        ? { acts: ["run"], state: { key: "terminal.stopped" } }
        : verb === "run" && (payload as { text: string }).text === "node"
        ? { acts: ["input", "eof", "cancel"], state: { key: "terminal.running" }, text: "ready",
            terminal: { operation: operationId, command: "node", start: 0 } } : undefined;
      if (!next) return { ...ok, refusal: { words: { key: "views.invalid" } } };
      update(current, next, version);
      return ok;
    }
    if (verb === "disk") return { ...ok, readAt: at, disk: { bytes: 14942332, budget: 8589934592,
      returns: [{ id: "garden", save: "/work/saved", atRisk: [] }] } };
    if (verb === "inspect" && row.startsWith("session/")) {
      const { mode, path } = payload as { mode: string; path: string };
      if (state === "inspect-changed") return { ...ok, refusal: { words: { key: "inspect.changed" } } };
      if (mode === "act") return { ...ok, act: { class: { key: path === "return" ? "status.door" : "status.read" },
        caught: { key: path === "return" ? "status.decided" : "status.seen" }, cut: false,
        input: path === "return" ? card.input! : '{"path":"calendar.txt","limit":40}', files: path === "return" ? [] : [{ path: "calendar.txt", line: 3 }], output: state === "history" ? "March 21\n".repeat(12) : "March 21" } };
      if (mode === "find") {
        const { rows } = store.read(), query = path.trim().toLowerCase();
        const lines = rows.get("place/" + row)!.children.flatMap(id => [id, ...rows.get(id)!.children]).map(id => rows.get(id)!);
        const places = lines.flatMap(({ id, text = "", words, since, voice }) => {
          const from = query ? text.toLowerCase().indexOf(query) : text && voice === "person" ? 0 : -1, to = from + query.length;
          return from < 0 ? [] : [{ row: id, words, at: since, before: text.slice(0, from), match: text.slice(from, to), after: text.slice(to), inside: false }];
        });
        return { ...ok, found: { places, total: places.length } };
      }
      const made: Record<string, string> = {
        "beds/map.svg": '<svg xmlns="http://www.w3.org/2000/svg" viewBox="0 0 320 200"><path fill="#eef2e4" d="M0 0h320v200H0z"/><path fill="#8aa36b" d="M24 28h84v144H24zm104 0h84v64h-84zm0 80h84v64h-84z"/><path fill="#c98f5a" d="M232 28h64v144h-64z"/></svg>',
        "beds/dates.csv": "Bed,Plant,From\nNorth,Tulips,March 21\nMiddle,Garlic,April 4\nSouth,Onions,April 18\n",
        "beds/count.mjs": "export const beds = 4;\n",
        "board.html": "<body style='margin:0;padding:48px;font:28px/1.6 Georgia;background:#f6f1e7'><h1>Open garden</h1><p>Come and plant with us on March 21.</p></body>",
        "notes.md": "# Notes\n\nThe south bed floods after rain.\n",
      };
      // What the second turn made: long names in another script, a picture, a sheet and a document longer than the reader.
      const morning = "# 春季开放日\n\n3 月 21 日上午 9 点开门，下午 4 点收尾。苗床分工见[分工表](beds/春季开放日志愿者分工表.csv)。\n\n"
        + ["开门之前", "带人看苗床", "一起种下第一批", "收尾和道谢"].map((part, i) => `## ${part}\n\n${"到场的人先在门口登记，再跟着自己那一组去苗床。工具放在工具房左边第一格，用完冲干净放回原处。".repeat(i % 2 ? 3 : 5)}\n\n- 带队的人提前半小时到\n- 雨天改到温室\n`).join("\n");
      const later: Record<string, string> = {
        "2027 年春季开放日活动安排与志愿者分工说明（第二稿）.md": morning,
        "beds/苗床照片.png": "",
        "beds/春季开放日志愿者分工表.csv": "时间,苗床,带队,要做的事\n" + Array.from({ length: 40 }, (_, i) => `${9 + Math.floor(i / 6)}:${String(i % 6 * 10).padStart(2, "0")},${["北", "中", "南"][i % 3]}床,${["林", "陈", "周", "许"][i % 4]},${["松土", "下种", "浇水", "插牌子"][i % 4]}\n`).join(""),
        "种植手册.docx": morning,
      };
      const photo = "data:image/svg+xml;charset=utf-8," + encodeURIComponent(made["beds/map.svg"]!.replace('viewBox="0 0 320 200"', 'width="1600" height="1000" viewBox="0 0 320 200"'));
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
          ...state === "inspect-artifacts" ? Object.keys(later).map((path, i) => ({ seq: 20 - i, turn: 2, at, kind: "output", source: "session/7/turn/2", path })) : [],
          // One file written in two turns. The folder has another of the same name.
          ...state === "inspect-artifacts" ? [{ seq: 8, turn: 2, at, kind: "output", source: "session/7/turn/2", path: "calendar.md", line: 3 }] : [],
          { seq: 7, turn: 2, at, kind: "handBack", source: "session/7/turn/2", text: "Dates corrected." },
          { seq: 6, turn: 2, at, kind: "patch", source: "session/7/turn/2", text: patch },
          { seq: 5, turn: 1, at, kind: "output", source: "session/7/act/1/1/edit", path: "calendar.md", line: 3 },
          ...state === "inspect-artifacts" ? Object.keys(made).map((path, i) => ({ seq: 4 - i, turn: 1, at, kind: "output", source: "session/7/act/1/1/edit", path })) : [],
        ],
      } };
      if (mode === "materials") return { ...ok, index: { stamp: "materials/7", steps: [], tasks: [], artifacts: [], materials: [
        { name: "frost.csv", revision: 1, at, source: "session/7/entry/1", text: "Month,Frost\nMarch,2\nApril,1\n" },
        { name: "frost.csv", revision: 2, at, source: "session/7/entry/4", text: "Month,Frost\nMarch,1\nApril,0\n" },
        { name: "planting.pdf", revision: 1, at, source: "session/7/entry/4", text: "", file: { name: "planting.pdf", path: "attachments/1/planting.pdf", bytes: 48_213 } },
      ] } };
      if (mode === "save") {
        const bytes = path === "种植手册.docx" ? await toWord(parseMarkdown(morning, filed)) : new TextEncoder().encode(later[path] ?? made[path] ?? "# Garden calendar");
        return { ...ok, page: { bytes: bytes.length, data: "data:application/octet-stream;base64," + btoa(Array.from(bytes, byte => String.fromCharCode(byte)).join("")) } };
      }
      if (mode === "preview" && path in later) return { ...ok, readAt: held, page: { image: photo, modified: at, bytes: 48_213 } };
      if (mode === "artifact") return { ...ok, page: { text: path === "6" ? "diff --git a/calendar.md b/calendar.md\n--- a/calendar.md\n+++ b/calendar.md\n" + patch : "Dates corrected." } };
      if (path === "missing.md") return { ...ok, refusal: { words: { key: "inspect.missing" } } };
      const diff = mode === "changes" || mode === "committed";
      return { ...ok, readAt: held, page: {
        ...(diff ? { base: earlier.commit, head: pin.head, candidate: pin.commit, destination: "main" } : {}),
        ...(!path ? { items: [{ path: "calendar.md", folder: false, untracked: false, added: 1, removed: 1 },
          ...state === "inspect-artifacts" ? [{ path: "autumn/calendar.md", folder: false, untracked: false, added: 14, removed: 6 }] : []] } :
          diff ? { text: patch } : { text: later[path] ?? made[path] ?? text, modified: at, bytes: (later[path] ?? made[path] ?? text).length }),
      } };
    }
    if (verb === "find") {
      const { text } = payload as { text: string };
      const places = sessions.flatMap(({ id, evidence: { request } }) => {
        const said = request!.brief, from = said.toLowerCase().indexOf(text.toLowerCase());
        return from < 0 ? [] : [{ place: id, total: 1, lines: [{ row: "entry/2", words: { key: "views.entry.brief" }, at, inside: false,
          before: said.slice(0, from), match: said.slice(from, from + text.length), after: said.slice(from + text.length) }] }];
      });
      return { ...ok, recalled: { places, left: 0 } };
    }
    if (verb === "impact") {
      const { text } = payload as { text: string };
      const read = impact.held.get(text);
      impact.asked.push(text);
      impact.held.delete(text);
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
    if (verb === "open") {
      const { brief, materials } = payload as { brief: string; materials?: { name: string; text: string }[] };
      opened = started(brief, materials?.map(file => ({ ...file, revision: 1 })));
      await store.retry();
      return { ...ok, taskId: "2", outcome: { key: "tasks.done.open" } };
    }
    if (verb === "stop" && state === "task-steer") {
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
    if (verb === "casting") return { ...ok, casting: (state === "settings-models" ? judged : casting)((payload as { value: RoleCast }).value) };
    if (row === "plugins" || row === "extensions") {
      const reply = added.press(row, verb, payload as object);
      if (verb !== "look") await store.retry();
      return reply;
    }
    if (verb === "read") return { ...ok, settings: home.read(payload as object) };
    if (verb === "write") {
      const reply = home.write(payload as object);
      if ((payload as { path?: string[] }).path?.[0] === "accounts") await store.retry();
      return reply;
    }
    if (row === "accounts" && verb !== "inspect") {
      const reply = signIns.press(verb, payload as Record<string, string>);
      await store.retry();
      return reply;
    }
    if (verb === "select" || row === "accounts") return ok;
    const text = (payload as { text?: string } | undefined)?.text;
    const item = sessions.find(s => s.id === row);
    if (verb === "groupBy" && text) {
      groupBy = text;
      await store.retry();
      return ok;
    }
    if (item?.navigation && sessionEdits.includes(verb)) {
      const nav = navigated(item.navigation, verb, version, text);
      sessions[sessions.indexOf(item)] = { ...item, text: nav.name ?? item.evidence.request!.brief, navigation: nav, version: item.version + 1 };
      await store.retry();
      return ok;
    }
    if (verb === "folder") return { ...ok, folder: (payload as { path?: string } | undefined)?.path ?? "/work/garden" };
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
    return { ...ok, outcome: { key: (["learn", "redirect"].includes(verb) ? "tasks.done." : "views.done.") + verb } };
  });
  return store;
}
