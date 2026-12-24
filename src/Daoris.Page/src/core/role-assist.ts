import type { Cast, RoleCast, Row, SettingsView } from "../gen/views.ts";
import { agentName, agents } from "./branches.ts";
import { definite, type Draft } from "./press.ts";
import { edit } from "./pressing.ts";
import { splitWith, type Split } from "./delegating.ts";
import { change, reading, type Delegate } from "./settings.ts";
import type { Screen, Store } from "./store.ts";
import { canRun } from "./team.ts";
import { ui } from "./translate.ts";

type Rows = Screen["rows"];

/// Where the wish stands, and the conversation an agent drafts from it in. Like any words a person has not sent, it outlives the window.
export const desk = "assist/role";

/// A role as one save writes it: what its file holds, with who plays it as the editor of a cast has it.
export type RoleBlock = { description: string; instructions: string; delegates?: Delegate[]; doors?: { split: Split }; cast: RoleCast };
/// What an agent proposed. `dropped` names what it asked for that is not here, so nothing is left out in silence.
export type Proposal = { name: string; block: RoleBlock; why: string; dropped: string[] };

/// A role that can draft another one, and the agent it runs on here.
export type Helper = { role: string; agent?: string; provider?: string; ready: boolean };
// The starter for work that needs no repository. A role that leads would share the drafting out instead.
const usual = "writer";

/// Who can draft: the roles in force here, each on the first of its agents an account can run. A home without roles has the starters copied in by its first
/// conversation, and this can be that one.
export function helpers(rows: Rows, view: SettingsView): Helper[] {
  const known = agents(rows);
  const found = view.casts.flatMap(({ role, cast, next }): Helper[] => {
    if (!role) return [];
    const runs = [cast, ...next].find(one => one.provider && canRun(known, [one])), { provider } = runs ?? cast;
    return [{ role, agent: agentName(runs ?? cast) || undefined, provider, ready: !!runs }];
  });
  return found.length ? found : known.some(agent => agent.ready) ? [{ role: usual, ready: true }] : [];
}

/// The one the person picked, or the one that suits it.
export function helperOf(all: readonly Helper[], picked?: string) {
  return all.find(({ role }) => role === picked) ?? all.find(({ role, ready }) => ready && role === usual) ?? all.find(({ ready }) => ready) ?? all[0];
}

const lists = (items: string[]) => items.map(item => "- " + item).join("\n") || "- " + ui("settings.none");
const duty = (view: SettingsView, role: string) =>
  view.settings.find(({ path }) => path?.length === 3 && path[0] === "roles" && path[1] === role && path[2] === "description")?.effective.value;

/// What the agent is asked: the person's own words, who is on the team already, who could play the role, and the one form the answer takes.
export function brief(rows: Rows, view: SettingsView, wish: string) {
  const { kind, name } = view.selected, folder = kind === "repository" ? [...rows.values()].find(row => row.repository?.name === name)?.repository?.folder : undefined;
  const head = wish.trim().split("\n", 1)[0]!, team = view.casts.flatMap(({ role }) => role ? [[role, duty(view, role)].filter(Boolean).join(": ")] : []);
  return [ui("assist.role.title") + head, head === wish.trim() ? "" : wish.trim(), ui("assist.role.team") + "\n" + lists(team),
    ui("assist.role.agents") + "\n" + lists(agents(rows).flatMap(({ key, ready }) => ready ? [key] : [])),
    folder && ui("assist.role.project") + "\n" + folder, ui("assist.role.ask")].filter(Boolean).join("\n\n");
}

const scope = ({ selected: { kind, name }, workspace }: SettingsView) => kind === "workspace" ? { workspace: name }
  : kind === "repository" ? { repository: name, workspace } : kind === "room" ? { room: name, workspace } : {};

/// Has an agent draft the role, in a conversation of its own like any other. The words leave the box once they are on record.
export function ask(store: Store, view: SettingsView) {
  const { actions } = store, { rows } = store.read(), draft = actions.draft(desk), wish = draft.text.trim(), helper = helperOf(helpers(rows, view), draft.role);
  if (!wish || !helper?.ready) return;
  return actions.run("settings", rows.get("settings")?.version ?? 0, "start", { ...scope(view), role: helper.role, text: brief(rows, view, wish) },
    ({ session }) => { if (session) actions.edit(desk, { assist: { session, wish } }); }, "independent", { navigate: false, own: true, box: desk });
}

/// Where a draft stands, of a role or of whatever else is drafted from the box it is asked under. `wish`: nobody has been asked. `drafting`: an agent is at it. `draft` and `words`: it answered, with a role or with something else.
/// `waits`: it needs something first. `ended`: it stopped without an answer.
export type Stage = "wish" | "drafting" | "draft" | "words" | "waits" | "ended";
export type Assist = NonNullable<Draft["assist"]>;

