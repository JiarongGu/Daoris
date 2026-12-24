import type { BoardPage, Row, TaskPin } from "../gen/views.ts";
import { begun, cited, definite, union, worded, written, type Actions, type Draft, type Operation, type Part } from "./press.ts";
import { handed } from "./materials.ts";
import type { Rows } from "./store.ts";
import { pressLabel, ui } from "./translate.ts";

export type Destination = Pick<Draft, "repository" | "folder" | "branch">;
export type HistoryMove = "previous" | "continue" | "refresh";

// A manual land records the candidate again with the hold lifted. The change and its base can still be the same.
export function replaced(before: TaskPin, current?: TaskPin) {
  return before.commit !== current?.commit || before.tree !== current.tree || before.head !== current.head;
}

/// `blank` is a part as its form begins, in the place it is handed on from.
export function taskActions(actions: Actions, records: Map<string, BoardPage>, blank: (row: Row) => Part) {
  // A conversation takes many other presses, and each is told where it was made.
  const control = ({ request: { row, verb } }: Operation) => row.startsWith("session/") ? verb === "split" || verb === "learn" : verb !== "record";

  function run(row: string, version: number, verb: string, payload: unknown, settled?: Operation["settled"]) {
    return actions.run(row, version, verb, payload, settled, "independent", { related: control, navigate: verb === "retrospective" });
  }

  function open(version: number, staff: boolean, settled?: Operation["settled"]) {
    const draft = actions.draft("home");
    // A project's folder and branch are its registration, which Work reads itself. Without a project the folder is where the work is done, and a room is told
    // by its workspace and its name.
    const { title, role, companion, repository, workspace, room, folder } = draft, brief = worded(draft);
    // Only the words are needed: a field left empty is left out, and without a repository the work starts itself.
    const given = (value?: string) => value?.trim() || undefined;
    const project = given(repository);
    const payload = { title: given(title), brief, role: given(role), companion: given(companion), repository: project, workspace: given(workspace), room: project ? undefined : given(room), folder: project ? undefined : given(folder),
      start: project && staff ? true : undefined, materials: handed(draft) };
    return actions.run("home", version, "open", payload, settled, "independent", { navigate: true, own: true });
  }

  // The box on a task's own page. A refusal, or words typed meanwhile, keep what is in it.
  function change({ id, task }: Row) {
    return actions.run(id, task!.revision, "redirect", steering("redirect", actions.draft(id)), undefined, "independent", { related: control, own: true });
  }

  /// Sends what the form of an act holds. Once it has gone out the form is closed, wherever it stands by then, unless the person has written on in it. What it was
  /// begun with leaves the box it came from. A file no part took stays there.
  function submit({ id, version, task }: Row, action: string, settled?: Operation["settled"]) {
    const form = formOf(id), { aside: _, ...draft } = actions.draft(form);
    return run(id, draft.tree ?? version, action, steering(action, draft, task?.repository), (reply, navigating) => {
      if (!reply.refusal) {
        if (draft.brought) actions.taken(id, { ...draft.brought, materials: along({ ...draft, materials: draft.brought.materials }) });
        const { aside = [], ...open } = actions.draft(form);
        lay(form, asWritten(open, draft) ? undefined : open, aside.filter(one => !asWritten(one, draft)));
      }
      settled?.(reply, navigating);
    });
  }

  const lay = (form: string, open?: Draft, aside: Draft[] = []) => actions.hold(form, open || aside.length ? { ...open ?? { text: "" }, aside: aside.length ? aside : undefined } : undefined);

  /// Opens the form of one act, as the person left it where they had begun it. What they wrote for another act waits for that one. Gives back what was there.
  function show(row: string, act: Draft) {
    const form = formOf(row), { aside = [], ...open } = actions.draft(form), all = open.kind ? [...aside, open] : aside;
    const kept = all.find(one => one.kind === act.kind && one.replaces === act.replaces && !one.withdraw === !act.withdraw);
    lay(form, kept ?? act, all.filter(one => one !== kept && !plain.has(one.kind!)));
    return kept;
  }

  /// Puts the open form away with what was written in it. Its act opens it again. One that asked for no more than a yes has been told no.
  function putAway(row: string) {
    if (plain.has(actions.draft(formOf(row)).kind!)) drop(row); else actions.putAway(formOf(row));
  }

  /// Lets go of the open form and of what was written in it.
  function drop(row: string) {
    lay(formOf(row), undefined, actions.draft(formOf(row)).aside);
  }

  /// Opens again what the person wrote here and put away, the last of it first. A change to a task that its own box takes by now goes on there.
  function reopen(row: Row) {
    const form = formOf(row.id), { aside = [], ...open } = actions.draft(form), last = aside.findLast(begun);
    if (!last?.kind) return;
    if (last.kind === "redirect" && changes(row)) {
      lay(form, open.kind ? open : undefined, aside.filter(one => one !== last));
      actions.restore(row.id, last);
    } else if (last.replaces || !begin(row, last.kind)) show(row.id, last);
  }

  /// Hands on what is already in the box of the task or the conversation, so it is not written twice. It stays in the box until it has gone out. What answers a
  /// question is no work to hand on.
  function bring(row: Row) {
    const form = formOf(row.id), { kind, text: own, parts: [first, ...rest] = [], materials } = actions.draft(form), box = actions.draft(row.id);
    // What is kept for later work is words alone. Files stay with the change they were added to.
    if (kind === "learn" && !own.trim() && changes(row) && box.text.trim()) actions.edit(form, { text: worded(box), brought: { text: box.text, quotes: box.quotes } });
    if (!first || first.brief.trim() || !(row.task ? changes(row) : row.question === undefined) || !written(box)) return true;
    const { text, quotes, materials: files } = box;
    actions.edit(form, { parts: [{ ...first, brief: worded(box).trim(), ...files?.length ? { materials: union(first.materials, files.map(({ name }) => name)) } : undefined }, ...rest],
      materials: union(files, materials), brought: { text, quotes, materials: files } });
    return true;
  }

  /// Opens the form of an act the host offers, on the page's work column. Only starting an agent on a task has none: it is one press. Of what a conversation
  /// offers, handing work on alone asks for more. Says whether there is a form to go to. `audience` is whom something kept for later is for.
  function begin(row: Row, action: string, audience?: Draft["audience"]) {
    const { id, acts, task } = row;
    if (!(task ? action !== "claim" : action === "split") || !acts.includes(action)) return false;
    const form = formOf(id);
    const offer = task?.steering.find(s => s.action === action);
    // An act that ends or steers the task is confirmed for the task the person saw.
    const tree = offer || ["accept", "land", "abandon", "reassign"].includes(action) ? task?.revision : undefined;
    // Pressing the act of a form that is open or was put away keeps what was filled in.
    const kept = show(id, { text: "", kind: action, parts: action === "split" ? [blank(row)] : undefined, tasks: action === "wait" ? [] : undefined, audience: "project" });
    actions.edit(form, { tree, subtree: offer && (!offer.single || !!kept?.subtree), ...audience && { audience } });
    if (kept) actions.forget(id, action);
    return bring(row);
  }

  // A retry belongs to its original checkout. Leave other unresolved previews alone.
  function requirements(row: string, { repository, folder, branch }: Destination) {
    const previews = actions.forRow(row).filter(op => op.request.verb === "requirements");
    const here = (op: Operation) => {
      const prior = op.request.payload as Destination;
      return prior.repository === repository && prior.folder === folder && prior.branch === branch;
    };
    const current = previews.find(here);
    const outstanding = previews.filter(op => op !== current && !definite(op.reply));
    const preview = () => actions.run(row, 0, "requirements", { repository, folder, branch }, undefined,
      "independent", { related: op => op.request.verb === "requirements" && (definite(op.reply) || here(op)) });
    return { current, outstanding, preview, busy: !!current && !definite(current.reply) };
  }

  function readRecord(row: Row, move?: HistoryMove) {
    const { repository, revision, bookmark } = row.task!;
    const cursor = { open: bookmark?.start, previous: bookmark?.previous,
      continue: records.get(row.id)?.cursor, refresh: undefined }[move ?? "open"];
    if (move && move !== "refresh" && !cursor) return;
    const place = cursor ? bookmark : undefined;
    return actions.run(row.id, place?.revision ?? revision, "record", { repository: repository || undefined, cursor, limit: place?.limit }, reply => {
      if (reply.history) records.set(row.id, reply.history);
    }, "independent");
  }

  return { open, run, change, begin, show, putAway, drop, reopen, submit, requirements, readRecord, history: (row: string) => actions.note("record/" + row, () => records.get(row)),
    feedback: (row: string) => actions.forRow(row).filter(control).map(op => op.request.verb) };
}

