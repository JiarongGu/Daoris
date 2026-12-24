import { useState } from "react";
import type { BoardResult, CopyItem, KeptFile, PaneArtifact, PaneMaterial, PressReply, Refusal, Row, Words } from "../gen/views.ts";
import { inspect } from "./files.ts";
import { kept } from "./kept.ts";
import { useQuery } from "./query.ts";
import type { Rows, Store } from "./store.ts";
import { say } from "./translate.ts";

/// One thing a conversation made or used, however often it came up. The newest time is first. A file it wrote has what stands changed in it now.
export type Work = { key: string; kind: string; path?: string; times: PaneArtifact[]; changed?: CopyItem };
export type Written = Work & { path: string };
export type Overview = { answer?: Work; files: Written[]; patches: Work[]; others: CopyItem[]; read: Work[]; steps: Work[] };

/// Everything a conversation has to show, each thing once. A file it read and then wrote is something it made, and that file and the change in it are one
/// thing. A change it never reported stands apart, because someone else may have made it.
export function overview(artifacts: readonly PaneArtifact[], changes: readonly CopyItem[] = []): Overview {
  const works = new Map<string, Work>(), changed = new Map(changes.filter(({ folder }) => !folder).map(item => [item.path, item]));
  const written = new Set(artifacts.filter(({ kind }) => kind === "output").map(({ path }) => path));
  for (const item of artifacts) {
    const { kind, path } = item, key = path ? kind + "/" + path : kind === "handBack" ? kind : kind + "/" + item.seq, work = works.get(key);
    if (kind === "read" && written.has(path)) continue;
    if (work) work.times.push(item);
    else works.set(key, { key, kind, path, times: [item], changed: kind === "output" && path ? changed.get(path) : undefined });
  }
  const all = [...works.values()], files = all.filter((work): work is Written => work.kind === "output" && !!work.path);
  for (const { path } of files) changed.delete(path);
  return { answer: works.get("handBack"), files, patches: all.filter(({ kind, path }) => kind === "patch" || kind === "output" && !path), others: [...changed.values()],
    read: all.filter(({ kind }) => kind === "read"), steps: all.filter(({ kind }) => !["handBack", "output", "patch", "read"].includes(kind)) };
}

/// How many lines a list of changes adds and takes away. A new file, or one that is not text, has no count, so a list of only those has none either.
export function tally(items: readonly (CopyItem | undefined)[]): { added: number; removed: number } | undefined {
  const counted = items.filter(item => item?.added !== undefined);
  return counted.length ? { added: counted.reduce((sum, item) => sum + item!.added!, 0), removed: counted.reduce((sum, item) => sum + (item!.removed ?? 0), 0) } : undefined;
}

export type Index = { artifacts: PaneArtifact[]; more: boolean; refusal?: Refusal };

// The conversation and the column beside it are drawn from the same event. Share that reading only until the next screen.
export function readIndex(store: Store, session: Row, pages: number): Promise<Index> {
  return kept(store.read(), "index", [session, pages], () => indexPages(store, session, pages));
}

async function indexPages({ actions }: Store, session: Row, pages: number): Promise<Index> {
  let reply: PressReply = { retryable: false };
  // The list can grow between two of its pages. Start over once; if it moves again, the change that moved it asks anew.
  for (let attempt = 0; attempt < 2; attempt++) {
    const artifacts: PaneArtifact[] = [];
    let offset: number | undefined = 0, stamp: string | undefined;
    for (let page = 0; page < pages && offset !== undefined; page++) {
      reply = await inspect(actions, session, { mode: "index", path: "", offset, stamp });
      if (!reply.index) break;
      artifacts.push(...reply.index.artifacts);
      ({ next: offset, stamp } = reply.index);
    }
    if (reply.index) return { artifacts, more: offset !== undefined };
    if (reply.refusal?.words.key !== "inspect.staleIndex") break;
  }
  return { artifacts: [], more: false, refusal: reply.refusal };
}

const page = (store: Store, session: Row) => store.read().rows.get("place/" + session.id);

