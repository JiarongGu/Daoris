// The tasks the gallery shows: one person's garden, late one morning. Every place gets what Views would send it: the open task's whole tree in full, and of
// every other task only what the list beside it needs.
import type { BoardImpact, BoardTask, PermissionReceipt, Row, Signal, SessionSection, Words } from "../gen/views.ts";
import { requests } from "./frames.ts";
import { row } from "./row.ts";

const day = (time: string) => `2026-12-01T${time}:00Z`;
const you: Words = { key: "views.entry.message" }, daoris: Words = { key: "views.shell" };
const summer = "Orchard · Summer", spring = "Meadow · Spring", autumn = "Grove · Autumn";

// What Delivery proved, read by the checks, the history and the landing.
export const earlier = { seq: 11, commit: "b6208def", tree: "697cf3fe", head: "b8d3a14c", merged: false };
export const pin = { seq: 22, commit: "d1ec391e", tree: "b1517cd4", head: "a63021fc", merged: true, command: "ship" };
export const proof = { state: { key: "views.land.landed" }, line: "main", commit: pin.commit, tree: pin.tree,
  head: "f367b275", paths: [], proof: { key: "views.land.content" } };
export const dates = { name: "dates", run: "check dates", minutes: 10 };
export const fix = { before: earlier, checks: [dates], session: "25", submitted: pin };
const result = { commit: pin.commit, tree: pin.tree, round: 1 };

type Line = [time: string, who: string | Words, key: string, signal: Signal, fields?: { text?: string; target?: string; detail?: Words; args?: Record<string, string>;
  materials?: BoardTask["materials"] }];
type Told = { row: Row; story: Line[]; receipt?: PermissionReceipt };

const now = (key: string, args?: Record<string, string>): Words => ({ key: "views.now." + key, args });
const by = (key: string, who: string) => now(key, { who });
const moved = (from: string, to: string): Words => ({ key: "views.move.ran", args: { from, to } });
const seen = { position: 8, seen: 8, unread: false, pinned: false, archived: false, muted: false };

function agent(session: string, who: string, role: string, within: string, time: string, state: string, signal: Signal, section: SessionSection, fields: Partial<Row> = {}): Row {
  const request = { session, role, lessons: [], brief: "Work on the task.", folder: "/work/room-" + session, place: { names: [] }, readOnly: false,
    readerDoors: [], readerMay: [], avoid: [], sources: [] };
  const [provider, model] = who.split(" · ");
  return row("session/" + session, "session", { who, within, at: day(time), since: day(time), signal, section, folder: request.folder, navigation: seen,
    detail: { key: "views.state." + state }, groups: { repository: request.folder, role }, evidence: { seq: 14, request, resolved: { provider, model } }, ...fields });
}

function told(id: string, text: string, time: string, detail: Words, signal: Signal, section: SessionSection, task: Partial<BoardTask>, story: Line[],
  fields: Partial<Row> = {}): Told {
  const offered = fields.acts ?? ["note", "learn", "pause", "stop", "redirect"];
  const count = 1 + (fields.children?.length ?? 0);
  return { story, row: row("task/" + id, "task", { text, at: day(time), detail, signal, section, words: { key: "views.request" }, acts: offered,
    groups: { repository: task.repository || undefined, role: task.role ?? "writer" }, navigation: task.answers ? undefined : seen, ...fields,
    task: { repository: "", role: "writer", brief: "", notes: [], lessons: [], materials: [], blockers: [], targets: [], retrospectives: [], affected: [],
      steering: ["pause", "resume", "stop", "redirect"].filter(name => offered.includes(name)).map(action => ({ action, single: true, count })),
      talk: offered.includes("redirect") ? { row: "task/" + id, verb: "redirect" } : undefined,
      revision: 18, noteCount: 0, passed: 0, coverage: { key: "map.pending" }, branch: "", folder: "", ...task } }) };
}

const project = { repository: "garden", branch: "main", folder: "/work/garden", affected: ["garden"], role: "builder" };
const drafting = ["note", "split", "wait", "learn", "pause", "stop", "redirect"];
const weather = (revision: number) => ({ name: "weather.csv", text: "day,low\nSaturday,6\nSunday,3\n", revision });

