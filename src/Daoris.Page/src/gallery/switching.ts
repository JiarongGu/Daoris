// One conversation whose model, effort and account the person changes where it stands (notes 195 and 202): at rest, with a choice that waits for the turn, with one
// that was refused, with a program that names no model, with accounts nobody has read yet, and after its effort was changed twice, at two different costs. Every name is made for the sample and no agent runs.
import type { Cast, OpenReply, PressReply, PressRequest, Row } from "../gen/views.ts";
import { agentName } from "../core/branches.ts";
import { openChoosing } from "../core/choosing.ts";
import { tuned } from "../core/running.ts";
import { Store } from "../core/store.ts";
import { switched } from "./frames.ts";
import { manyProviders } from "./models.ts";
import { row } from "./row.ts";

const at = (clock: string) => `2026-12-01T${clock}:00Z`, ok: PressReply = { retryable: false };
const program = "Heath", orchard: Cast = { provider: "Orchard", model: "Summer 5.1", effort: "medium", account: "day" }, meadow: Cast = { provider: "Meadow", model: "Autumn 5.1", effort: "high", account: "day" };
const site = { ignoreCase: false, variables: [], reported: [], sharedResets: [], byCode: false, sites: [] };

/// Nobody has asked these what they run. Both have to be asked before a list can stand.
const unread = (busy = false): Row["providers"] => ["Orchard", "Meadow"].map(provider => ({ provider, ...site, accounts: [{ name: "day", enabled: true, phase: "unchecked", ready: false, busy, canConnect: true, local: true, usage: [] }] }));

type Sample = { store: Store; /** Every press the page made, in order. */ sent: PressRequest[]; /** Ends the turn under way. */ finish: () => void; /** The accounts have said what they run. */ listed: () => void };
/// The sample on the page now, for the checks that move it on.
export let sample: Sample;

