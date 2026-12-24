import type { ConversationEntry } from "@daoris/ui/conversation";
import type { OutputContent, OutputItem, OutputKind, OutputPiece, OutputTurn } from "@daoris/ui/outputs";
import type { ActDetail, PaneArtifact, Row } from "../gen/views.ts";
import { baseName, keptAt, lookOf, wasGiven, whole, type Look } from "../core/files.ts";
import { repliesTo } from "../core/exchange.ts";
import { drafts, overtakenOf, overview, type Work } from "../core/outputs.ts";
import type { Rows, Store } from "../core/store.ts";
import { lang, say, toldOf, ui } from "../core/translate.ts";
import { kept } from "../core/kept.ts";
import { originOf, resultFile, returnedIn, returnedParts } from "../core/handing.ts";
import { turnName, type Lines } from "./lines.ts";

/// Everything a place made, and for each what is behind it: the line it came from and what to read it by.
export type Works = { items: OutputItem[]; turns: OutputTurn[]; sources: ReadonlyMap<string, string>; artifacts: ReadonlyMap<string, PaneArtifact>;
  /** The part that has a file, where that is not the place it is shown in. */ owners?: ReadonlyMap<string, string> };
type Process = { items: readonly OutputItem[]; turns: readonly OutputTurn[] };

/// A bare name is useful only when it identifies one file in this conversation.
export function inlineFilesOf(paths: readonly string[], open: (path: string) => void) {
  const normalized = (path: string) => path.replaceAll("\\", "/").replace(/^(?:\.\/)+/, "");
  const files = new Map<string, string>();
  const names = new Map<string, string | null>();
  for (const place of paths) {
    const path = normalized(place), name = baseName(path);
    files.set(path, place);
    names.set(name, names.has(name) && names.get(name) !== path ? null : path);
  }
  return (name: string) => {
    const path = names.has(name) ? names.get(name) : normalized(name);
    const actual = path && files.get(path);
    return actual ? { path: actual, open: () => open(actual) } : undefined;
  };
}

const looks: Record<Look, OutputKind> = { article: "document", table: "sheet", page: "page", image: "image", patch: "change", log: "file", code: "file", text: "document" };
const time = (moment: OutputItem["startedAt"]) => typeof moment === "string" ? Date.parse(moment) : 0;

/// Which of the person's requests each entry belongs to.
function asked(entries: readonly ConversationEntry[], turns: readonly OutputTurn[]) {
  const starts = new Set(turns.map(({ id }) => id)), found = new Map<string, string>();
  let turn: string | undefined;
  for (const { id } of entries) {
    if (starts.has(id)) turn = id;
    if (turn) found.set(id, turn);
  }
  return found;
}

/// What came back from the parts handed out from a task or a conversation: each result, and the files that came with it. A file stays with the part that made
/// it and is read there. It stands with the reply that had it: at the line that brought it, or at the hand-over that holds it. One whose lines are not here yet
/// belongs to a question that is not here either, so it is not laid to the latest.
function backIn(lead: Row, lines: Lines, rows: Rows, belongs: ReadonlyMap<string, string>) {
  const owners = new Map<string, string>();
  const parts = returnedParts(rows, lead), items = parts.flatMap((part): OutputItem[] => {
    const result = part.task!.result!, line = returnedIn(rows, lead, part), from = originOf(parts, part, lead);
    const entry = line && lines.at.get(line.id) || [...lines.leads].find(([, place]) => place === part.id)?.[0], turn = entry && belongs.get(entry) || part.id + "/gave";
    return kept(part, "result", [lang, lead.id, entry, turn, from], (): OutputItem[] => {
      const shared = { session: lead.id, turn, entry, from, state: "done", endedAt: part.at, outdated: overtakenOf(part) } as const;
      return [...filesOf(part, shared),
        ...result.text ? [{ ...shared, id: part.id, kind: "report" as const, title: part.text ?? part.id, told: !!entry || undefined, content: { type: "markdown" as const, text: result.text, breaks: true }, revision: part.version }] : []];
    });
  });
  for (const { id, place } of items) if (place !== undefined) owners.set(id, id.slice(0, id.indexOf("/result/")));
  return { items, owners };
}