/// Everything the tasks of one state add to a snapshot. `impact` is what the Map says of the task under checks.
export function garden(state: string, revision: number, impact?: BoardImpact) {
  const asking = state === "home", landing = state === "task-landing";
  const agents = [
    agent("21", spring, "writer", "task/2", "11:58", "Working", "live", "active", { text: "Planting calendar", acts: ["send", "interrupt", "stop"] }),
    agent("22", autumn, "writer", "task/3", "11:38", "Done", "ok", "earlier", { text: "Frost dates for each bed" }),
    agent("23", autumn, "writer", "task/5", "11:57", "Working", "live", "active", { text: "Seed amounts", acts: ["send", "interrupt", "stop"] }),
    agent("24", summer, "writer", "task/6", "11:49", "WaitingOnPerson", "you", "needsYou", { text: "Open day notice", acts: ["send", "stop"],
      question: "Should the notice give a rain date?\n\nIt changes the last line. With a rain date people can plan a second day. Without one the notice stays short." }),
    agent("25", autumn, "builder", "task/4", "11:55", asking ? "Acting" : "Done", asking ? "you" : "ok", asking ? "needsYou" : "earlier", { text: "Soil readings" }),
    agent("26", autumn, "writer", "task/7", "10:40", "Done", "ok", "earlier", { text: "Summary of the March meeting" }),
    agent("27", spring, "reader", "task/7", "10:44", "Done", "ok", "earlier", { text: "Summary of the March meeting" }),
    agent("28", autumn, "writer", "task/8", "11:20", "Done", "ok", "earlier", { text: "Watering guide in plain words" }),
    agent("29", summer, "reader", "task/8", "11:26", "Done", "ok", "earlier", { text: "Watering guide in plain words" }),
    agent("30", summer, "builder", "task/10", "11:51", "Working", "live", "active", { text: "Planting page for the website", acts: ["send", "interrupt", "stop"] }),
  ];
  const calendar = "Make a one-page planting calendar for the spring beds. Take the frost dates from the weather log and keep it simple enough to print.";
  const tasks: Told[] = [
    { ...told("2", "Planting calendar", "11:58", by("working", spring), "live", "active",
      { brief: calendar, materials: [weather(2)], holder: "session/21", noteCount: 1 }, [
        ["11:02", you, "asked", "person", { text: calendar, materials: [weather(1)] }],
        ["11:02", summer, "started", "live", { target: "session/21" }],
        ["11:06", summer, "asks", "rest", { text: "The greenhouse has its own dates. Should it be in the calendar?", target: "session/21" }],
        ["11:20", you, "answered", "person", { text: "Yes, in a column of its own.", target: "session/21" }],
        ["11:24", summer, "gave", "move", { text: "Frost dates for each bed", target: "task/3" }],
        ["11:25", summer, "gave", "move", { text: "Seed amounts", target: "task/5" }],
        ["11:31", you, "redirect", "person", { text: "Use the new weather log.", materials: [weather(2)] }],
        ["11:38", autumn, "returned", "ok", { text: "Frost dates for each bed", target: "task/3" }],
        ["11:41", summer, "agent", "move", { detail: moved(summer, spring), target: "session/21",
          text: "The beds and their frost dates are in. The greenhouse column and the print layout are left." }],
      ], { sessions: ["session/21", "session/22", "session/23"], children: ["task/3", "task/5"] }),
      receipt: { card: { seq: 41, version: 0, kind: "act.run@1", subject: "print", session: "21", action: { key: "door.run" }, input: "make print-preview",
        doors: ["shell"], choices: [], deliversRefusalReason: false }, choice: { key: "once" }, state: "allowed", outcome: { key: "views.allowedOnce" }, decidedAt: day("11:45"),
        revocations: [], retained: [] } },
    told("3", "Frost dates for each bed", "11:38", now("done"), "ok", "earlier",
      { brief: "Read the frost dates for each bed from weather.csv.", answers: "task/2", materials: [weather(2)],
        result: { text: "Bed A: 14 March\nBed B: 21 March\nGreenhouse: no frost", writer: "22", changes: 1, number: 1, reading: false } }, [
        ["11:24", summer, "asked", "person", { text: "Read the frost dates for each bed from weather.csv." }],
        ["11:24", autumn, "started", "live", { target: "session/22" }],
        ["11:38", autumn, "result", "live", { text: "Bed A: 14 March\nBed B: 21 March\nGreenhouse: no frost", target: "session/22" }],
      ], { sessions: ["session/22"], acts: ["note", "learn"] }),
    told("5", "Seed amounts", "11:57", by("working", autumn), "live", "active",
      { brief: "Work out how much seed each bed needs.", answers: "task/2", holder: "session/23" }, [
        ["11:25", summer, "asked", "person", { text: "Work out how much seed each bed needs." }],
        ["11:25", autumn, "started", "live", { target: "session/23" }],
      ], { sessions: ["session/23"] }),
    told("6", "Open day notice", "11:49", by("asks", summer), "you", "needsYou",
      { brief: "Write a short notice for the open day on Saturday the 21st.", holder: "session/24", talk: { row: "session/24", verb: "send" } }, [
        ["11:44", you, "asked", "person", { text: "Write a short notice for the open day on Saturday the 21st." }],
        ["11:44", summer, "started", "live", { target: "session/24" }],
        ["11:49", summer, "asks", "you", { text: "Should the notice give a rain date?\n\nIt changes the last line. With a rain date people can plan a second day. Without one the notice stays short.",
          target: "session/24" }],
      ], { sessions: ["session/24"] }),
    told("7", "Summary of the March meeting", "10:44", now("done"), "ok", "earlier",
      { brief: "Turn the notes into a summary anyone can read in a minute.", materials: [{ name: "notes.txt", text: "Budget 400. Beds B and C move. Open day the 21st.", revision: 1 }],
        result: { text: "What was decided\n- The open day is Saturday the 21st.\n- Beds B and C move next to the greenhouse.\n- The spring budget is 400.\n\nWhat comes next\n- Move the beds before the frost ends.\n- Print the notice by the 10th.",
          writer: "26", changes: 1, number: 1, reading: false, files: [{ name: "notices/march-summary.md", bytes: 2_412 }, { name: "beds/open-day-volunteers-and-beds.csv", bytes: 48_213 }],
          verdict: { key: "views.review.pass" }, findings: "Every point is in the notes. The budget and both dates match.",
          reader: { session: "27", provider: "Meadow", model: "Spring", effort: "high", family: "oak", fallback: false } } }, [
        ["10:12", you, "asked", "person", { text: "Turn the notes into a summary anyone can read in a minute.", materials: [{ name: "notes.txt", text: "Budget 400. Beds B and C move. Open day the 21st.", revision: 1 }] }],
        ["10:12", summer, "started", "live", { target: "session/26" }],
        ["10:19", summer, "limit", "rest", { target: "session/26" }],
        ["10:19", daoris, "move", "move", { detail: moved(summer, autumn), target: "session/26" }],
        ["10:26", you, "said", "person", { text: "Say what comes next too.", target: "session/26" }],
        ["10:40", autumn, "result", "live", { target: "session/26", text: "What was decided\n- The open day is Saturday the 21st.\n- Beds B and C move next to the greenhouse.\n- The spring budget is 400.\n\nWhat comes next\n- Move the beds before the frost ends.\n- Print the notice by the 10th." }],
        ["10:44", spring, "pass", "ok", { text: "Every point is in the notes. The budget and both dates match.", target: "session/27" }],
      ], { sessions: ["session/26", "session/27"], acts: ["note", "learn", "redirect"] }),
    told("8", "Watering guide in plain words", "11:26", by("changes", summer), "you", "needsYou",
      { brief: "Rewrite the watering guide so a new volunteer can follow it.",
        result: { text: "Water in the morning.\nBeds A and B: one can each.\nGreenhouse: half a can, and only when the soil is dry.", writer: "28", changes: 0, number: 1, reading: false,
          verdict: { key: "views.review.fix" }, findings: "The guide leaves out bed C. Say what to do on rainy days.",
          reader: { session: "29", provider: "Orchard", model: "Summer", family: "elm", fallback: false } } }, [
        ["11:08", you, "asked", "person", { text: "Rewrite the watering guide so a new volunteer can follow it." }],
        ["11:08", autumn, "started", "live", { target: "session/28" }],
        ["11:20", autumn, "result", "live", { target: "session/28", text: "Water in the morning.\nBeds A and B: one can each.\nGreenhouse: half a can, and only when the soil is dry." }],
        ["11:26", summer, "fix", "fail", { target: "session/29", text: "The guide leaves out bed C. Say what to do on rainy days." }],
      ], { sessions: ["session/28", "session/29"], acts: ["accept", "note", "abandon", "claim", "learn", "pause", "stop", "redirect"] }),
    told("4", "Soil readings", "11:55", asking ? by("permission", autumn) : now("checks", { passed: "2", total: "5" }), asking ? "you" : "live", asking ? "needsYou" : "active",
      { ...project, brief: "Check the soil log against npm/seed-kit.", pin, previous: earlier, fix, impact, passed: 2, landings: [{ state: { key: "views.land.unknown" }, line: "main",
        commit: "b6208def", tree: "697cf3fe", head: "b8d3a14c", paths: ["garden/soil.csv"] }], requirements: [
        { ...result, name: "soil", run: "check soil", state: { key: "views.check.passed" } },
        { ...result, ...dates, state: { key: "views.check.failed" }, reason: "check exited 1.",
          output: "garden/soil.csv:3\n  02 Dec  8.2\n  <date>  7.9\nMissing date on line 3." },
        { ...result, name: "报表", run: "report", state: { key: "views.check.running" } },
        { ...result, name: "review", role: "critic", scope: "wide", state: { key: "views.check.passed" },
          review: { session: "27", provider: "orchard", family: "oak", model: "oak-4", effort: "high", revision: "761a", patch: "ac52",
            verdict: { key: "views.review.pass" }, findings: "The planting order fits the forecast.", fallback: false } },
        { ...result, name: "review", role: "critic", scope: "close", state: { key: "views.check.failed" },
          review: { session: "29", provider: "orchard", family: "oak", model: "oak-4", revision: "761a", patch: "ac52",
            verdict: { key: "views.review.fix" }, findings: "请保留第 3 行的日期。", fallback: true } },
      ] }, [
        ["10:58", you, "asked", "person", { text: "Check the soil log against npm/seed-kit." }],
        ["10:58", autumn, "started", "live", { target: "session/25" }],
        ["11:30", autumn, "submitted", "live", { text: "Two readings had no date. Both have one now.", target: "session/25" }],
        ["11:52", daoris, "checks", "fail", { args: { passed: "2", total: "5" } }],
      ], { sessions: ["session/25"], acts: ["note", "learn", "pause", "stop", "redirect"] }),
    told("1", "Irrigation log", "09:40", now("landed"), "ok", "earlier",
      { ...project, brief: "Review the missed readings from last week.", pin, previous: earlier, landings: [proof], passed: 1, outcome: { key: "views.record.landed" },
        requirements: [{ ...result, ...dates, state: { key: "views.check.passed" }, output: "All dates present." }], retrospectives: ["task/9"] }, [
        ["08:55", you, "asked", "person", { text: "Review the missed readings from last week." }],
        ["08:55", autumn, "started", "live"],
        ["09:20", autumn, "submitted", "live", { text: "Three readings are back in the log." }],
        ["09:31", daoris, "checks", "ok", { args: { passed: "1", total: "1" } }],
        ["09:40", daoris, "landed", "ok"],
      ], { acts: ["note", "retrospective", "learn"] }),
    told("9", "Explain the date format in the irrigation guide", "11:40", landing ? now("readyToLand") : now("checks", { passed: "0", total: "1" }), landing ? "you" : "live",
      landing ? "needsYou" : "active", { ...project, brief: "Say in the guide which date format the log uses.", source: "task/1", pin, passed: landing ? 1 : 0,
        retrospective: { key: "views.record.retrospective" }, outcome: landing ? { key: "views.record.readyToLand" } : undefined, hold: landing ? { key: "views.land.disabled" } : undefined,
        requirements: [{ ...result, ...dates, state: { key: landing ? "views.check.passed" : "views.check.running" }, output: landing ? "All dates present." : undefined }] }, [
        ["11:10", you, "retrospective", "person", { text: "Say in the guide which date format the log uses." }],
        ["11:10", autumn, "started", "live"],
        ["11:32", autumn, "submitted", "live", { text: "The guide now says year, month, day." }],
        ["11:39", daoris, "checks", landing ? "ok" : "live", { args: { passed: landing ? "1" : "0", total: "1" } }],
        ...landing ? [["11:40", daoris, "readyToLand", "ok"] as Line] : [],
      ], { acts: landing ? ["note", "land", "abandon", "claim", "learn", "pause", "stop", "redirect"] : ["note", "learn", "pause", "stop", "redirect"] }),
    told("10", "Planting page for the website", "11:51", by("working", summer), "live", "active",
      { ...project, brief: "Add a page that shows what is planted where.", holder: "session/30", revision, targets: ["4"] }, [
        ["11:14", you, "asked", "person", { text: "Add a page that shows what is planted where." }],
        ["11:14", summer, "started", "live", { target: "session/30" }],
        ["11:21", you, "added", "move", { text: "Photos of the beds", target: "task/11" }],
      ], { sessions: ["session/30"], children: ["task/11"], acts: drafting }),
    told("11", "Photos of the beds", "11:21", now("waits", { task: "Soil readings" }), "rest", "active",
      { ...project, brief: "Add a photo for each bed.", targets: ["4"], blockers: [{ words: { key: "tasks.wait.task" }, target: "task/4" }] }, [
        ["11:21", you, "asked", "person", { text: "Add a photo for each bed." }],
      ], { acts: ["note", "abandon", "learn", "pause", "stop", "redirect"] }),
    told("13", "整理花园会议纪要", "09:12", now("done"), "ok", "earlier",
      { brief: "把会议记录整理成一页纪要。", result: { text: "开放日定在 21 日，B、C 两块花床移到温室旁边。", writer: "26", changes: 0, number: 1, reading: false, verdict: { key: "views.review.pass" } } }, [
        ["08:50", you, "asked", "person", { text: "把会议记录整理成一页纪要。" }],
      ], { acts: ["note", "learn", "redirect"] }),
    told("14", "Open day budget", "08:30", now("abandoned"), "rest", "earlier", { brief: "Estimate what the open day costs." }, [
      ["08:12", you, "asked", "person", { text: "Estimate what the open day costs." }],
      ["08:30", you, "dropped", "rest"],
    ], { acts: ["note", "learn"] }),
  ];
  return world(tasks, agents, ["6", "2", "4", "8", "10", "9", "7", "1", "13", "14"], ["task/8", "session/24", ...landing ? ["task/9"] : []]);
}