// Draw each offered act of a task in its slot, as a conversation's controls are: what to do next beside where it stands,
// a brake beside its title and the rest in a fold. Which are offered is Work's to say.
export type Slot = "next" | "brakes" | "more";
const slots: Record<string, Slot> = { accept: "next", claim: "next", land: "next", pause: "brakes", reassign: "brakes", resume: "brakes", stop: "brakes" };
export const slotOf = (name: string): Slot => slots[name] ?? "more";
export function taskControls(row: Row) {
  const controls: Record<Slot, string[]> = { next: [], brakes: [], more: [] };
  // The box on the page already changes this task.
  for (const name of row.acts) if (name !== "redirect" || !changes(row)) controls[slotOf(name)].push(name);
  return controls;
}

/// A conversation also has Stop. Name the task so the two read as different acts.
export const taskLabel = (name: string) => name === "stop" ? ui("tasks.stop") : pressLabel(name);

/// The acts that need no more than a yes. The others ask for something in a form of their own.
export const plain: ReadonlySet<string> = new Set(["accept", "land", "pause", "resume", "stop", "abandon"]);

// Whether a form still says what was sent from it. Which state of the task it stands for, and how far it reaches, is taken anew each time it is opened.
const asWritten = (now: Draft, sent: Draft) => (Object.keys({ ...now, ...sent }) as (keyof Draft)[]).every(key => key === "tree" || key === "subtree" || now[key] === sent[key]);