/// `pace` is how long the next model takes to be there. Without a wait it is there at once, for a test.
export async function openSwitch(id: string, schedule: (paint: () => void) => void = requestAnimationFrame, pace = 700): Promise<Sample> {
  const alone = id === "switch-program", sent: PressRequest[] = [];
  let cast: Cast = alone ? { provider: program } : orchard, pinned = false, running = id === "switch-waiting" || id === "switch-tuning", n = 4, seq = 1, version = 1, reading = false;
  const said = (n: number, clock: string, voice: "person" | "agent", text: string, more: Partial<Row["evidence"]> = {}) => row(`${switched}/entry/${n}`, "entry", { words: { key: voice === "person" ? "views.entry.message" : "views.entry.text" }, voice,
    who: voice === "agent" ? agentName(cast) : undefined, text, since: at(clock), at: at(clock), evidence: { seq: n, entry: { n, kind: voice === "person" ? "message" : "text", text }, ...more } as Row["evidence"] });
  const opened = () => ({ opening: { run: 1, cast, pinned, provider: cast.provider } }) as unknown as Partial<Row["evidence"]>;
  const full = (tokens: number) => alone ? {} : { fill: { run: 1, session: "75", live: { model: cast.model, tokens, window: 200_000 } } } as unknown as Partial<Row["evidence"]>;
  const beneath: Row[] = [], lines = [said(1, "11:40", "person", "把开放日的通知改短，留给门口那块牌子用。"), said(2, "11:42", "agent", "改好了，只有三句：\n\n1. 14 日上午九点开门。\n2. 带孩子的家庭走东门。\n3. 下雨改到温室里。", { ...opened(), ...full(84_000) }),
    ...running ? [said(3, "11:50", "person", "再对一遍日期，和日历、来信都要一致。"), said(4, "11:51", "agent", "日历写的是 14 日，正在翻来信。")] : []];
  // What was changed here before: another model that was given the conversation, an effort its program took in place, and one it had to be opened again for. The last
  // reply ran at another effort than the one that was chosen, by its maker's own word.
  if (id === "switch-tuned") {
    const early: Cast = { ...meadow }, low: Cast = { ...orchard, effort: "low" }, deep: Cast = { ...orchard, effort: "high" };
    const turn = (n: number, from: string, to: string, run: number, requested: Cast, ran: Cast, opening?: object) => row(`${switched}/turn/${n}`, "turn", { words: { key: "views.turn", args: { number: String(n) } }, since: at(from), at: at(to), ended: at(to), state: { key: "status.yielded" },
      children: opening ? [`${switched}/run/${run}`] : [], evidence: { seq: n * 10, turn: { run, turn: n, input: 1, session: "75" }, requested, ran, end: { run, turn: n, session: "75", reason: "yielded" } } as unknown as Row["evidence"] });
    const run = (n: number, how: string, cast: Cast, fill: number, more: Partial<Row["evidence"]> = {}) => row(`${switched}/run/${n}`, "run", { words: { key: "views.run", args: { number: String(n) } }, at: at("11:30"), since: at("11:30"), evidence: { seq: n, run: n, opening: { run: n, how, cast, fill, pinned: false, provider: cast.provider }, ...more } as unknown as Row["evidence"] });
    const change = (n: number, clock: string, from: Cast, to: Cast) => { const both = [from, to].map((one, i, [left, right]) => agentName(one) + (left!.model === right!.model ? " · " + one.effort : "")); return row(`${switched}/limit/${n}`, "limit", { words: { key: "views.limit.handover" }, detail: { key: "views.move.ran", args: { from: both[0]!, to: both[1]! } }, at: at(clock), since: at(clock),
      evidence: { seq: n, move: { session: "75", from, to, why: "agent", pinned: false, except: [], byPerson: true } } as unknown as Row["evidence"] }); };
    const by = (n: number, clock: string, one: Cast, text: string, more?: Partial<Row["evidence"]>) => ({ ...said(n, clock, "agent", text, more), who: agentName(one) });
    cast = deep;
    n = 14;
    lines.splice(0, lines.length,
      said(1, "11:20", "person", "把开放日的通知改短，留给门口那块牌子用。"), by(2, "11:22", early, "改好了，只有三句：九点开门，家庭走东门，下雨改到温室。"), turn(1, "11:20", "11:22", 1, early, early, {}),
      change(3, "11:24", early, low), said(4, "11:25", "person", "语气再亲切一点。"), by(5, "11:26", low, "好的，开头加了一句“欢迎来坐坐”。"), turn(2, "11:25", "11:26", 2, low, low, {}),
      change(6, "11:30", low, orchard), said(7, "11:31", "person", "第一次来的人，会不会看不懂哪里是东门？"), by(8, "11:33", orchard, "会。东门没有名牌，我改成了“靠停车场的那扇门”。"), turn(3, "11:31", "11:33", 2, orchard, orchard),
      change(9, "11:40", orchard, deep), said(10, "11:41", "person", "再从头想一遍，还有没有别的地方会误会。"), by(11, "11:46", deep, "还有一处：“下雨改到温室”没说几点决定。补上“早上八点前贴在门口”。"), turn(4, "11:41", "11:46", 3, deep, orchard, {}));
    beneath.push(run(1, "cold", early, 0), run(2, "cold", low, 9_000), run(3, "cold", deep, 61_000, full(66_000)));
  }
  const talk = () => row(switched, "session", { version, text: "门口牌子上的通知", latest: lines.at(-1)!.text, who: agentName(cast), groups: { role: "writer", workspace: "garden" }, at: at("11:51"), since: at("11:40"), navigation: { position: 4, seen: 4, unread: false, pinned: false, archived: false, muted: false },
    ...running ? { ...id === "switch-tuning" && { queue: [{ number: 5, text: "顺便看看英文那一句通不通。", state: { key: "status.queued" }, author: { key: "views.entry.message" }, acts: ["unsay", "advance"] }] }, section: "active", signal: "live", detail: { key: "views.state.Working" }, acts: ["send", "interrupt", "stop"] } : { section: "earlier", signal: "ok", detail: { key: "views.state.Replied" }, acts: ["send", "move", "split", "compact"] },
    evidence: { seq: 4, resolved: cast, request: { session: "75", role: "writer", brief: "", folder: "/work/garden", place: { workspace: "garden", repository: "garden", names: [] }, lessons: [] } } as unknown as Row["evidence"] });
  const page = () => row("place/" + switched, "page", { version, children: lines.map(({ id }) => id),
    relays: lines.filter(({ kind }) => kind === "limit").map(({ id, at, words, detail }) => ({ line: id, at, words, detail: detail! })) });
  const accounts = (providers: Row["providers"], version = 1) => row("accounts", "accounts", { version, acts: ["inspect"], providers });
  const known = manyProviders()!, providers = id === "switch-unread" ? unread() : alone ? known.filter(({ provider }) => provider === program || provider === "Meadow") : known;
  const change = (...upsert: Row[]) => store.receive({ stream: 1, change: { seq: ++seq, upsert, remove: [] } });
  const tell = (fields: Partial<Row> = {}) => { version++; change(...lines, { ...talk(), ...fields }, page()); };

  /// The one that was picked takes over, as the record has it: asked, then there.
  function move(to: Cast, picked: boolean) {
    const from = cast, move = { session: "75", from, to, why: "agent", pinned: picked, except: [], byPerson: true }, id = `${switched}/limit/${++n}`, told = (key: string) => row(id, "limit", { words: { key: "views.limit.handover" }, detail: { key, args: { from: agentName(from), to: agentName(to) } }, at: at("11:55"), since: at("11:55"),
      evidence: { seq: n, move } as unknown as Row["evidence"] });
    cast = to;
    pinned = picked;
    lines.push(told("views.move.opening"));
    tell({ section: "active", signal: "live", detail: { key: "views.relay.opening", args: { from: agentName(from), to: agentName(to) } }, acts: ["stop"] });
    setTimeout(() => {
      const line = told("views.move.ran");
      // An effort alone is taken in place here, so nothing was opened for it.
      lines[lines.findIndex(({ id }) => id === line.id)] = tuned(from, to) ? line : { ...line, evidence: { ...line.evidence, ...opened(), ...full(61_000) } };
      tell();
    }, pace);
  }
  const finish = () => { if (running) { running = false; tell(); } };
  const listed = () => { if (reading) { reading = false; change(accounts(manyProviders(), 3)); } };

  const store = new Store(async (): Promise<OpenReply> => ({ status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: switched, seq: 1, rows: [
    row("sessions", "list", { groupBy: "repository", children: [switched] }), row("settings", "settings", { acts: ["read"] }), accounts(providers), talk(), ...beneath, ...lines, page()] } }), schedule,
    async () => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0 }), async request => {
      sent.push(request);
      const { row: asked, verb, payload } = request, to = payload as Cast | undefined;
      if (verb === "inspect" && asked === "accounts") {
        reading = true;
        change(accounts(unread(true), 2));
        if (pace) setTimeout(listed, 4000);
      }
      if (verb === "interrupt") setTimeout(finish);
      if (verb !== "move") return ok;
      if (id === "switch-refused") return { ...ok, refusal: { words: { key: "views.moveUnavailable" }, text: `${agentName(to ?? meadow)}: the sign-in has expired` } };
      setTimeout(() => move(to?.provider ? { ...to, account: to.account ?? "day" } : meadow, !!to?.account));
      return { ...ok, outcome: { key: "views.done.move" } };
    });
  await store.open({ place: switched });
  if (id === "switch-models") openChoosing(store, switched);
  if (id === "switch-tuning") store.choosing.take(switched, { provider: "Orchard", model: "Summer 5.1", effort: "high" });
  if (id === "switch-waiting" || id === "switch-refused") store.choosing.take(switched, { provider: "Meadow", model: "Autumn 5.1", effort: "high" });
  return sample = { store, sent, finish, listed };
}
