// The morning after: the window opens again on a long conversation at the line it was read at, an old conversation says who went on with its work, and words left in
// other places are found from here (note 206). Every name and line is written for the sample and no agent ran.
import type { OpenReply, PressReply, Row, Words } from "../gen/views.ts";
import { keepLately } from "../core/lately.ts";
import { Store } from "../core/store.ts";
import { returning } from "./frames.ts";
import { row, stepRow, taskRow } from "./row.ts";

const talk = "session/60", old = "session/61", heir = "session/62", helper = "session/63", captions = "task/12", loans = "task/13", at = (clock: string) => `2026-12-01T${clock}:00Z`;
const orchard = "Orchard · Spring", meadow = "Meadow · Summer", state = (key: string): Words => ({ key: "views.state." + key }), fresh = { position: 4, seen: 4, unread: false, pinned: false, archived: false, muted: false };
const clock = (n: number) => `${String(8 + Math.floor(n / 30)).padStart(2, "0")}:${String((n % 30) * 2).padStart(2, "0")}`, last = 88, read = 31;

const topics = ["渡口的老照片", "棉纺厂的合影", "码头的提货单", "旧戏台的节目单", "河堤加固那年的合照"];
const says = (n: number) => n === 1 ? "帮我把社区旧照片展的说明文字理一遍。照片按年份排，说不准的先标出来。" : n % 2 ? `再看看${topics[n % 5]}，年份和地点对得上吗？`
  : `${topics[(n - 1) % 5]}看过了。\n\n- 背面写着年份，和登记册一致。\n- 地点只写了“河边”，我先标成待查。\n- 说明控制在两句话以内，挂在画框右下角。`;

const request = (id: string, role: string, brief: string, more: object = {}) => ({ session: id.slice(8), role, lessons: [], brief, folder: "/daoris/rooms/" + id.slice(8), own: true, place: { workspace: "社区展览", names: [] }, readOnly: false,
  readerDoors: [], readerMay: [], avoid: [], sources: [], ...more }) as unknown as Row["evidence"]["request"];
const session = (id: string, text: string, who: string, fields: Partial<Row>, asked = request(id, "writer", text)) => row(id, "session", { text, who, since: at("09:00"), at: at("11:20"), groups: { workspace: "社区展览", role: asked!.role }, navigation: fresh,
  acts: ["send", "stop"], ...fields, evidence: { seq: 4, resolved: { provider: who.split(" · ")[0]!, model: who.split(" · ")[1] }, request: asked } });
const said = (place: string, n: number, text: string, person: boolean, who = orchard, when = clock(n)) => row(`${place}/entry/${n}`, "entry", { text, words: { key: person ? "views.entry.message" : "views.entry.text" }, at: at(when), since: at(when), voice: person ? "person" : "agent",
  who: person ? undefined : who, evidence: { seq: n, entry: { n, kind: person ? "message" : "text", text: "", pinned: false } } });

