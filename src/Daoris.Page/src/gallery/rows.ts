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
    text: brief, latest, folder: request.folder, section, state, detail: { key: "views.state." + state },
    evidence: { seq: 14, request, resolved, attemptNumber: 1, profileHash: "e8c101", givenHash: "c615d7" },
  });
}

export function fixture(state: string) {
  const exiting = state === "exit";
  const active = session("7", "Check the planting calendar", "The autumn dates have moved.", "active", exiting ? "Stopping" : "Working");
  if (exiting) active.wait = wait;
  const sessions = state === "empty" ? [] : [active,
    session("4", "整理花园笔记", "Should I include the greenhouse?", "needsYou", "WaitingOnPerson"),
    session("2", "Irrigation log", "Recorded the new readings.", "earlier", "Done"),
    session("1", "Seed inventory", "Missing stock count", "earlier", "Failed")];
  const status: WindowStatus = {
    stream: 1, revision: 1, ready: state !== "replay",
    restart: state === "restart" ? "Session 7 · Record unavailable" : undefined,
    asks: state === "home" ? [{ seq: 4, version: 5, kind: "act.publish", subject: "4", doors: ["publish"],
      deadline: "2026-12-01T12:10:00Z", scopes: ["garden"] }] : [],
  };
  const entry = (kind: string, text: string, n: number) => row("entry/" + n, "entry", {
    text, words: { key: "views.entry." + kind }, evidence: { seq: n, entry: { n, kind, text, pinned: false } },
  });
  const store = new Store(async ({ place, tail }): Promise<OpenReply> => {
    if (!status.ready) return { status, refusal: { words: { key: "views.replaying" } } };
    const transcript = place === "home" ? [] : [
      ...(!tail ? [row("earlier", "earlier", { words: { key: "views.earlier", args: { number: "1" } } })]
        : [entry("instructions", "Read the garden log first.", 1)]),
      entry("brief", sessions.find(s => s.id === place)!.text!, 2),
      row("run", "run", { words: { key: "views.run", args: { number: "1" } }, state: "open",
        wait: exiting ? wait : undefined, evidence: { seq: 4, opening: { session: "7", run: 1, provider: "Orchard",
          cast: resolved, how: "cold", seeding: "plain", sent: [], window: [], pinned: true, seeded: true, fill: 127, limit: 8192 } } }),
      row("turn", "turn", { words: { key: "views.turn", args: { number: "1" } }, state: "running",
        evidence: { seq: 5, requested: resolved, ran: { ...resolved, model: "Summer" }, usage: { input: 213, output: 87 } } }),
      entry("thought", "Compare both sides of the equinox.", 3),
      row("act", "act", { state: "Done", evidence: { seq: 7, intent: { session: "7", class: "read", caught: "seen",
        act: { id: "check", run: 1, turn: 1 }, input: "calendar.txt" }, entry: { n: 4, kind: "result", text: "March 21", pinned: false } } }),
      entry("text", sessions.find(s => s.id === place)!.latest!, 5),
      { ...entry("message", "Check the notes for March too.", 6), state: "taken" },
      state === "stream" ? row("stream", "stream", { text: "I found the first frost date in…" }) :
        entry("partial", "The two dates differ by", 7),
    ];
    const rows = [row("sessions", "list", { children: sessions.map(s => s.id) }), ...sessions, ...transcript,
      row("place/" + place, "page", { children: transcript.map(r => r.id) })];
    return { status, snapshot: { place, seq: 1, rows } };
  }, requestAnimationFrame, async () => ({
    fill: 127, limit: 8192, waiting: [], entries: [{ n: 2, source: "brief", text: active.text!, size: 17 }],
  }));
  return store;
}