/// A person's very first task, as it stands a moment after they pressed Start work.
export const started = (brief: string, materials: BoardTask["materials"] = []) => world([
  told("2", brief.split("\n")[0]!, "11:59", by("working", summer), "live", "active", { brief, materials, holder: "session/21" }, [
    ["11:59", you, "asked", "person", { text: brief, materials: materials.length ? materials : undefined }],
    ["11:59", summer, "started", "live", { target: "session/21" }],
  ], { sessions: ["session/21"] }),
], [agent("21", summer, "writer", "task/2", "11:59", "Working", "live", "active", { text: brief, acts: ["send", "interrupt", "stop"] })], ["2"], []);

export type World = ReturnType<typeof world>;
function world(tasks: Told[], agents: Row[], order: string[], attention: string[]) {
  const known = new Map(tasks.map(item => [item.row.id, item]));
  const roots = tasks.filter(item => !tasks.some(other => other.row.children.includes(item.row.id)));

  // A task page gets its whole tree, a conversation the task it works on, and Home everything.
  function full(place: string) {
    if (place === "home") return new Set(known.keys());
    const inside = (id: string): string[] => [id, ...known.get(id)?.row.children.flatMap(inside) ?? []];
    const root = roots.find(item => inside(item.row.id).includes(place));
    return new Set(root ? inside(root.row.id) : [agents.find(item => item.id === place)?.within ?? ""]);
  }

  function open(place: string) {
    const whole = full(place), item = known.get(place);
    const rows = tasks.map(({ row }) => whole.has(row.id) ? row : { ...row, task: undefined, children: [], acts: [] });
    const lines = item?.story.map(([time, who, key, signal, { args, target, materials, ...fields } = {}], n) => row(`${place}/step/${n + 1}`, "step", {
      at: day(time), signal, words: { key: "views.story." + key, args }, ...fields,
      step: { who: typeof who === "string" ? { key: "views.who", args: { name: who } } : who, target, materials } })) ?? [];
    const receipt = item?.receipt;
    if (receipt) lines.push(row("receipt/" + receipt.card.seq, "receipt", { receipt, words: receipt.outcome, at: receipt.decidedAt!, since: receipt.decidedAt! }));
    return { rows: [...rows, ...lines], children: lines.map(line => line.id) };
  }

  return { agents, open, order: order.map(id => "task/" + id), attention };
}

export const hasTasks = (state: string) => ["home", "results", "conversation"].includes(state) || state in requests;
