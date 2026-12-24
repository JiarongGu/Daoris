import type { BoardLesson, Row } from "../gen/views.ts";
import { canLeave } from "./branches.ts";
import { present } from "./circle.ts";
import { inForce } from "./context.ts";
import { linesOf, type Visit } from "./navigation.ts";
import { meet, registered } from "./opening.ts";
import { helperOf, helpers, objectIn, putAway, standing } from "./role-assist.ts";
import { companionName } from "./settings.ts";
import type { Rows, Store } from "./store.ts";
import { bearerOf } from "./team.ts";
import { ui } from "./translate.ts";
import { homeOf, placeName } from "./where.ts";

/// Going on with somebody out of the conversation they were met in (note 167). Their name, their habits and what they learned for themselves are theirs. The
/// project's rules, what the role may do and what was said there stay in that conversation, which nothing here touches.

/// Somebody in a conversation: their own session, the conversation as the person sees it, and who they are once the settings name them.
export type Met = { session: string; from: string; companion?: string; name: string; role: string };

/// Whoever is in a conversation, or has the task on screen. An agent that was kept from here is the companion it became. Left out are a companion the person has
/// taken out of the settings and one they are alone with in no project already.
export function metIn(store: Store, place: Row): Met[] {
  const { rows, settings } = store.read(), talk = bearerOf(rows, place);
  if (!settings || !talk?.evidence.request) return [];
  const all = present(talk), home = homeOf(registered(store), rows, talk), alone = all.length === 1 && home.kind === "none" && !placeName(home);
  return all.flatMap(({ row, companion, role }) => {
    const who = companion ?? settings.companions?.find(({ met }) => met === row)?.id, name = companionName(settings, who);
    return (who ? name === undefined || alone && companion : !role) ? [] : [{ session: row, from: talk.id, companion: who, name: name ?? role, role }];
  });
}

/// Goes to a new conversation with them alone. It begins with the person's first words.
export function goAlong(store: Store, visit: Visit, { companion, role, from }: Met) {
  if (!companion) return;
  meet(store, companion, role, from);
  visit("home", "compose");
}

/// Where what the person writes about somebody they keep stands: the name in the title and the habits in the text. It outlives the window.
export const formOf = ({ session }: Pick<Met, "session">) => "assist/keep/" + session.slice(session.indexOf("/") + 1);
const askOf = (one: Pick<Met, "session">) => formOf(one) + "/draft";

/// Keeps somebody as a companion under the name and the habits in the form, and says why where that could not be saved. Their id is settled before the first
/// try, so pressing again after an answer that never came makes nobody a second time.
export async function keep(store: Store, one: Met): Promise<{ companion: string; refusal?: string }> {
  const { actions } = store, key = formOf(one), { title = "", text, companion = crypto.randomUUID().slice(0, 8) } = actions.draft(key);
  actions.edit(key, { companion });
  const refusal = await store.editor.befriend({ id: companion, name: title.trim(), instructions: text.trim(), met: one.session });
  if (refusal) return { companion, refusal };
  drop(store, one);
  actions.edit(key);
  return { companion };
}

/// What the role learned in this very conversation, for the person to take over what belongs to whoever did it. A project's rules are never among it, and
/// neither is what the role had learned before.
export function practicesOf(rows: Rows, one: Met, learned: readonly BoardLesson[] = []) {
  const task = rows.get(one.session)?.within, all = [...learned, ...task && rows.get(task)?.task?.lessons || []];
  return all.filter((lesson, i) => inForce(lesson) && lesson.role === one.role && !lesson.companion && (lesson.source === one.session || lesson.source === task)
    && all.findIndex(({ id }) => id === lesson.id) === i);
}

/// Adds a line to the habits, once.
export function add(store: Store, one: Met, line: string) {
  const { actions } = store, { text } = actions.draft(formOf(one));
  if (!text.includes(line)) actions.edit(formOf(one), { text: [text.trimEnd(), line].filter(Boolean).join("\n") });
}

const most = 40, longest = 800;
/// The latest of what the person and this one said to each other, as far as the page has read it, each line cut to what tells how they talk.
export function spoken(rows: Rows, one: Met) {
  const talk = rows.get(one.from);
  return !talk ? [] : linesOf(rows, talk).filter(line => canLeave(line) && !!line.text?.trim() && (line.voice === "person" ? !line.to || line.to.includes(one.session) : line.voice === "agent" && (line.seat ?? talk.id) === one.session))
    .slice(-most).map(({ voice, text }) => ({ own: voice === "person", text: text!.length > longest ? text!.slice(0, longest) + "…" : text! }));
}

/// Who can write a first draft of the habits: the role they were met in where it can run now, or another one that can.
export function writerFor(store: Store, one: Met) {
  const { rows, settings } = store.read();
  return settings && helperOf(helpers(rows, settings).filter(({ ready }) => ready), one.role);
}

/// Has the habits drafted from what was said here, in a conversation of its own that is given those lines and nothing else of this place. The one that was met is
/// not disturbed.
export function ask(store: Store, one: Met) {
  const { actions } = store, { rows } = store.read(), box = askOf(one), lines = spoken(rows, one), helper = writerFor(store, one);
  if (!helper || !lines.length) return;
  drop(store, one);
  const words = lines.map(({ own, text }) => `${ui(own ? "along.me" : "along.them")}: ${text}`).join("\n\n");
  return actions.run("settings", rows.get("settings")?.version ?? 0, "start", { role: helper.role, text: [ui("along.ask.title", { role: one.role }), ui("along.ask"), "---", words].join("\n\n") },
    ({ session }) => { if (session) actions.edit(box, { assist: { session, wish: "" } }); }, "independent", { navigate: false, own: true, box });
}

/// How far that draft is, what it says once it is there, and why it could not be asked for.
export function draftOf(store: Store, one: Met) {
  const box = askOf(one), { stage, row, answer } = standing(store, box), asked = store.actions.operation("settings", "start"), own = asked?.box === box ? asked : undefined;
  return { stage: own && !own.reply ? "drafting" as const : stage, row, refused: own?.reply?.refusal ? own : undefined, said: stage === "draft" ? objectIn(answer!) : undefined };
}

/// Puts the draft into the form, where the person reads and changes it. A name they gave already stays. The conversation that wrote it is put away.
export function take(store: Store, one: Met) {
  const { actions } = store, { said } = draftOf(store, one), { title } = actions.draft(formOf(one));
  if (!said) return;
  actions.edit(formOf(one), { text: said.instructions.trim(), title: title?.trim() ? title : said.name.trim() });
  drop(store, one);
}

/// Lets go of the draft and of the conversation that writes it.
export function drop(store: Store, one: Met) {
  const { actions } = store, box = askOf(one), { row } = standing(store, box);
  if (actions.operation("settings", "start")?.box === box) actions.forget("settings", "start");
  actions.edit(box);
  putAway(store, row);
}