/// The form of one act keeps its own draft, so opening it never touches the words waiting in the box of its page.
export const formOf = (id: string) => "act/" + id;

/// Whether words typed on the task's page change it. When an agent of its own waits for an answer they go to that question instead.
export const changes = (row: Row) => row.task?.talk?.verb === "redirect";

/// A task with everything handed out from it: its parts, and the conversations that work on any of them.
export function family(rows: Rows, id: string): Set<string> {
  const found = new Set<string>();
  const add = (id: string) => {
    const row = rows.get(id);
    if (!row || found.has(id)) return;
    found.add(id);
    row.sessions?.forEach(session => found.add(session));
    row.children.forEach(add);
  };
  add(id);
  return found;
}

/// Whether every part says what is wanted and of whom. Whether it may go there is Work's to say.
export const handable = (parts: readonly Part[] = []) => parts.length > 0 && parts.every(({ brief, role }) => brief.trim() && role.trim());

/// What a part is called where nobody named it: the first line of its words.
export const titleOf = ({ title, brief }: Pick<Part, "title" | "brief">) => title.trim() || [...brief.trim().split("\n", 1)[0]!.trim()].slice(0, 80).join("");

const handedOn = (part: Part): Part => ({ ...part, title: titleOf(part), role: part.role.trim() });

// The files a form brought that some part takes along. Those Work or the conversation holds already go by name alone.
const along = ({ parts, materials }: Pick<Draft, "parts" | "materials">) => union(materials?.filter(({ name }) => parts?.some(part => part.materials?.includes(name))));

// What a task's control sends from its draft.
export function steering(action: string, draft: Draft, repository?: string) {
  return action === "split" ? { children: draft.parts?.map(handedOn), ordered: draft.ordered, materials: along(draft) }
    : action === "retrospective" ? { repository: repository || undefined, title: draft.title, role: draft.role }
    : action === "wait" ? { tasks: draft.tasks }
    : action === "reassign" ? { companion: draft.companion, role: draft.role, text: draft.text.trim() || undefined }
    : action === "learn" ? { audience: draft.audience ?? "project", text: draft.withdraw ? undefined : draft.text,
      why: draft.why?.trim() || undefined, replaces: draft.replaces, withdraw: draft.withdraw || undefined, quotes: cited(draft) }
    : { subtree: draft.subtree, text: action === "redirect" || action === "note" ? worded(draft) : undefined,
      materials: action === "redirect" ? handed(draft) : undefined };
}

// A repository typed into the task form: a registered name takes the registration's workspace and destination (none where it has none);
// any other name keeps the draft's workspace.
export function typedRepository(repos: readonly { name: string; folder: string; line: string; workspace?: string }[], repository: string, current?: string) {
  const repo = repos.find(r => r.name === repository);
  return { repository, workspace: repo ? repo.workspace : current, folder: repo?.folder, branch: repo?.line };
}