/// What a conversation made, read again each time its page says there is more. No timer asks.
export function useOutputs(store: Store, session: Row) {
  const [pages, turn] = useState(1);
  const index = useQuery(() => readIndex(store, session, pages), [store, session.id, store.read().status?.stream],
    { revalidate: page(store, session)?.outputs + "/" + pages });
  return { index, earlier: () => turn(n => n + 1) };
}

export function usePlan(store: Store, session: Row, enabled = true, tasks?: string) {
  const { status } = store.read(), changes = page(store, session)?.outputs;
  return useQuery(() => enabled ? kept(store.read(), "plan", [session], () => inspect(store.actions, session, { mode: "plan", path: "" })) : undefined,
    [store, session.id, status?.stream, enabled], { revalidate: changes + "/" + tasks });
}

/// The files that came with the words said to the agent. They can only change when someone says something more.
export function useHanded(store: Store, session: Row) {
  const { rows, status } = store.read();
  const said = page(store, session)?.children.filter(id => ["brief", "message", "question"].includes(rows.get(id)?.evidence.entry?.kind ?? "")).at(-1);
  return useQuery(async (): Promise<{ materials?: PaneMaterial[]; refusal?: Refusal }> => {
      const { index, refusal } = await kept(store.read(), "materials", [session], () => inspect(store.actions, session, { mode: "materials", path: "" }));
    return index ? { materials: index.materials ?? [] } : { refusal };
  }, [store, session.id, status?.stream], { revalidate: said });
}

/// One version someone can go back to: of a file handed over, or a draft that came back. A file that was given as it is has no text here.
export type Version = { key: string; number: number; at?: string; source?: string; text: string; file?: KeptFile; /** Why this one is not to go by. */ overtaken?: Words };
export type Handed = { key: string; name: string; versions: Version[] };

function gather(files: readonly { name: string; revision: number; text: string; file?: KeptFile; at?: string; source?: string }[]): Handed[] {
  const found = new Map<string, Handed>();
  for (const { name, revision, text, file, at, source } of files) {
    const given = found.get(name) ?? { key: "file/" + name, name, versions: [] };
    if (!given.versions.some(({ number }) => number === revision)) given.versions.unshift({ key: String(revision), number: revision, at, source, text, file });
    found.set(name, given);
  }
  for (const given of found.values()) given.versions.sort((a, b) => b.number - a.number);
  return [...found.values()];
}

export const materialsOf = (materials: readonly PaneMaterial[]) => gather(materials);

const story = (rows: Rows, task: Row) => rows.get("place/" + task.id)?.children.flatMap(id => rows.get(id) ?? []) ?? [];

/// A task's files in every version its story still tells, the current ones always among them.
export const taskMaterials = (rows: Rows, task: Row) =>
  gather([...story(rows, task).flatMap(({ id, at, step }) => step?.materials?.map(file => ({ ...file, at, source: id })) ?? []), ...task.task!.materials]);

/// Why what a task gave back is not the one to go by, in the host's words (note 222).
export const overtakenOf = ({ task }: Row) => task?.result?.overtaken && say(task.result.overtaken);
/// What stands for a result where there is room for a line or two of it. Words the request has moved past are never shown there as its answer.
export const gistOf = ({ overtaken, text }: BoardResult) => overtaken ? say(overtaken) : text;

/// Each draft of a task's result as it came back, newest first. The text on the task itself is always the last of them, under the number the host gives it.
export function drafts(rows: Rows, task: Row): Version[] {
  const told = story(rows, task).flatMap(({ id, at, step, text }) => step?.draft && text ? [{ key: String(step.draft), number: step.draft, at, source: id, text }] : []).reverse();
  const { text, number, overtaken } = task.task!.result ?? {};
  const all = text && number !== undefined && told[0]?.number !== number ? [{ key: "current", number, text }, ...told] : told;
  // A file-only result has no text entry. Mark the previous text even if it heads this list.
  return all.map(version => version.number === number ? { ...version, overtaken }
    : number !== undefined && version.number < number && !text ? { ...version, overtaken: { key: "desk.previousText" } } : version);
}
