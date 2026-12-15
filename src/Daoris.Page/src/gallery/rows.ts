import type { OpenReply, Permission, PressReply, Row, SessionSection, WindowStatus } from "../gen/views.ts";
import { Store } from "../core/store.ts";

export const held = "2026-12-01T12:00:00Z";
const at = "2026-12-01T11:52:00Z";
const resolved = { provider: "Orchard", model: "Spring", effort: "high", account: "team" };
const wait = { key: "state.waiting-for-exit" };
function row(id: string, kind: string, fields: Partial<Row> = {}): Row {
  return { id, kind, words: { key: "views." + kind }, version: 1, children: [], acts: [], at, since: at, evidence: { seq: 9 }, ...fields };
}
function session(session: string, brief: string, latest: string, section: SessionSection, state: string): Row {
  const request = { session, role: "reviewer", brief, folder: "/garden", place: { names: [] } };
  return row("session/" + session, "session", {
    text: brief, latest, folder: request.folder, section, detail: { key: "views.state." + state },
    evidence: { seq: 14, request, resolved, attemptNumber: 1, profileHash: "e8c101", givenHash: "c615d7" },
  });
}

export function fixture(state: string, frame: (paint: () => void) => void = requestAnimationFrame) {
  const exiting = state === "exit";
  const evidence = state === "evidence";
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
  const always = { key: "always", args: { scope: "garden" } };
  const card: Permission = { seq: 28, version: 101, gate: 27, held: 26, kind: "act.publish", subject: "calendar",
    session: state === "home" ? "4" : "7", input: "Publish the autumn planting dates.", doors: ["publish"],
    deadline: "2026-12-01T12:10:00Z", choices: [{ key: "once" }, { key: "refuse" }, always] };
  const expired = state === "expired", pending = state === "pending";
  const choice = state === "denied" ? { key: "refuse" } : always;
  let status: WindowStatus = {
    stream: 1, revision: 1, ready: state !== "replay" && state !== "approval-replay",
    restart: state === "restart" ? { revision: 1, text: "Session 7 · Record unavailable" } : undefined,
    asks: ["home", "ask", "approval-replay"].includes(state) ? [card] : [],
    receipts: ["pending", "receipt", "denied", "reduced", "late", "expired"].includes(state) ? [{
      card, choice: expired ? undefined : choice, late: state === "late" ? 33 : undefined,
      outcome: expired ? { key: "views.ended" } : pending ? { key: "views.pending" } : state === "reduced" ? { key: "once" } : choice,
      word: expired ? "kernel.timed_out" : undefined,
      text: state === "denied" ? "Check the dates first." : state === "reduced" ? "The scope changed during approval. Allowed once." : undefined,
    }] : [],
  };
  const entry = (kind: string, text: string, n: number) => row("entry/" + n, "entry", {
    text, words: { key: "views.entry." + kind }, evidence: { seq: n, entry: { n, kind, text, pinned: false } },
  });
  let retries = 0;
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
      entry("brief", selected.text!, 2),
      row("attempt", "attempt", { words: { key: "views.attempt", args: { number: "1" } }, evidence: {
        seq: 3, attempt: { session, consumer: 4, role: "reviewer", attempt: 1, serves: false, place: { names: [] } },
        resolved, profileHash: "e8c101", givenHash: "c615d7" } }),
      row("run", "run", { words: { key: "views.run", args: { number: "1" } }, state: { key: "status.open" },
        wait: exiting ? wait : undefined, evidence: { seq: 4, how: { key: "status.cold" }, opening: { session, run: 1, provider: "Orchard",
          cast: resolved, how: "cold", seeding: "plain", sent: [], window: [], pinned: true, seeded: true, fill: 127, limit: 8192 } } }),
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
    const rows = [row("sessions", "list", { children: sessions.map(s => s.id) }), ...sessions, ...transcript,
      row("place/" + place, "page", { children: (selected ? transcript : sessions.slice(0, 1)).map(r => r.id),
        detail: state === "empty" ? { key: "empty" } : undefined })];
    return { status, snapshot: { place, seq: 1, rows } };
  }, frame, async () => ({
    fill: 127, limit: 8192, waiting: [], entries: [{ n: 2, source: "brief", words: { key: "views.entry.brief" }, text: active.text!, size: 17 }],
  }), async ({ row, version, verb, payload }): Promise<PressReply> => {
    const ok = { retryable: false };
    if (verb === "folder") return { ...ok, folder: "/garden" };
    if (verb === "preview") return { ...ok, preview: {
      cast: state === "missing" ? {} : resolved, givens: '{"queues":["garden"]}',
      origins: { role: { file: "garden.json", path: "roles.reviewer" } },
      missing: state === "missing" ? { key: "views.needProvider" } : undefined,
    } };
    if (verb === "start") return { ...ok, session: "7", outcome: { key: "views.started" } };
    if (verb === "answer") {
      if (row !== "ask/" + card.seq || version !== card.version) return { ...ok, refusal: { words: { key: "views.stale" } } };
      const choice = card.choices.find(c => c.key === (payload as { answer: string }).answer)!;
      status = { ...status, revision: status.revision + 1, asks: [], receipts: [{ card, outcome: choice, choice }] };
      store.status(status);
      return ok;
    }
    if (state === "retry" && verb === "send" && retries++ === 0) throw Error("Lost reply");
    if (state === "refused" && verb === "send" && retries++ === 0)
      return { ...ok, refusal: { words: { key: "views.denied" } } };
    return { ...ok, outcome: { key: "views.done." + verb } };
  });
  return store;
}
