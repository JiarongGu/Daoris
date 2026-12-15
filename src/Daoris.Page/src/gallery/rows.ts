import type { OpenReply, Row, SessionSection, WindowStatus } from "../gen/views.ts";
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
  if (exiting) active.detail = wait;
  const next = "2026-12-01T13:00:00Z";
  if (evidence) {
    active.detail = { key: "views.reset" };
    active.evidence.waitReason = { key: "status.limit" };
    active.until = next;
    active.evidence.waiting = { session: "7", reason: "limit", next, until: next, attempt: 1, probe: false };
  }
  const sessions = state === "empty" ? [] : [active,
    session("4", "整理花园笔记", "Should I include the greenhouse?", "needsYou", "WaitingOnPerson"),
    session("2", "Irrigation log", "Recorded the new readings.", "earlier", "Done"),
    session("1", "Seed inventory", "Missing stock count", "earlier", "Failed")];
  let status: WindowStatus = {
    stream: 1, revision: 1, ready: state !== "replay",
    restart: state === "restart" ? { revision: 1, text: "Session 7 · Record unavailable" } : undefined,
    asks: state === "home" ? [{ seq: 4, version: 5, kind: "act.publish", subject: "4", doors: ["publish"],
      deadline: "2026-12-01T12:10:00Z", choices: [{ key: "once" }, { key: "refuse" }, { key: "always", args: { scope: "garden" } }] }] : [],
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
      row("turn", "turn", { words: { key: "views.turn", args: { number: "1" } }, state: { key: "status.running" },
        evidence: { seq: 5, requested: resolved, ran: { ...resolved, model: "Summer" }, usage: { input: 213, output: 87 } } }),
      entry("thought", "Compare both sides of the equinox.", 3),
      row("act", "act", { state: { key: evidence ? "status.cutoff" : "status.done" }, detail: evidence ? { key: "views.unknown" } : undefined,
        evidence: { seq: 7, action: { key: "status.read" }, caught: { key: "status.seen" }, intent: { session, class: "read", caught: "seen",
        act: { id: "check", run: 1, turn: 1 }, input: "calendar.txt" }, entry: { n: 4, kind: "result", text: "March 21", pinned: false } } }),
      entry("text", selected.latest!, 5),
      { ...entry("message", "Check the notes for March too.", 6), state: { key: "status.taken" } },
      state === "stream" ? row("stream", "stream", { text: "I found the first frost date in…" }) :
        entry("partial", "The two dates differ by", 7),
      ...(evidence ? [row("limit", "limit", { words: { key: "views.limit.waiting" }, wait: active.detail, until: next,
        evidence: { seq: 10, waiting: active.evidence.waiting, waitReason: active.evidence.waitReason } })] : []),
    ];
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
  }));
  return store;
}