/// The files that came with a task's result. Lists put the newest first, so these are given backwards and its words after them, to stand over them there.
const filesOf = (task: Row, shared: Omit<OutputItem, "id" | "kind" | "title">): OutputItem[] => task.task!.result?.files?.map(({ name, bytes }) =>
  ({ ...shared, revision: task.task!.result!.number, id: resultFile(task, name), kind: looks[lookOf(name)], title: baseName(name), place: name, size: bytes })).reverse() ?? [];

/// What a conversation did and what it made. Steps and changes come from its lines, and what it handed back and the files it wrote from its index, which also
/// knows the ones whose lines are not here yet. A change that is here as a step is not told again. What came back from work it handed on is among them.
export function worksOf(session: Row, lines: Lines, process: Process, index: readonly PaneArtifact[] = [], rows: Rows = new Map()): Works {
  const belongs = asked(lines.entries, process.turns), { answer, files, patches } = overview(index);
  const sources = new Map<string, string>(), artifacts = new Map<string, PaneArtifact>(), known = new Set(process.turns.map(({ id }) => id));
  const items: OutputItem[] = [], before: OutputTurn[] = [];
  function put(work: Work, artifact: PaneArtifact, version?: number) {
    const entry = lines.at.get(artifact.source), id = work.kind + "/" + (version === undefined ? work.path ?? artifact.seq : artifact.seq);
    const turn = entry && belongs.get(entry) || session.id + "/turn/" + artifact.turn;
    if (!known.has(turn)) {
      known.add(turn);
      before.push({ id: turn, session: session.id, ask: turnName(artifact.turn), at: artifact.at });
    }
    sources.set(id, artifact.source);
    artifacts.set(id, artifact);
    const kind = work.kind === "handBack" ? "report" : work.path ? looks[lookOf(work.path)] : "change", times = work.times.length;
    items.push(kept(artifact, "output", [lang, entry, turn, version, times], () => ({
      id, session: session.id, turn, entry, kind, state: artifact.notKept ? "gone" : "done", title: work.path ? baseName(work.path) : say({ key: "inspect." + work.kind }),
      place: work.path, endedAt: artifact.at, problem: artifact.notKept && ui("inspect.notKept") + " " + artifact.notKept, revision: artifact.seq,
      series: work.key, version, note: version === undefined && times > 1 ? ui("desk.times", { number: String(times) }) : undefined,
    })));
  }
  // The oldest first, so that things of one moment keep the order they came in.
  for (const work of [...files, ...patches].sort((a, b) => a.times[0]!.seq - b.times[0]!.seq)) if (work.kind !== "patch" || !lines.at.has(work.times[0]!.source)) put(work, work.times[0]!);
  // Each result handed back is kept as it was, so all of them can be read. A file is only what stands in the folder now.
  answer?.times.toReversed().forEach((artifact, i) => put(answer, artifact, i + 1));
  // A reply has already placed these in the asker's conversation. Keep the address of each return,
  // even when the next question brings another file under the same name.
  for (const { exchange, ended, at } of repliesTo(rows, session)) {
    const reply = exchange.reply!, entry = lines.at.get(reply), turn = entry && belongs.get(entry) || reply;
    for (const file of exchange.returned!) {
      const place = keptAt(file), id = "reply/" + place;
      if (sources.has(id)) continue;
      sources.set(id, reply);
      items.push({ id, session: session.id, turn, entry, kind: looks[lookOf(file.name)], state: "done",
        title: baseName(file.name), place, endedAt: ended ?? at, note: ui("handout.returnedFiles") });
    }
  }
  const back = backIn(session, lines, rows, belongs);
  const all = [...process.items, ...items, ...back.items].sort((a, b) => time(a.startedAt ?? a.endedAt) - time(b.startedAt ?? b.endedAt));
  return { items: all, turns: [...before, ...process.turns], sources, artifacts, owners: back.owners };
}

/// Something the person opened to read beside the conversation, though the conversation did not make it: a file an agent only read, or one that was handed
/// over. `handed` is one whose words are at hand and stand in no folder.
export const besideOf = (session: string, turn: string, name: string, handed = false): OutputItem => !handed
  ? { id: "file/" + name, session, turn, kind: looks[lookOf(name)], state: "done", title: baseName(name), place: name, note: ui(wasGiven(name) ? "desk.handed" : "desk.used"), series: "file/" + name }
  : { id: "handed/" + name, session, turn, kind: looks[lookOf(name)], state: "done", title: baseName(name), note: ui("desk.handed"), series: "handed/" + name };

