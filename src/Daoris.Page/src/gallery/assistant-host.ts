import { configureBridge, eventBus, type IpcRequest } from "@shenora/react";
import type { CompactionStage, CompactionView, ContextCategory, ContextCut, ContextEntry, ContextReply, ContextRequest } from "../gen/views.ts";
import { weight } from "../core/context.ts";
import type {
  ActDetail, BoardMaterial, BoardTask, Cast, Deed, KeptFile, OpenReply, OpenRequest, PaneArtifact, PendingInput, Permission, PlanStep, PressReply, PressRequest, Row, Signal, WindowChange, WindowStatus, Words,
} from "../gen/views.ts";
import { moment } from "../core/clock.ts";
import { imageType } from "@daoris/documents";
import { keptAt } from "../core/files.ts";
import { sessionEdits, type Material } from "../core/press.ts";
import { lang } from "../core/translate.ts";
import { countOf } from "../core/usage.ts";
import { row, stepRow, taskRow } from "./row.ts";
import { navigated } from "./rows.ts";
import { installed } from "./extensions.ts";
import { providers, settings } from "./settings.ts";

/// A host of its own for the preview. It answers OPEN, PRESS and CONTEXT and says CHANGE and STATUS, through the page's real bridge, and knows nothing of what
/// draws them. Its agents work at a pace a person can follow. Nothing outside the page is read or written.
type Step = { does: Deed; path?: string; code?: string; text?: string; output?: string; patch?: string; write?: string; fails?: string; child?: string; ms?: number };
type Wait = (ms: number) => Promise<void>;
type Talk = {
  id: string; place: string; brief: string; cast: Cast; lines: string[]; from: number; queue: PendingInput[]; given: { row: string; at: string; files: Material[] }[];
  made: PaneArtifact[]; plan: PlanStep[]; n: number; turn: number; acts: number; streams: number; outputs: number;
  /** The stretch of work and the turn under way, and how to end them. */
  work?: string; running?: string; stream?: string; stop?: AbortController;
  /** Where the person had read to, and the mark drawn there while they stay. */
  unseen?: number; mark?: number; painted: number;
  /** What the person may do here now. The row only tells it. */
  may: Set<string>;
  /** Begun in the person's own words, which no sample answer fits: it makes a first version of them, or reads one. */
  own?: "makes" | "reads" | "role";
  /** The line of the compaction the person asked for and that is still to come, what a summary has taken the place of, and what was made of it so far. */
  room?: string; covered: Set<string>; recap?: string; cuts: ContextCut[];
  /** Nobody has counted the window since it was compacted or changed hands, and the next summary fails, so that trying again can be tried. */
  uncounted?: boolean; falters?: boolean;
};
/// A request given to the team, and who works on it.
type Request = { file?: Material; place: string; title: string; lines: string[]; n: number; maker?: Talk };
type Said = { text?: string; materials?: Material[]; entry?: number; answer?: string; scope?: string; mode?: string; path?: string; at?: number; instead?: boolean; provider?: string; model?: string;
  brief?: string; title?: string; role?: string; folder?: string; repository?: string; upload?: string; name?: string; offset?: number; total?: number; data?: string };

const orchard: Cast = { provider: "Orchard", model: "Spring", effort: "high" }, meadow: Cast = { provider: "Meadow", model: "Spring", effort: "medium" };
/// What an agent's program takes along beside the conversation. Orchard tells its parts by its own names, with one it has at hand and has not loaded. Meadow tells
/// a total and nothing more.
const along: ContextCategory[] = [
  { id: "system_prompt", name: "System prompt", tokens: 620, deferred: false }, { id: "tools", name: "Tool definitions", tokens: 940, deferred: false },
  { name: "Memory files", tokens: 180, deferred: false }, { name: "Tools of the season almanac and the greenhouse log (deferred)", tokens: 5400, deferred: true },
], untold = 1900;
const named = ({ provider, model }: Cast) => [provider, model].filter(Boolean).join(" · ");
const ago = (minutes: number) => moment(minutes * 60_000), stamp = () => ago(0);
const ok: PressReply = { retryable: false }, refuse = (key: string): PressReply => ({ retryable: false, refusal: { words: { key } } });
const ended = { key: "status.yielded" }, person: Words = { key: "views.entry.message" };
const fresh = { position: 0, seen: 0, unread: false, pinned: false, archived: false, muted: false };
/// What new work is called until somebody names it: its first line, or the first file that came with it.
const titleOf = (text = "", files: readonly { name: string }[] = []) => text.trim().split("\n")[0]!.slice(0, 60) || files[0]?.name || "";

const calendar = `# 花园日历

## 春季

| 花床 | 种什么 | 日期 |
| :-- | :-- | :-- |
| 北侧 | 郁金香 | 3 月 21 日 |
| 南侧 | 番茄苗 | 4 月 3 日 |

浇水以温室记录为准。
`;
const moved = calendar.replace("3 月 21 日", "3 月 28 日").replace("4 月 3 日", "4 月 10 日");
const frost = "月份,霜冻天数,最后一次\n三月,6,3 月 24 日\n四月,1,4 月 6 日\n五月,0,\n";
const patch = `@@ -4,5 +4,5 @@
 | 花床 | 种什么 | 日期 |
 | :-- | :-- | :-- |
-| 北侧 | 郁金香 | 3 月 21 日 |
-| 南侧 | 番茄苗 | 4 月 3 日 |
+| 北侧 | 郁金香 | 3 月 28 日 |
+| 南侧 | 番茄苗 | 4 月 10 日 |
`;
const reading: Step[] = [
  { does: "read", path: "garden/calendar.md", output: calendar },
  { does: "read", path: "garden/frost.csv", output: frost },
  { does: "run", code: "node check.ts --year 2026", text: "核对日期", output: "frost.csv:4 最后一次霜冻没有日期\n1 个问题\n", fails: "frost.csv:4 最后一次霜冻没有日期" },
];
const changing: Step[] = [
  { does: "edit", path: "garden/calendar.md", patch, write: moved, output: "已写入" },
  { does: "run", code: "node check.ts --year 2026", text: "再核对一次", output: "12 个日期都对得上\n" },
];
const result = `两处日期要往后挪一周，**已经改好了**：

| 花床 | 原来 | 现在 |
| :-- | :-- | :-- |
| 北侧 · 郁金香 | 3 月 21 日 | 3 月 28 日 |
| 南侧 · 番茄苗 | 4 月 3 日 | 4 月 10 日 |

改动已写入 \`calendar.md\`。五月没有霜冻，所以那一格空着是对的。`;

export type Host = { restart: () => void; dispose: () => void };