export function standing(store: Store, box = desk): { stage: Stage; assist?: Assist; row?: Row; answer?: string } {
  const { actions } = store, begun = actions.operation("settings", "start");
  // A window that closed while the wish was on its way hears only now where it went.
  const assist = actions.draft(box).assist ?? (begun?.box === box && begun.reply?.session ? { session: begun.reply.session, wish: begun.draft.text } : undefined);
  if (!assist) return { stage: "wish" };
  // A normal reply is filed with earlier conversations. Only an explicit request for a decision has a question.
  const row = store.read().rows.get("session/" + assist.session), replied = row?.detail?.key === "views.state.Replied", { asked } = assist;
  const answer = replied ? row.latest : row?.question;
  const stage = !row || row.section === "active" || asked && (row.version <= asked.version || !!row.queue?.length) || actions.busy(row.id, "send") ? "drafting"
    : row.section === "earlier" && !replied ? "ended" : answer === undefined ? "waits" : objectIn(answer) ? "draft" : "words";
  return { stage, assist, row, answer: stage === "draft" || stage === "words" ? answer : undefined };
}

export type Said = { name: string; instructions: string } & Record<string, unknown>;
// An agent may put a sentence or a fence around what it was asked to give alone.
export function objectIn(answer: string): Said | undefined {
  const fenced = [...answer.matchAll(/```\w*\n([\s\S]*?)```/g)].map(match => match[1]!).reverse();
  for (const text of [answer, ...fenced, answer.slice(answer.indexOf("{"), answer.lastIndexOf("}") + 1)]) {
    try {
      const value = JSON.parse(text) as Said | null;
      if (value && [value.name, value.instructions].every(words => typeof words === "string" && words.trim())) return value;
    } catch { /* the next reading */ }
  }
}

const same = (a: Cast, b: Cast) => a.provider === b.provider && a.model === b.model;

/// Colleagues a role hands work to, with the action that hands it on, by the rule of the role's own card. The page tells of both before they are saved.
export function withTeam(view: SettingsView, block: RoleBlock, roles: readonly string[]): RoleBlock {
  const split = splitWith(view, undefined, roles, block.doors?.split);
  return { ...block, delegates: roles.length ? roles.map(role => ({ role })) : undefined, doors: split === undefined ? undefined : { split } };
}

/// Reads an answer as a role for this place. Colleagues and agents that are not here are left out and named. Without a choice of its own the role runs on
/// what every role starts from, or on the agent that drafted it. An agent has no say in what is allowed, so a refusal or a question the person chose holds in the
/// next draft too.
export function proposalOf(rows: Rows, view: SettingsView, answer?: string, drafter?: Cast, assist?: Assist): Proposal | undefined {
  const value = answer === undefined ? undefined : objectIn(answer);
  if (!value) return;
  const words = (key: string) => typeof value[key] === "string" ? value[key].trim() : "", name = value.name.trim().replace(/\s+/g, " ");
  const roles = view.casts.flatMap(({ role }) => role ?? []), wanted = [...new Set((Array.isArray(value.delegates) ? value.delegates : []).map(each => String(each?.role ?? each).trim()).filter(Boolean))];
  const agent = agents(rows).find(({ key, ready }) => ready && key === words("agent")), base = view.casts.find(({ role }) => !role);
  const cast: Cast = agent ? { provider: agent.provider, model: agent.model } : base?.cast.provider ? base.cast : { provider: drafter?.provider, model: drafter?.model };
  const split = assist?.asked?.split;
  const block = { description: words("description"), instructions: words("instructions"), doors: split === undefined ? undefined : { split }, cast: { cast, next: base?.next.filter(next => !same(next, cast)) ?? [] } };
  return { name, block: withTeam(view, block, wanted.filter(role => roles.includes(role))), why: words("why"),
    dropped: [...wanted.filter(role => !roles.includes(role)), ...words("agent") && !agent ? [words("agent")] : []] };
}

/// The role in the words the agent was asked for, so that what the person changed goes along with what they say next.
const worded = (name: string, { description, instructions, delegates, cast }: RoleBlock) =>
  JSON.stringify({ name, description, instructions, delegates: delegates?.map(({ role }) => role) ?? [], agent: agentName(cast.cast) }, null, 2);

const at = (name: string) => ({ path: ["roles", name], key: "roles." + name });