/// What came of a task: every draft of its result, the last one always among them, and what its parts gave back.
export function resultsOf(task: Row, lines: Lines, rows: Rows, process: Process): Works {
  const belongs = asked(lines.entries, process.turns), sources = new Map<string, string>(), versions = drafts(rows, task);
  const turnAt = (entry?: string) => entry && belongs.get(entry) || process.turns.at(-1)?.id || task.id;
  const { items, owners } = backIn(task, lines, rows, belongs);
  // The same file stays open through the reading and the decision. A later writer may reuse its name.
  const latest = versions.find(version => version.number === task.task?.result?.number);
  const origin = latest?.source, line = origin && lines.at.get(origin);
  for (const file of filesOf(task, { session: task.id, turn: turnAt(line), entry: line || undefined, state: "done", endedAt: latest?.at ?? task.at, outdated: overtakenOf(task) })) {
    if (origin) sources.set(file.id, origin);
    items.push(file);
  }
  for (const { key, number, at, source, text, overtaken } of versions.toReversed()) {
    const id = task.id + "/draft/" + key, entry = source && lines.at.get(source);
    if (source) sources.set(id, source);
    items.push({ id, session: task.id, turn: turnAt(entry), entry: entry || undefined, kind: "report", state: "done", title: ui(task.task!.repository ? "tasks.submission" : task.task!.answers ? "tasks.reply" : "tasks.result"),
      endedAt: at ?? task.at, content: { type: "markdown", text, breaks: true }, series: task.id, version: number, outdated: overtaken && say(overtaken) });
  }
  return { items, turns: [...process.turns], sources, artifacts: new Map(), owners };
}

const refused = (refusal?: Parameters<typeof toldOf>[0]) => new Error(refusal ? toldOf(refusal) : ui("inspect.missing"));

export async function actOf({ actions }: Store, session: Row, act: string): Promise<ActDetail> {
  const reply = await actions.query(session.id, session.version, "inspect", { mode: "act", path: act });
  if (!reply.act) throw refused(reply.refusal);
  return reply.act;
}

/// Reads what is behind one output, through the one read the page has for it. `patches` reads a change by files.
export async function load(store: Store, session: Row, works: Works, item: OutputItem, { part, signal }: { part: "preview" | "whole"; signal?: AbortSignal },
  patches: (patch: string, path?: string) => OutputContent): Promise<OutputPiece | undefined> {
  const { actions } = store, artifact = works.artifacts.get(item.id), stop = { stop: signal };
  const calls = item.call === undefined ? [] : typeof item.call === "string" ? [item.call] : item.call;
  if (calls.length) {
    const acts = await Promise.all(calls.map(call => actOf(store, session, call)));
    if (item.kind === "change") {
      const files = acts.flatMap(act => act.files.flatMap(({ patch, path }) => patch ? [patches(patch, path)] : []));
      return { content: { type: "changes", files: files.flatMap(content => content.type === "changes" ? content.files : []) } };
    }
    const [act] = acts, all = part === "whole" && act!.kept !== undefined ? await whole(actions, session, { mode: "artifact", path: String(act!.kept) }, undefined, stop) : undefined;
    if (all?.refusal) throw refused(all.refusal);
    const text = all?.text ?? act!.output;
    if (text === undefined) return undefined;
    return { content: item.kind === "command" ? { type: "terminal", text } : { type: "code", text }, extent: act!.cut && !all ? { unit: "line", shown: text.split("\n").length, part: "head", dropped: act!.kept === undefined } : undefined };
  }
  if (artifact && !artifact.path) {
    const read = await whole(actions, session, { mode: "artifact", path: String(artifact.seq) }, undefined, stop);
    if (read.text === undefined) throw refused(read.refusal);
    if (item.kind !== "change") return { content: { type: "markdown", text: read.text, breaks: true } };
    // A patch that names no file cannot be told by files, so it is read as it was written.
    const told = patches(read.text);
    return { content: told.type === "changes" && !told.files.length && read.text ? { type: "code", text: read.text, path: "change.diff" } : told };
  }
}

/// The words of an output, to go with a message.
export const textOf = ({ content }: OutputPiece) => content.type === "markdown" || content.type === "code" || content.type === "terminal" ? content.text : undefined;