function compose(place: string, tail: number, anchor?: string): Row[] {
  const task = (id: string, title: string, holder: string, sessions: string[], fields: Partial<Row> = {}) => taskRow(id.slice(5), title, at("09:00"), { at: at("11:20"), section: "active", signal: "live", detail: { key: "views.now.working", args: { who: meadow } },
    groups: { workspace: "社区展览", role: "writer" }, sessions, navigation: fresh, acts: ["note", "split", "stop", "redirect"], ...fields }, { role: "writer", brief: title, holder, answers: fields.answers, talk: { row: id, verb: "redirect" } });
  const rows = [
    session(talk, "旧照片展的说明文字", orchard, { section: "earlier", signal: "rest", detail: state("Replied"), acts: ["send", "stop", "split"], children: [loans], sessions: [helper], latest: says(last) }, request(talk, "assistant", says(1))),
    task(captions, "展板标题统一成一种写法", heir, [old, heir]), task(loans, "问清三张借展照片的归还日期", helper, [helper], { answers: talk, handedAt: { given: talk + "/entry/40" }, navigation: undefined, since: at(clock(40)) }),
    session(old, "展板标题统一成一种写法", orchard, { within: captions, section: "earlier", signal: "fail", detail: state("Failed"), acts: [], latest: "前六块改好了，后面的还没有动。" }),
    session(heir, "展板标题统一成一种写法", meadow, { within: captions, section: "active", signal: "live", detail: state("Working"), latest: "接着从第七块往下改。" }, request(heir, "writer", "展板标题统一成一种写法", { previous: "61" })),
    session(helper, "问清三张借展照片的归还日期", meadow, { within: loans, section: "active", signal: "live", detail: state("Working") }),
  ];
  const page: Row[] = [];
  if (place === talk) for (let n = 1; n <= last; n++) page.push(said(talk, n, says(n), n % 2 === 1));
  if (place === old) page.push(said(old, 1, "把展板标题统一成“年份 + 地点 + 事由”的写法，一共十四块。", true), said(old, 2, "前六块改好了，后面的还没有动。", false));
  if (place === heir) page.push(said(heir, 1, "前六块已经改好，从第七块接着往下改。", true, meadow, "11:10"), said(heir, 2, "接着从第七块往下改。", false, meadow, "11:20"));
  if (place === helper) page.push(said(helper, 1, "问清三张借展照片的归还日期。", true, meadow, "10:20"), said(helper, 2, "已经给两位出借人写了信。", false, meadow, "11:20"));
  if (place.startsWith("task/")) page.push(stepRow(place, 1, "asked", { key: "views.entry.message" }, "person", at("09:00"), { text: rows.find(({ id }) => id === place)!.text }));
  const from = page.findIndex(({ id }) => id === anchor), skip = Math.max(0, Math.min(page.length - tail, from < 0 ? Infinity : from)), shown = page.slice(skip);
  if (skip) shown.unshift(row(`place/${place}/earlier`, "earlier", { words: { key: "views.earlier", args: { number: String(skip) } } }));
  return [...rows, ...shown, row("place/" + place, "page", { outputs: 0, children: shown.map(({ id }) => id) }), row("sessions", "list", { groupBy: "repository", children: [talk, captions] }), row("attention", "attention"), row("settings", "settings", { acts: ["read"] })];
}

type Sample = { store: Store; /** What this computer keeps of where the person was. */ kept: () => { visited: string[]; places: Record<string, { row: string; offset: number }> } };
export let sample: Sample;
/// Where the last window was left: in the middle of the long conversation, a little below the top of the view.
export const line = `${talk}/entry/${read}`;

export async function openReturning(id: string, schedule: (paint: () => void) => void = requestAnimationFrame): Promise<Sample> {
  const [way, taken, unsent] = returning, shelf = new Map([["daoris.lately", JSON.stringify({ visited: [talk, captions], places: { [talk]: { row: line, entry: line, offset: 24 } } })]]), ok: PressReply = { retryable: false };
  const store: Store = new Store(async ({ place, tail = 50, anchor }): Promise<OpenReply> => {
    const open = place === "workspace" ? talk : place;
    return { status: { stream: 1, revision: 1, ready: true, asks: [] }, snapshot: { place: open, seq: 1, rows: compose(open, tail, anchor) } };
  }, schedule, async () => ({ entries: [], waiting: [], runs: [], cuts: [], fill: 0 }), async ({ verb }): Promise<PressReply> => verb === "inspect" ? { ...ok, index: { stamp: "returning", artifacts: [], steps: [], tasks: [] } } : ok);
  keepLately(store, { getItem: name => shelf.get(name) ?? null, setItem: (name, text) => { shelf.set(name, text); } });
  if (id === unsent) {
    store.actions.edit("act/" + talk, { kind: "split", parts: [{ title: "", brief: "把待查的地点列成一张表，按街道分开。", role: "writer" }] });
    store.actions.edit(helper, { text: "第三位出借人改用电话联系，号码在登记册最后一页。" });
  }
  if (id === way) await store.resume();
  else await store.open({ place: id === taken ? old : talk, tail: 50 });
  return sample = { store, kept: () => JSON.parse(shelf.get("daoris.lately")!) };
}