/// The one draft Settings keeps, on a role no file holds yet. Saving, conflicts and leaving it unfinished are those of every other setting.
export function roleDraft(view: SettingsView, name: string, block: RoleBlock): Draft {
  return { ...change(view, { ...at(name), effective: { file: "", path: "" }, modified: false }, JSON.stringify(block)), kind: "role", seen: reading(view, { ...at(name), kind: "role" }) };
}

export const rename = ({ editor }: Store, view: SettingsView, name: string) => editor.edit({ ...at(name), seen: reading(view, { ...at(name), kind: "role" }) });

/// Whether the open editor is the one of a drafted role, on the screen it was opened on.
export function openRole({ actions, editor }: Store, view: SettingsView) {
  const draft = actions.draft("settings");
  return draft.kind === "role" && draft.scope === view.selected.id && !editor.left(draft) ? draft : undefined;
}

/// Why a role can't be called this.
export const nameProblem = (view: SettingsView, name: string) => !name.trim() ? ui("assist.role.nameless")
  : view.casts.some(({ role }) => role === name.trim()) ? ui("assist.role.taken", { role: name.trim() }) : undefined;

/// Puts a proposal into the editor. It was read, so a later answer is told apart from it.
export function takeUp(store: Store, view: SettingsView, { name, block }: Proposal) {
  const { actions, editor } = store, { assist, answer } = standing(store);
  editor.begin(roleDraft(view, name, block));
  if (assist) actions.edit(desk, { assist: { ...assist, taken: answer ?? assist.taken } });
}

/// Whether the agent has answered again since the editor was opened.
export const newer = ({ assist, answer }: ReturnType<typeof standing>) => answer !== undefined && answer !== assist?.taken;

/// Tells the agent what to change, with the role as the person has it now.
export function revise(store: Store, view: SettingsView, proposal?: Proposal) {
  const { actions } = store, { row, assist, answer } = standing(store), { text } = actions.draft(desk), open = openRole(store, view);
  if (!row || !assist || !text.trim()) return;
  const [name, block] = open ? [open.path![1]!, JSON.parse(open.text) as RoleBlock] : [proposal?.name, proposal?.block];
  const now = name !== undefined && block ? worded(name, block) : undefined, split = block?.doors?.split;
  return actions.run(row.id, row.version, "send", { text: [text.trim(), now && ui("assist.role.now") + "\n" + now, ui("assist.role.again")].filter(Boolean).join("\n\n") }, reply => {
    if (reply.refusal || reply.unsent) return;
    actions.edit(desk, { assist: { ...assist, taken: answer ?? assist.taken, asked: { version: row.version, text: now ?? "", split: split === "ask" || split === false ? split : undefined } }, ...actions.draft(desk).text === text && { text: "" } });
  }, "independent", { box: desk });
}

/// Whether the conversation takes words now.
export const hears = (row?: Row) => !!row?.acts.includes("send");

/// The last save, where it wrote a role from here: which one, whether it is in force already, and whether the drafting still has to end for it.
export function adopted({ actions }: Store) {
  const operation = actions.operation("settings", "write"), sent = operation?.request.payload as Draft | undefined, reply = operation?.reply;
  if (!operation || sent?.kind !== "role" || !definite(reply) || reply!.refusal) return;
  const id = operation.request.operationId;
  return { id, role: sent.path![1]!, words: reply!.outcome, ready: reply!.inForce !== false, ends: actions.draft(desk).key !== id };
}

/// Ends the drafting. A role that was added opens in the list. What was given up leaves its wish in the box.
export function finish(store: Store, added?: ReturnType<typeof adopted>) {
  const { actions, editor } = store, { row, assist } = standing(store), { role, text, key } = actions.draft(desk);
  if (!added && actions.draft("settings").kind === "role") editor.discard();
  actions.forget("settings", "start");
  actions.edit(desk);
  actions.edit(desk, { role, text: added ? "" : text || assist?.wish || "", key: added?.id ?? key });
  if (added) actions.edit("settingsSearch", { key: added.role });
  putAway(store, row);
}

/// Ends a conversation that only drafted something. It goes to the archive, where it can still be read.
export function putAway(store: Store, row?: Row) {
  if (!row) return;
  if (row.section === "active" && row.acts.includes("stop")) void store.actions.run(row.id, row.version, "stop");
  // The list says so itself when this is refused, and nothing here depends on it.
  void edit(store, row, "archive").catch(() => {});
}

/// Asks again with the same wish, after an attempt that ended. That conversation stays where it is, with what went wrong.
export function again(store: Store, view: SettingsView) {
  const { actions } = store, { assist } = standing(store);
  actions.forget("settings", "start");
  actions.edit(desk, { assist: undefined, text: assist?.wish ?? "" });
  return ask(store, view);
}