/// Stands in for Daoris behind the bridge. `pace` stretches or shortens every wait.
export function pretend(pace = 1): Host {
  const requests = new Map<string, Request>(), book = settings("settings-extensions"), added = installed("settings-extensions");
  const rows = new Map<string, Row>(), homes = new Map<string, string | undefined>(), talks = new Map<string, Talk>(), details = new Map<string, ActDetail>();
  const files = new Map([["garden/calendar.md", calendar], ["garden/frost.csv", frost]]);
  // What was handed over as it is: every part that has come of it, as base64, and where it is kept once all of it is here.
  const arriving = new Map<string, string>(), handed = new Map<string, { file: KeptFile; data: string }>();
  const changed = new Set<string>(), removed = new Set<string>(), answers = new Map<string, (choice: Words, text?: string) => void>(), done = new Map<string, PressReply>();
  let open = "session/31", seq = 1, serial = 40, queued = false, gone = false;
  let status: WindowStatus = { stream: 1, revision: 1, ready: true, asks: [] };

  function put(next: Row, home?: string) {
    rows.set(next.id, { ...next, version: (rows.get(next.id)?.version ?? 0) + 1 });
    homes.set(next.id, home);
    removed.delete(next.id);
    changed.add(next.id);
    later();
  }
  const alter = (id: string, fields: Partial<Row>) => put({ ...rows.get(id)!, ...fields }, homes.get(id));
  function drop(id: string) {
    rows.delete(id);
    changed.delete(id);
    removed.add(id);
    later();
  }
  const here = (id: string) => homes.get(id) === undefined || homes.get(id) === open;
  // Everything one step of the work touches goes out as one change.
  function later() {
    if (queued) return;
    queued = true;
    queueMicrotask(flush);
  }
  function flush() {
    queued = false;
    const upsert = [...changed].filter(here).map(id => rows.get(id)!), remove = [...removed].filter(here);
    changed.clear();
    removed.clear();
    if (gone || !status.ready || !upsert.length && !remove.length) return;
    eventBus.emit({ module: "VIEWS", type: "CHANGE", payload: { stream: status.stream, change: { seq: ++seq, upsert, remove } } satisfies WindowChange });
  }
  function state(next: Partial<WindowStatus>) {
    status = { ...status, ...next, revision: status.revision + 1 };
    if (!gone) eventBus.emit({ module: "VIEWS", type: "STATUS", payload: status });
  }

  /// Lays a conversation's lines in their order, from where the person reads and with the mark at what they had not seen.
  function lay({ place, lines, from, mark, running, outputs }: Talk) {
    const cut = Math.max(from, mark ?? from);
    put(row("place/" + place, "page", { outputs, children: [
      ...from ? [place + "/earlier"] : [], ...lines.slice(from, cut), ...mark === undefined ? [] : [place + "/new"], ...lines.slice(cut), ...running ? [running] : []] }), place);
  }
  /// Paints a conversation: its entry in the list, and its lines.
  function show(talk: Talk, fields: Partial<Row> = {}) {
    const { place, lines } = talk, prior = rows.get(place)!, nav = prior.navigation!;
    if (place !== open && lines.length > talk.painted) talk.unseen ??= talk.painted;
    talk.painted = lines.length;
    if (fields.acts) talk.may = new Set(fields.acts);
    put({ ...prior, who: named(talk.cast), queue: talk.queue.length ? talk.queue : undefined, at: stamp(), ...fields,
      navigation: { ...nav, position: talk.n, unread: nav.unread || place !== open && talk.unseen !== undefined } });
    lay(talk);
  }
  const at = (key: string, section: Row["section"], signal: Signal, acts: string[]): Partial<Row> => ({ detail: { key: "views.state." + key }, section, signal, acts });
  const working = () => at("Working", "active", "live", ["send", "interrupt", "stop", "compact"]), rested = () => at("Done", "earlier", "ok", ["send", "move", "compact"]);

  function opened(id: string, brief: string, cast: Cast, fields: Partial<Row> = {},
    { folder = "/work/garden", role = "builder", own }: { folder?: string; role?: string; own?: Talk["own"] } = {}): Talk {
    const place = "session/" + id;
    const made: Talk = { id, place, brief, cast, lines: [], from: 0, queue: [], given: [], made: [], plan: [], n: 0, turn: 0, acts: 0, streams: 0, outputs: 0, painted: 0, may: new Set(), own, covered: new Set(), cuts: [] };
    talks.set(place, made);
    put(row(place, "session", { text: brief, who: named(cast), folder, groups: { repository: folder, role }, since: stamp(), at: stamp(),
      navigation: { ...fresh }, ...rested(),
      evidence: { seq: 1, resolved: cast, request: { session: id, role, lessons: [], brief, folder, place: { names: [] }, readOnly: false,
        readerDoors: [], readerMay: [], avoid: [], sources: [] } }, ...fields }));
    put(row(place + "/earlier", "earlier", { words: { key: "views.earlier", args: { number: "1" } } }), place);
    put(row(place + "/new", "new"), place);
    return made;
  }
  function line(talk: Talk, next: Row) {
    put(next, talk.place);
    if (!talk.lines.includes(next.id)) talk.lines.push(next.id);
  }
  function entry(talk: Talk, kind: string, text: string, { when = stamp(), n = ++talk.n, files, ...fields }: Partial<Row> & { when?: string; n?: number; files?: KeptFile[] } = {}) {
    const person = kind === "brief" || kind === "message", id = talk.place + "/entry/" + n;
    line(talk, row(id, "entry", { text, voice: person ? "person" : "agent", who: person ? undefined : named(talk.cast), words: { key: "views.entry." + kind }, at: when, since: when,
      evidence: { seq: n, entry: { n, kind, text: "", pinned: false, files } }, ...fields }));
    return id;
  }

  function begin(talk: Talk, step: Step, when = stamp()) {
    const id = `${talk.place}/act/${talk.turn}/${++talk.acts}`, work = talk.work ??= `${talk.place}/work/${talk.acts}`, prior = rows.get(work);
    put(row(id, "act", { words: { key: "act." + step.does }, text: step.text, did: { does: step.does, path: step.path, code: step.code, child: step.child },
      since: when, at: when, state: { key: "status.pending" } }), talk.place);
    line(talk, prior ? { ...prior, children: [...prior.children, id] } : row(work, "work", { who: named(talk.cast), since: when, at: when, children: [id] }));
    return id;
  }
  function finish(talk: Talk, id: string, step: Step, when = stamp()) {
    const said = step.patch?.split("\n") ?? [], count = (sign: string) => said.filter(text => text.startsWith(sign)).length;
    details.set(id, { class: { key: step.does === "run" ? "status.run" : step.patch ? "status.write" : "status.read" }, caught: { key: "status.seen" }, cut: false,
      input: JSON.stringify(step.code ? { command: step.code } : { path: step.path }), output: step.output,
      files: step.path ? [{ path: step.path, patch: step.patch, line: step.patch ? 6 : undefined }] : [] });
    if (step.write !== undefined && step.path) files.set(step.path, step.write);
    if (step.patch) make(talk, { kind: "output", source: id, path: step.path, at: when });
    alter(id, { ended: when, state: step.fails ? { key: "status.failed" } : undefined, did: { ...rows.get(id)!.did!, excerpt: step.fails },
      delta: step.patch ? { added: count("+"), removed: count("-") } : undefined });
  }
  function make(talk: Talk, artifact: Omit<PaneArtifact, "seq" | "turn">) {
    talk.outputs++;
    talk.made.unshift({ ...artifact, seq: ++talk.n, turn: talk.turn });
  }
  const settle = (talk: Talk, when = stamp()) => { if (talk.work) alter(talk.work, { ended: when }); talk.work = undefined; };

  // The words as they are said, then the entry that takes their place.
  async function speak(talk: Talk, text: string, wait: Wait) {
    settle(talk);
    const id = talk.stream = `${talk.place}/stream/${++talk.streams}`;
    line(talk, row(id, "stream", { voice: "agent", who: named(talk.cast), text: "", since: stamp(), at: stamp() }));
    show(talk);
    for (let end = 6; end < text.length + 6; end += 6) {
      await wait(70);
      alter(id, { text: text.slice(0, end) });
    }
    land(talk, "text");
    show(talk, { latest: text.split("\n")[0]!.replaceAll("*", "") });
  }
  function land(talk: Talk, kind: "text" | "partial") {
    const { stream: id, lines } = talk;
    if (!id) return;
    const { text = "", since } = rows.get(id)!, place = lines.indexOf(id);
    talk.stream = undefined;
    if (text) {
      const next = entry(talk, kind, text, { when: since, was: id });
      lines.pop();
      lines[place] = next;
    } else lines.splice(place, 1);
    drop(id);
  }

  async function perform(talk: Talk, steps: Step[], wait: Wait) {
    for (const step of steps) {
      const id = begin(talk, step);
      show(talk);
      await wait(step.ms ?? 900);
      finish(talk, id, step);
      show(talk);
    }
  }
  function plan(talk: Talk, at: number, ...steps: string[]) {
    talk.plan = steps.map((text, i) => ({ text, status: i < at ? "completed" : i === at ? "inProgress" : "pending" }));
    talk.outputs++;
  }

  /// Asks the person before something leaves the folder. The turn waits with it, and ending the turn ends the card.
  function ask(talk: Talk, input: string, signal: AbortSignal) {
    const card: Permission = { seq: ++serial, version: 1, gate: serial, held: serial, kind: "act.publish@1", subject: "publish", action: { key: "views.action", args: { name: "publish" } }, role: "builder",
      deliversRefusalReason: true, session: talk.id, input, doors: ["publish"], askedAt: stamp(), deadline: ago(-10), choices: [{ key: "once" }, { key: "refuse" }, { key: "always", args: { scope: "garden" } }] };
    show(talk, at("WaitingOnPerson", "needsYou", "you", ["stop"]));
    state({ asks: [...status.asks, card] });
    return new Promise<{ choice: Words; text?: string }>((go, end) => {
      const close = (outcome: Words, choice?: Words, text?: string) => {
        answers.delete("ask/" + card.seq);
        put(row("receipt/" + card.seq, "receipt", { evidence: { seq: card.seq }, receipt: { card: { ...card, choices: [] }, choice, text, outcome, state: !choice ? "ended" : choice.key === "refuse" ? "refused" : "allowed", retained: [], revocations: [], answeredAt: stamp(), decidedAt: stamp(),
          author: choice && { key: "views.entry.message" }, grant: choice?.key === "always" ? { key: "views.allowedAlways", args: choice.args } : undefined } }), talk.place);
        state({ asks: status.asks.filter(({ seq }) => seq !== card.seq) });
      };
      answers.set("ask/" + card.seq, (choice, text) => {
        close({ key: choice.key === "refuse" ? "views.declined" : "views.allowedOnce" }, choice, text);
        show(talk, working());
        go({ choice, text });
      });
      signal.addEventListener("abort", () => { if (answers.has("ask/" + card.seq)) close({ key: "views.ended" }); end(signal.reason); }, { once: true });
    });
  }

  async function publish(talk: Talk, wait: Wait, signal: AbortSignal) {
    await speak(talk, "发布之前先把要送出去的内容给你看一遍。", wait);
    const { choice, text } = await ask(talk, "garden/calendar.md → 社区花园公告栏", signal);
    if (choice.key === "refuse") return speak(talk, text ? `好，先不发布。你说的“${text}”我记下了，改好再来问你。` : "好，没有发布。日历还在文件夹里，随时可以再发。", wait);
    await perform(talk, [{ does: "run", code: "publish garden/calendar.md", text: "发布日历", output: "已贴到公告栏\n" }], wait);
    make(talk, { kind: "handBack", source: `${talk.place}/act/${talk.turn}/${talk.acts}`, text: "# 已发布\n\n花园日历贴到了社区公告栏，内容是改过日期的那一版。", at: stamp() });
    await speak(talk, "已经贴到公告栏了，用的是改过日期的那一版。", wait);
  }
  /// Part of the work goes to a helper, who keeps a conversation of its own.
  async function share(talk: Talk, wait: Wait, signal: AbortSignal) {
    const id = String(++serial), step: Step = { does: "delegate", code: "核对温室记录", text: "核对温室记录", child: id };
    const helper = helperOf(id, step.text!), act = begin(talk, step), end = () => helper.stop?.abort("stop"), latest = "温室记录和日历一致。";
    const given = row("exchange/" + id, "exchange", { text: step.text, since: stamp(), signal: "live", section: "active", detail: { key: "views.state.Working" }, exchange: { by: talk.place, to: helper.place, help: true, line: act } });
    put(given);
    put(row("exchanges", "exchanges", { children: [...rows.get("exchanges")?.children ?? [], given.id] }));
    show(talk, { sessions: [...rows.get(talk.place)!.sessions ?? [], helper.place] });
    signal.addEventListener("abort", end, { once: true });
    await go(helper);
    const over = (outcome: string, signal: Signal, fields: Partial<Row> = {}) => alter(given.id, { ended: stamp(), signal, section: "earlier", detail: { key: "views.exchange." + outcome }, ...fields });
    if (signal.aborted) { over("gone", "fail"); throw signal.reason; }
    over("returned", "ok", { latest });
    finish(talk, act, { ...step, output: latest });
    await speak(talk, "帮手核对完了：温室记录和日历一致，不用再改。", wait);
  }
  function helperOf(id: string, brief: string) {
    const helper = opened(id, brief, meadow);
    helper.queue.push({ number: ++helper.n, text: brief, state: { key: "status.queued" }, author: { key: "views.entry.message" }, acts: [] });
    return helper;
  }

  // Words nobody wrote an answer for. What comes back says that no model ran, and holds only what was handed over.
  async function compose(talk: Talk, said: string, wait: Wait) {
    const files = talk.given.at(-1)?.files ?? [], names = files.map(({ name }) => name).join("、");
    const read = files.map(({ name, text }): Step => ({ does: "read", path: name, output: text }));
    if (talk.own === "role") {
      const wish = said.split("\n", 1)[0]!;
      return speak(talk, JSON.stringify({ name: "editor", description: "预览示例，未调用模型", instructions: wish }), wait);
    }
    if (talk.own === "reads") {
      await perform(talk, read, wait);
      return speak(talk, "对照要求看过了，写到的都有依据，可以交回。这是预览里的示例核对，没有模型在运行。", wait);
    }
    const steps = [...names ? ["读一遍材料"] : [], "写出第一版", "对照要求检查"], title = titleOf(said, files);
    plan(talk, 0, ...steps);
    show(talk);
    await perform(talk, read, wait);
    if (names) plan(talk, 1, ...steps);
    await speak(talk, names ? `读完了 ${names}，现在写第一版。` : "要求清楚了，现在写第一版。", wait);
    const text = `# ${title}\n\n## 你要的\n\n${said.trim() || "按材料整理一份。"}\n\n${names ? `## 用到的材料\n\n${files.map(({ name }) => "- " + name).join("\n")}\n\n` : ""}这是预览里的示例结果，没有模型在运行。\n`;
    await perform(talk, [{ does: "write", path: "第一版.md", write: text, output: "已写入" }], wait);
    make(talk, { kind: "handBack", source: `${talk.place}/act/${talk.turn}/${talk.acts}`, text, at: stamp() });
    plan(talk, steps.length, ...steps);
    await speak(talk, "第一版写好了，可以在旁边打开看。要改哪里直接说。", wait);
  }
  async function respond(talk: Talk, said: string, wait: Wait, signal: AbortSignal) {
    if (talk.own) return compose(talk, said, wait);
    if (/发布|publish/i.test(said)) return publish(talk, wait, signal);
    if (/帮手|helper/i.test(said)) return share(talk, wait, signal);
    if (/温室/.test(said)) {
      await perform(talk, [{ does: "read", path: "garden/frost.csv", output: frost }, { does: "search", text: "温室", output: "garden/calendar.md:10 浇水以温室记录为准。" }], wait);
      return speak(talk, "温室的记录和日历一致，浇水照旧。", wait);
    }
    plan(talk, 0, "核对霜冻记录", "改日历", "再核对一次");
    entry(talk, "thought", "先看霜冻记录，再决定要不要改日历。");
    talk.lines.pop();
    const thought = `${talk.place}/entry/${talk.n}`, id = talk.work = `${talk.place}/work/t${talk.n}`;
    line(talk, row(id, "work", { who: named(talk.cast), since: stamp(), at: stamp(), children: [thought] }));
    await perform(talk, reading, wait);
    plan(talk, 1, "核对霜冻记录", "改日历", "再核对一次");
    await speak(talk, "三月底还有一次霜冻，北侧和南侧都得往后挪。我来改日历。", wait);
    await perform(talk, changing.slice(0, 1), wait);
    plan(talk, 2, "核对霜冻记录", "改日历", "再核对一次");
    await perform(talk, changing.slice(1), wait);
    plan(talk, 3, "核对霜冻记录", "改日历", "再核对一次");
    await speak(talk, result, wait);
  }

  // The preview's model counts one character as one token. Use all its lines, even the ones outside the visible page.
  function entriesIn(lines: readonly string[] = [], recap?: string) {
    const entries: ContextEntry[] = [];
    function add(source: string, part: ContextEntry["part"], text: string) {
      entries.push({ n: entries.length + 1, source, part, text, size: [...text].length, sizeSource: "provider", words: { key: "views.entry." + source } });
    }
    if (recap) add("summary", "work", recap);
    for (const id of lines) {
      const line = rows.get(id)!, kind = line.evidence.entry?.kind;
      if (kind && line.text) add(kind, kind === "brief" ? "request" : line.voice === "person" ? "person" : "work", line.text);
      if (line.kind === "work") for (const child of line.children) {
        const detail = details.get(child);
        if (detail) add("result", "work", [detail.input, detail.output].filter(Boolean).join("\n"));
      }
    }
    return entries;
  }
  /// What the maker counts, which is more than the conversation's own words.
  function told(talk: Talk, entries: ContextEntry[]) {
    const fill = weight(entries), results = weight(entries.filter(({ source }) => source === "result"));
    if (talk.uncounted) return {};
    if (talk.cast.provider === meadow.provider) return { tokens: fill + untold };
    const categories = [...along, { name: "Messages", tokens: fill - results, deferred: false }, { name: "Tool results", tokens: results, deferred: false }];
    return { tokens: countOf({ categories }), categories };
  }
  function contextOf(talk?: Talk): ContextReply & { window: number } {
    const entries = entriesIn(talk?.lines.filter(id => !talk?.covered.has(id)), talk?.recap), fill = weight(entries);
    // Both preview agents offer Spring, with different capacities. Handing over changes the denominator.
    const window = talk?.cast.provider === meadow.provider ? 16_384 : 8_192;
    const { tokens: measured, categories } = talk ? told(talk, entries) : {};
    return { entries, fill, measured, categories, window, limit: window - 1024, waiting: [], runs: [], cuts: talk?.cuts ?? [] };
  }
  function readingOf(talk: Talk) {
    const { measured, categories, window } = contextOf(talk);
    return { session: talk.id, run: 1, live: { tokens: measured, categories, window, model: talk.cast.model ?? talk.cast.provider! } };
  }

  const turnRow = (talk: Talk, fields: Partial<Row>) => row(`${talk.place}/turn/${talk.turn}`, "turn", { who: named(talk.cast), words: { key: "views.turn", args: { number: String(talk.turn) } }, ...fields });
  const closed = (talk: Talk, state: Words, since: string, when = stamp()) => turnRow(talk, { state, since, at: when, ended: when, detail: { key: "views.ran", args: { model: talk.cast.model!, effort: talk.cast.effort! } },
    evidence: { seq: ++talk.n, turn: { session: talk.id, run: 1, turn: talk.turn, input: 1 }, requested: talk.cast, ran: { ...talk.cast, provider: talk.cast.provider! },
      fill: readingOf(talk), usage: { input: 2130, output: 870 } } });

  const waits = (signal: AbortSignal): Wait => ms => new Promise((next, end) => {
    if (signal.aborted) return end(signal.reason);
    const timer = setTimeout(next, ms * pace);
    signal.addEventListener("abort", () => { clearTimeout(timer); end(signal.reason); }, { once: true });
  });

  /// What a summary could take the place of: the work and the words of the agent before its last answer. What the person said stands as it was said.
  function older(talk: Talk) {
    const did = talk.lines.filter(id => rows.get(id)!.kind === "work" || rows.get(id)!.evidence.entry && rows.get(id)!.voice === "agent"), kept = did.findLast(id => rows.get(id)!.kind !== "work");
    const lines = did.filter(id => id !== kept && !talk.covered.has(id));
    const said = lines.flatMap(id => rows.get(id)!.kind === "work" ? [] : rows.get(id)!.text!.split("\n")[0]!.slice(0, 40));
    const recap = ["预览里的示例摘要，没有模型在运行。", ...[...talk.recap?.split("\n").slice(1) ?? [], ...said].slice(-3)].join("\n");
    return { lines, recap, saves: lines.length > 0 && weight(entriesIn(lines, talk.recap)) - weight(entriesIn([], recap)) > 64 };
  }
  /// Tells where compacting stands, on its own line and on the conversation.
  function stage(talk: Talk, id: string, name: CompactionStage, more: Partial<CompactionView> = {}, fields: Partial<Row> = {}, children = rows.get(id)?.children ?? []) {
    const compaction: CompactionView = { stage: name, state: { key: "views.compact." + name }, ...more }, over = !["turn", "running"].includes(name);
    line(talk, row(id, "compaction", { since: rows.get(id)?.since ?? stamp(), at: stamp(), ended: over ? stamp() : undefined, compaction, children }));
    if (over) talk.room = undefined;
    show(talk, { compaction, ...fields });
  }
  /// The person asks for room. A turn at work ends first. At rest it begins at once, or is refused where nothing could be shorter.
  function makeRoom(talk: Talk): PressReply {
    if (!talk.stop && !older(talk).saves) return refuse("views.compact.nothing");
    const id = talk.room = `${talk.place}/compaction/${++talk.n}`;
    if (talk.stop) stage(talk, id, "turn", {}, { acts: [...talk.may].filter(act => act !== "compact") });
    else void go(talk);
    return { ...ok, outcome: { key: "views.done.compact" } };
  }
  /// Puts a summary in the place of what the agent did before. Every line stays where the person reads it, and what it was at rest with stays too.
  async function tidy(talk: Talk, id: string) {
    const { signal } = talk.stop = new AbortController(), { detail, section, signal: mark, acts } = rows.get(talk.place)!, { lines, recap, saves } = older(talk), before = contextOf(talk).fill;
    const over = (name: CompactionStage, failed?: string, children?: string[]) => {
      talk.stop = undefined;
      const { fill: after, window } = contextOf(talk);
      stage(talk, id, name, { before, after, window, failed }, { detail, section, signal: mark, acts }, children);
    };
    // One that had to wait stands where it was done, after the turn it waited for.
    talk.lines = talk.lines.filter(line => line !== id);
    if (!saves) return over("nothing");
    stage(talk, id, "running", {}, { detail: { key: "views.compact.running" }, section: "active", signal: "live", acts: ["send", "stop"] });
    try { await waits(signal)(2600); } catch { talk.stop = undefined; return; }
    const cut = { turn: talk.turn, step: { key: "context.cut.summary" }, entries: entriesIn(lines).length };
    if (talk.falters) {
      talk.falters = false;
      const failed = "预览里故意让第一次没写成摘要，再按一次就会成功。";
      talk.cuts = [...talk.cuts, { ...cut, entries: 0, failed }];
      return over("failed", failed);
    }
    for (const line of lines) talk.covered.add(line);
    talk.recap = recap;
    talk.cuts = [...talk.cuts, cut];
    talk.uncounted = true;
    const told = id + "/summary", next = id + "/run", { cast } = talk;
    put(row(told, "entry", { text: recap, words: { key: "views.entry.summary" }, evidence: { seq: ++talk.n, entry: { n: talk.n, kind: "summary", text: "", pinned: false } } }), talk.place);
    // The agent goes on in a window nobody has counted, so the reading of the one before no longer stands.
    const { fill, limit } = contextOf(talk);
    put(row(next, "run", { evidence: { seq: talk.n, run: 2, opening: { session: talk.id, run: 2, cast, provider: cast.provider!, how: "cold", seeding: "native", fill, limit,
      pinned: false, seeded: true, sent: [], window: [] } } }), talk.place);
    over("done", undefined, [told, next]);
  }
  /// The person stopped it. What waited was never read, and what was asked of its context is let go.
  function halt(talk: Talk) {
    for (const left of talk.queue.splice(0)) entry(talk, "message", left.text, { n: left.number, state: { key: "status.notDelivered" } });
    const stopped = at("Stopped", "earlier", "rest", ["resume"]);
    if (talk.room) stage(talk, talk.room, "stopped", {}, stopped); else show(talk, stopped);
  }

  /// Takes up what waits, one message to a turn, until nothing does. Room the person asked for is made between two turns.
  async function go(talk: Talk): Promise<void> {
    if (talk.stop) return;
    while (talk.room || talk.queue.length) {
      if (talk.room) {
        await tidy(talk, talk.room);
        if (talk.room) return halt(talk);
        continue;
      }
      const item = talk.queue.shift()!, { signal } = talk.stop = new AbortController(), since = stamp(), wait = waits(signal);
      entry(talk, talk.lines.length ? "message" : "brief", item.text, { n: item.number, files: item.files, state: talk.lines.length ? { key: "status.taken" } : undefined });
      talk.turn++;
      put(turnRow(talk, { since, at: since, state: { key: "status.running" } }), talk.place);
      talk.running = `${talk.place}/turn/${talk.turn}`;
      show(talk, { ...working(), question: undefined });
      let state: Words = ended;
      try {
        await wait(500);
        await respond(talk, item.text, wait, signal);
      } catch (reason) {
        if (!signal.aborted) throw reason;
        state = { key: "status.interrupted" };
        for (const act of talk.work ? rows.get(talk.work)!.children : []) if (rows.get(act)?.did && !rows.get(act)!.ended) alter(act, { ended: stamp(), state: { key: "status.cutoff" } });
        land(talk, "partial");
      }
      settle(talk);
      talk.running = talk.stop = undefined;
      talk.uncounted = false;
      line(talk, closed(talk, state, since));
      if (signal.reason === "stop") return halt(talk);
      const compaction = talk.room ? rows.get(talk.place)!.compaction : undefined;
      show(talk, talk.own === "role" && !signal.aborted
        ? { ...at("WaitingOnPerson", "needsYou", "you", ["send", "stop", "move", "compact"]), question: rows.get(talk.place)!.latest, compaction }
        : { ...rested(), compaction });
    }
  }

  /// Another agent takes the conversation over, and goes on from where it stood: the one the person picked, or the next of the two there are.
  async function handOver(talk: Talk, picked?: Cast) {
    const from = talk.cast, to = picked?.provider ? { provider: picked.provider, model: picked.model, effort: picked.effort } : from.provider === "Orchard" ? meadow : orchard, id = `${talk.place}/move/${++talk.n}`, when = stamp();
    const told = (key: string, ended?: string) => row(id, "limit", { words: { key: "views.limit.handover" }, detail: { key, args: { from: named(from), to: named(to) } }, since: when, at: when, ended,
      evidence: { seq: talk.n, move: { session: talk.id, from, to, why: "agent", pinned: false, except: [], byPerson: true } } });
    line(talk, told("views.move.opening"));
    show(talk, at("Starting", "active", "live", ["stop"]));
    await new Promise(next => setTimeout(next, 1200 * pace));
    talk.cast = to;
    // It tells how much its window holds at once, and what is in there when its first turn is over.
    talk.uncounted = true;
    line(talk, told("views.move.ran", stamp()));
    const reply = entry(talk, "text", "我接着做。前面的核对和改动都看过了，日历是最新的一版。");
    alter(reply, { evidence: { ...rows.get(reply)!.evidence, fill: readingOf(talk) } });
    show(talk, { ...rested(), evidence: { ...rows.get(talk.place)!.evidence, resolved: to } });
  }

  function queue(talk: Talk, { text = "", materials = [] }: Said) {
    const number = ++talk.n, sent = materials.flatMap(({ file }) => file ?? []);
    if (materials.length) talk.given.push({ row: `${talk.place}/entry/${number}`, at: stamp(), files: materials });
    talk.queue.push({ number, text, state: { key: "status.queued" }, author: { key: "views.entry.message" }, acts: talk.queue.length ? ["advance", "revise", "unsay"] : ["revise", "unsay"],
      files: sent.length ? sent : undefined });
    return number;
  }
  function send(talk: Talk, said: Said) {
    if (!said.text?.trim() && !said.materials?.length) return refuse("views.invalid");
    const sequence = queue(talk, said);
    if (talk.stop) show(talk);
    else void go(talk);
    return { ...ok, outcome: { key: "views.done.send" }, sequence };
  }

  /// One agent, in the folder the person chose or in an empty one of its own. The role says which one. What is missing is refused in the words the real host has for it.
  function appoint({ role, folder, repository, text, materials }: Said, own: Talk["own"] = "makes"): PressReply {
    if (!role?.trim()) return refuse("views.needRole");
    if (!folder?.trim() && repository) return refuse("views.needFolder");
    if (!text?.trim() && !materials?.length) return refuse("views.needText");
    const cast = book.read({}).casts.find(each => each.role === role)?.cast;
    if (!cast?.provider) return refuse("views.needProvider");
    const id = String(++serial), talk = opened(id, titleOf(text, materials), { ...cast, effort: cast.effort ?? "medium" }, { groups: { repository: repository || folder || undefined, role } }, { folder: folder || "/daoris/conversations/" + id, role, own });
    list(talk.place);
    send(talk, { text, materials });
    return { ...ok, session: id, outcome: { key: "views.started" } };
  }

  function tell(request: Request, key: string, who: Words, signal: Signal, text?: string, more?: Parameters<typeof stepRow>[7]) {
    const next = stepRow(request.place, ++request.n, key, who, signal, stamp(), { text }, more);
    put(next, request.place);
    request.lines.push(next.id);
    put(row("place/" + request.place, "page", { children: [...request.lines] }), request.place);
  }
  function stand({ place, n }: Request, key: string, who: string | undefined, section: Row["section"], signal: Signal, fields: Partial<Row>, given: Partial<BoardTask>) {
    const { navigation: nav, task } = rows.get(place)!;
    alter(place, { detail: { key: "views.now." + key, args: who ? { who } : undefined }, section, signal, at: stamp(), ...fields,
      navigation: { ...nav!, position: n, unread: nav!.unread || place !== open }, task: { ...task!, ...given, revision: task!.revision + 1 } });
  }
  /// The team takes a request: one agent makes it, another of a different maker reads what came back, and the result stays with the request.
  function give({ brief = "", title, repository, folder, materials = [] }: Said): PressReply {
    if (!brief.trim() && !materials.length) return refuse("views.needText");
    const id = String(++serial), name = title || titleOf(brief, materials), request: Request = { place: "task/" + id, title: name, lines: [], n: 0 };
    const given = materials.map((file): BoardMaterial => ({ ...file, revision: 1 }));
    requests.set(request.place, request);
    put(taskRow(id, name, stamp(), { detail: { key: "views.now.starting" }, section: "active", signal: "live", sessions: [], navigation: { ...fresh }, groups: { repository: repository || folder, role: "builder" } },
      { brief, materials: given, role: "builder", repository: repository ?? "", folder: folder ?? "" }));
    tell(request, "asked", person, "person", brief || undefined, { materials: given });
    list(request.place);
    void work(request, { text: brief, materials });
    return { ...ok, taskId: id, outcome: { key: "tasks.done.open" } };
  }
  async function work(request: Request, said: Said) {
    const { place, title } = request, who = ({ cast }: Talk): Words => ({ key: "views.who", args: { name: named(cast) } });
    const maker = request.maker = opened(String(++serial), title, orchard, { within: place }, { own: "makes" });
    tell(request, "started", who(maker), "live", undefined, { target: maker.place });
    stand(request, "working", named(maker.cast), "active", "live", { sessions: [maker.place], acts: ["redirect", "stop"] },
      { holder: maker.place, talk: { row: place, verb: "redirect" }, steering: ["redirect", "stop"].map(action => ({ action, single: true, count: 1 })) });
    queue(maker, said);
    await go(maker);
    const text = maker.made.find(({ kind }) => kind === "handBack")?.text, idle = { holder: undefined, talk: undefined, steering: [] };
    if (gone) return;
    if (!text || rows.get(maker.place)!.detail?.key === "views.state.Stopped") return stand(request, "stopped", undefined, "earlier", "rest", { acts: [] }, idle);
    tell(request, "result", who(maker), "live", text, { target: maker.place, draft: 1 });
    const reader = opened(String(++serial), title, meadow, { within: place }, { role: "reviewer", own: "reads" });
    if (said.materials?.length) request.file = { name: "materials.csv", text: ["name,bytes",
      ...said.materials.map(file => `"${file.name.replaceAll('"', '""')}",${file.file?.bytes ?? new TextEncoder().encode(file.text).length}`)].join("\r\n") };
    const back = { text, writer: maker.id, changes: 0, number: 1,
      files: request.file && [{ name: request.file.name, bytes: new TextEncoder().encode(request.file.text).length }] };
    stand(request, "reading", named(reader.cast), "active", "live", { sessions: [maker.place, reader.place], acts: [] }, { ...idle, result: { ...back, reading: true } });
    queue(reader, { text: "对照要求核对交回的结果。", materials: said.materials });
    await go(reader);
    if (gone) return;
    const findings = rows.get(reader.place)!.latest, ended = rows.get(reader.place)!.detail?.key, passed = ended === "views.state.Done";
    tell(request, passed ? "pass" : "unread", who(reader), passed ? "ok" : ended === "views.state.Stopped" ? "rest" : "fail", passed ? findings : undefined, { target: reader.place });
    stand(request, passed ? "done" : "unread", undefined, "earlier", passed ? "ok" : "fail", { latest: findings },
      { result: { ...back, reading: false, ...passed && { verdict: { key: "views.review.pass" }, findings } } });
  }
  /// What the person says about a request while somebody is at work on it. A change goes to that agent as its next message.
  function steer(request: Request, verb: string, said: Said) {
    const { maker } = request;
    if (!maker?.stop || !["redirect", "stop"].includes(verb)) return refuse("views.invalid");
    if (verb === "redirect") {
      if (!said.text?.trim() && !said.materials?.length) return refuse("views.needText");
      queue(maker, said);
      show(maker);
      tell(request, verb, person, "person", said.text, { materials: said.materials?.map(file => ({ ...file, revision: 2 })) });
    } else {
      tell(request, verb, person, "person");
      maker.stop.abort("stop");
    }
    return { ...ok, outcome: { key: "tasks.done." + verb } };
  }

  function branch(talk: Talk, { at: entryNumber, instead, text = "", provider, model, materials }: Said) {
    const point = `${talk.place}/entry/${entryNumber}`, end = talk.lines.indexOf(point);
    if (end < 0) return refuse("views.invalid");
    const id = String(++serial), next = opened(id, text, provider ? { provider, model, effort: "medium" } : talk.cast, { from: { place: talk.place, line: point, instead: !!instead } }, { own: talk.own });
    for (const old of talk.lines.slice(0, instead ? end : end + 1)) {
      const said = rows.get(old)!;
      if (said.evidence.entry) entry(next, said.evidence.entry.kind, said.text!, { when: said.since, who: said.who, source: old });
    }
    line(next, row(next.place + "/branch", "branch", { since: stamp(), at: stamp() }));
    alter(talk.place, { branches: [...rows.get(talk.place)!.branches ?? [], { place: next.place, line: point, instead: !!instead }] });
    list(next.place);
    send(next, { text, materials });
    return { ...ok, session: id };
  }
  const list = (place: string) => put(row("sessions", "list", { groupBy: rows.get("sessions")?.groupBy ?? "repository", children: [place, ...rows.get("sessions")?.children ?? []] }));

  function inspect(talk: Talk, { mode, path = "" }: Said): PressReply {
    const index = { artifacts: [], steps: [], tasks: [], stamp: mode + "/" + talk.outputs };
    if (mode === "index") return { ...ok, index: { ...index, artifacts: talk.made } };
    if (mode === "plan") return { ...ok, index: { ...index, steps: talk.plan } };
    if (mode === "materials") return { ...ok, index: { ...index, materials: talk.given.flatMap(({ row, at, files }) => files.map(file => ({ ...file, at, revision: 1, source: row }))) } };
    if (mode === "act") return details.has(path) ? { ...ok, act: details.get(path)! } : refuse("inspect.missing");
    if (mode === "artifact") return { ...ok, page: { text: talk.made.find(({ seq }) => String(seq) === path)?.text } };
    const given = [...handed.values()].find(({ file }) => keptAt(file) === path);
    return given ? original(given, mode) : filePage(files.get(path), mode);
  }
  /// A file as it was handed over. It is drawn where it is a picture and can be saved whatever it is.
  function original({ file: { type, bytes }, data }: { file: KeptFile; data: string }, mode?: string): PressReply {
    if (mode === "save") return { ...ok, page: { data: "data:application/octet-stream;base64," + data, bytes } };
    return type ? { ...ok, page: { image: `data:${type};base64,${data}`, bytes } } : refuse("inspect.binary");
  }
  /// Takes one part of a file. Each part before the last is a whole number of base64 groups, so they join as they are.
  function keep({ upload = "", name = "", offset = 0, total = 0, data = "" }: Said): PressReply {
    const all = (offset ? arriving.get(upload) ?? "" : "") + data;
    if (offset + atob(data).length < total) { arriving.set(upload, all); return ok; }
    arriving.delete(upload);
    const kind = imageType(name), path = `attachments/${handed.size + 1}/${name}`;
    const file: KeptFile = { name, path, bytes: total, type: kind && /^image\/(png|jpeg|gif|webp)$/.test(kind) ? kind : undefined };
    handed.set(path, { file, data: all });
    return { ...ok, kept: file };
  }
  function filePage(text?: string, mode?: string): PressReply {
    if (text === undefined) return refuse("inspect.missing");
    return { ...ok, readAt: stamp(), page: mode === "save" ? { data: "data:text/plain;base64," + btoa(String.fromCharCode(...new TextEncoder().encode(text))) } : { text, modified: stamp(), bytes: text.length } };
  }
  function find(text: string): PressReply {
    const query = text.toLowerCase();
    const places = [...talks.values()].flatMap(({ place, lines }) => {
      const found = lines.flatMap(id => {
        const { text: said = "", words, since, evidence } = rows.get(id)!, from = evidence.entry ? said.toLowerCase().indexOf(query) : -1, to = from + query.length;
        return from < 0 ? [] : [{ row: id, words, at: since, inside: false, before: said.slice(Math.max(0, from - 20), from), match: said.slice(from, to), after: said.slice(to, to + 40) }];
      });
      return found.length ? [{ place, total: found.length, lines: found.slice(0, 3) }] : [];
    });
    return { ...ok, recalled: { places, left: 0 } };
  }

  function press({ row: id, verb, version, payload }: PressRequest): PressReply {
    const said = (payload ?? {}) as Said, talk = talks.get(id);
    if (verb === "find") return find(said.text ?? "");
    if (verb === "keep") return keep(said);
    if (verb === "image") return handed.get(said.path!)?.file.type ? original(handed.get(said.path!)!) : refuse("inspect.missing");
    if (verb === "folder") return said.path?.endsWith("/missing") ? refuse("views.badFolder") : { ...ok, folder: said.path ?? "/work/reading-club" };
    if (id === "settings" && verb === "read") {
      // How the window looks is the preview's to say, so a reading of the settings leaves it as it is.
      const view = book.read(payload ?? {}), theme = globalThis.document?.documentElement.dataset.theme ?? view.general.theme;
      return { ...ok, settings: { ...view, general: { ...view.general, language: lang, theme } } };
    }
    if (id === "settings" && verb === "write") return book.write(payload ?? {});
    if (id === "settings" && verb === "start") return appoint(said, "role");
    if (id === "plugins" || id === "extensions") {
      const reply = added.press(id, verb, (payload ?? {}) as object);
      if (verb !== "look") showExtensions();
      return reply;
    }
    if (id === "accounts") return ok;
    if (id === "sessions" && verb === "groupBy") {
      alter(id, { groupBy: said.text });
      return ok;
    }
    if (id === "home" && verb === "open") return give(said);
    if (id === "home" && verb === "start") return appoint(said);
    if (verb === "answer") {
      const settle = answers.get(id), choice = status.asks.find(({ seq }) => "ask/" + seq === id)?.choices.find(({ key }) => key === said.answer);
      if (!settle || !choice) return refuse("views.invalid");
      settle(choice, said.text);
      return ok;
    }
    if (verb === "select") return ok;
    const request = requests.get(id), row = rows.get(id);
    if (sessionEdits.includes(verb) && row?.navigation) {
      const navigation = navigated(row.navigation, verb, version, said.text);
      alter(id, { navigation, text: navigation.name ?? talk?.brief ?? request?.title });
      return ok;
    }
    if (request && verb === "inspect") return filePage(request.file?.name === said.path ? request.file?.text : undefined, said.mode);
    if (request) return steer(request, verb, said);
    if (!talk) return refuse("views.invalid");
    const item = talk.queue.find(({ number }) => number === said.entry);
    if (verb === "inspect") return inspect(talk, said);
    if (verb === "branch") return branch(talk, said);
    if (["advance", "revise", "unsay"].includes(verb)) {
      if (!item) return refuse("views.invalid");
      const rest = talk.queue.filter(other => other !== item);
      talk.queue = verb === "advance" ? [item, ...rest] : verb === "unsay" ? rest : talk.queue.map(other => other === item ? { ...item, text: said.text ?? "" } : other);
      if (verb === "unsay") entry(talk, "message", item.text, { n: item.number, state: { key: "status.unsaid" } });
      show(talk);
      return { ...ok, outcome: { key: "views.done." + verb } };
    }
    if (!talk.may.has(verb)) return refuse("views.invalid");
    if (verb === "send") return send(talk, said);
    if (verb === "compact") return makeRoom(talk);
    if (verb === "interrupt" || verb === "stop") talk.stop?.abort(verb);
    if (verb === "stop" && !talk.stop) show(talk, at("Stopped", "earlier", "rest", ["resume"]));
    if (verb === "resume") show(talk, rested());
    if (verb === "move") void handOver(talk, payload as Cast | undefined);
    return { ...ok, outcome: { key: "views.done." + verb } };
  }

  function picture(request: OpenRequest): OpenReply {
    if (!status.ready) return { status, refusal: { words: { key: "views.replaying" } } };
    const place = request.place === "workspace" ? open : request.place, talk = talks.get(place);
    if (!talk && !requests.has(place) && !["home", "settings"].includes(place)) return { status, refusal: { words: { key: "views.invalid" } } };
    if (talk && (place !== open || talk.mark === undefined)) {
      talk.mark = talk.unseen;
      talk.unseen = undefined;
    }
    open = place;
    if (talk) {
      const tail = talk.lines.length - (request.tail ?? 50), anchor = request.anchor ? talk.lines.indexOf(request.anchor) : tail;
      talk.from = Math.max(0, Math.min(tail, anchor < 0 ? tail : anchor));
      lay(talk);
    }
    changed.clear();
    removed.clear();
    return { status, snapshot: { place, seq: ++seq, rows: [...rows.values()].filter(({ id }) => here(id)) } };
  }

  // The record as the person finds it: work that came back, a question that waits, a longer one that changed hands, and one still under way.
  function past(talk: Talk, minutes: number, steps: Step[], text: string) {
    talk.turn++;
    for (const step of steps) finish(talk, begin(talk, step, ago(minutes)), step, ago(minutes - .2));
    settle(talk, ago(minutes - .5));
    entry(talk, "text", text, { when: ago(minutes - .6) });
    line(talk, closed(talk, ended, ago(minutes), ago(minutes - .6)));
  }
  const notes = opened("30", "整理去年的花园笔记", orchard, { latest: "十二个月都整理完了。" });
  entry(notes, "brief", notes.brief, { when: ago(2900) });
  for (let month = 1; month <= 12; month++) {
    if (month > 1) entry(notes, "message", `接着整理 ${month} 月。`, { when: ago(2900 - month * 10) });
    past(notes, 2899 - month * 10, [{ does: "read", path: "garden/frost.csv", output: frost }], month === 12 ? "十二个月都整理完了。" : `${month} 月的笔记整理好了，没有要改的日期。`);
  }
  notes.falters = true;
  const main = opened("31", "春季种植日期", orchard, { latest: "两处日期要往后挪一周，已经改好了。" });
  entry(main, "brief", "对照霜冻记录，把春季的种植日期核一遍，不对的直接改。", { when: ago(42) });
  past(main, 41, [...reading, ...changing], result);
  const asking = opened("32", "温室要不要算进来", orchard);
  entry(asking, "brief", "把花园的浇水安排排一张表。", { when: ago(20) });
  past(asking, 19, reading.slice(0, 1), "温室要不要一起排进来？它的用水是单独记的。");
  const busy = opened("33", "核对温室记录", meadow);
  busy.queue.push({ number: ++busy.n, text: "把温室的记录和日历核对一遍。", state: { key: "status.queued" }, author: { key: "views.entry.message" }, acts: [] });
  put(row("accounts", "accounts", { providers: providers("home") }));
  put(row("settings", "settings", { acts: ["read", "write", "start"] }));
  function showExtensions() { for (const entry of added.rows(row)) put(entry, "settings"); }
  showExtensions();
  put(row("repository/garden", "repository", { repository: { name: "garden", folder: "/work/garden", line: "main" } }));
  put(row("place/home", "page", { words: { key: "views.home" } }), "home");
  for (const { place } of [notes, main, busy, asking]) list(place);
  for (const each of [notes, main]) show(each, { ...rested(), at: rows.get(each.lines.at(-1)!)!.at });
  show(asking, { ...at("WaitingOnPerson", "needsYou", "you", ["send", "stop", "move", "compact"]), question: "温室要不要一起排进来？它的用水是单独记的。", latest: undefined });
  for (const each of talks.values()) each.unseen = undefined;
  for (const { place } of talks.values()) alter(place, { navigation: { ...rows.get(place)!.navigation!, unread: false } });
  const start = setTimeout(() => void go(busy), 2500 * pace);

  const bridge = configureBridge({ fallback: async ({ type, payload }: IpcRequest) => {
    if (type === "OPEN") return picture(payload as OpenRequest);
    if (type === "CONTEXT") return contextOf(talks.get("session/" + (payload as ContextRequest).session));
    if (type !== "PRESS") return {};
    const request = payload as PressRequest;
    // The reply takes a moment, as it does over the bridge. One press is done once, however often it is asked about.
    await new Promise(next => setTimeout(next, 120 * pace));
    // While it is away nobody answers. The press is unconfirmed, and asking again after it is back does it once.
    if (!status.ready) throw new Error("The host is starting again.");
    if (request.rejoin && !done.has(request.operationId)) return { ...ok, unsent: true };
    const reply = done.get(request.operationId) ?? press(request);
    done.set(request.operationId, reply);
    return reply;
  } });
  return {
    /// Goes away and comes back as a host that starts again does: the record is whole, on a stream of its own.
    restart() {
      state({ ready: false });
      setTimeout(() => { seq = 1; state({ stream: status.stream + 1, ready: true }); }, 1800 * pace);
    },
    dispose() {
      gone = true;
      clearTimeout(start);
      for (const { stop } of talks.values()) stop?.abort("stop");
      bridge.dispose();
    },
  };
}
