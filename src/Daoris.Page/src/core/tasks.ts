import type { BoardPage, Row } from "../gen/views.ts";
import { definite, type Actions, type Draft, type Operation } from "./press.ts";
import { handed } from "./materials.ts";

export type Destination = Pick<Draft, "repository" | "folder" | "branch">;
export type HistoryMove = "previous" | "continue" | "refresh";

export function taskActions(actions: Actions) {
  const records = new Map<string, BoardPage>();
  const control = (op: Operation) => op.request.verb !== "record";

  function run(row: string, version: number, verb: string, payload: unknown, settled?: Operation["settled"]) {
    return actions.run(row, version, verb, payload, settled, "independent", { related: control, navigate: verb === "claim" });
  }

  function open(version: number, staff: boolean) {
    const draft = actions.draft("home"), filter = actions.draft("board");
    // The folder and the branch are the repository's registration, which Work reads itself.
    const { title, text: brief, role, repository, workspace } = draft;
    // Only the words are needed: a field left empty is left out, and without a repository the work starts itself.
    const given = (value?: string) => value?.trim() || undefined;
    const project = given(repository);
    const payload = { title: given(title), brief, role: given(role), repository: project, workspace: given(workspace),
      start: project && staff ? true : undefined, materials: handed(draft) };
    return actions.run("home", version, "open", payload, (reply, navigate) => {
      if (!reply.taskId) return;
      const row = "task/" + reply.taskId;
      if (navigate && filter === actions.draft("board")) actions.edit("board", { text: "", key: row });
      if (draft === actions.draft("home")) actions.edit("home", { title: "", text: "", materials: undefined, unreadable: undefined });
    }, "independent", { navigate: true });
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

  return { open, run, requirements, readRecord, history: (row: string) => records.get(row),
    feedback: (row: string) => actions.forRow(row).filter(control).map(op => op.request.verb) };
}

// What a task's control sends from its draft.
export function steering(action: string, draft: Draft, repository?: string) {
  return action === "split" ? { children: draft.parts, ordered: draft.ordered }
    : action === "retrospective" ? { repository, title: draft.title, role: draft.role }
    : action === "wait" ? { tasks: draft.tasks?.length ? draft.tasks : undefined }
    : action === "learn" ? { audience: draft.audience ?? "project", text: draft.withdraw ? undefined : draft.text,
      why: draft.why, replaces: draft.replaces, withdraw: draft.withdraw || undefined }
    : { subtree: draft.subtree, text: action === "redirect" || action === "note" ? draft.text : undefined,
      materials: action === "redirect" ? handed(draft) : undefined };
}

// A repository typed into the task form: a registered name takes the registration's workspace and destination (none where it has none);
// any other name keeps the draft's workspace.
export function typedRepository(repos: readonly { name: string; folder: string; line: string; workspace?: string }[], repository: string, current?: string) {
  const repo = repos.find(r => r.name === repository);
  return { repository, workspace: repo ? repo.workspace : current, folder: repo?.folder, branch: repo?.line };
}
