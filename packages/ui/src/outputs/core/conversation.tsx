/*
  从对话的条目里认出产出：命令、查找、读网页是过程，改过的文件合成一份改动。
  算过的都记在原来的条目上，条目没变就还给同一个对象，长对话里不会反复重画。
*/
import { startsTurn } from "../../conversation/core/story";
import { ToolOutputView } from "../../conversation/tool-card";
import type { ConversationEntry, ToolCallData, ToolOutput } from "../../conversation/types";
import { zh, type ConversationWords } from "../../conversation/words";
import { diffText, type FileChange } from "../../developer/core/diff.ts";
import { parsePatch } from "../../developer/core/patch.ts";
import { useOutputParts } from "../provider.tsx";
import type { OutputChange, OutputContent, OutputExtent, OutputItem, OutputKind, OutputPiece, OutputShown, OutputState, OutputTurn } from "../types.ts";
import { linesOf } from "./facts.ts";
import "../styles/parts.css";
import "../styles/reader.css";

export interface FromConversationOptions {
  /** 哪些调用在后台跑。不写就都算在回复里。 */
  background?: (call: ToolCallData) => boolean;
  /** 补上或改掉几样，例如完整结果的位置、更好懂的名字。返回 false 表示这一项不算产出。换了函数才重算，所以请放在组件外面，或用 useCallback。 */
  adjust?: (item: OutputItem, call: ToolCallData) => OutputItem | false;
  /** 过程的名字用哪种语言写，默认中文。 */
  words?: ConversationWords;
}

export interface ConversationOutputs { items: OutputItem[]; turns: OutputTurn[] }

const states: Record<ToolCallData["state"], OutputState> = {
  queued: "queued", running: "running", "needs-you": "waiting", done: "done", failed: "failed", stopped: "stopped", refused: "stopped",
};
const changing = new Set<ToolCallData["kind"]>(["edit", "create", "delete"]);
const spoiled = new Set<ToolCallData["state"]>(["failed", "stopped", "refused"]);

const outputsIn = ({ output }: ToolCallData): readonly ToolOutput[] => output === undefined ? [] : Array.isArray(output) ? output : [output];

function filesOf(call: ToolCallData): FileChange[] {
  return outputsIn(call).flatMap((output): FileChange[] => {
    if (output.type !== "diff") return [];
    const path = output.path ?? call.target ?? call.id;
    return output.patch !== undefined ? parsePatch(output.patch, path) : [diffText(output.before ?? null, output.after ?? null, { path })];
  });
}

/** 对话里能画的查找结果和网址，在旁边也照样画。 */
function Found({ outputs, shown }: { outputs: readonly ToolOutput[]; shown: OutputShown }) {
  const { handlers: { onOpenFile, onOpenUrl } } = useOutputParts();
  return (
    <div className="du-outputs-found du-conversation" tabIndex={shown.look === "reader" ? 0 : undefined}>
      {outputs.map((output, at) => <ToolOutputView key={at} output={output} live={shown.live && at === outputs.length - 1} {...(onOpenFile ? { onOpenTarget: (path: string) => onOpenFile(path, undefined, shown.item) } : {})} {...(onOpenUrl ? { onLink: (url: string) => onOpenUrl(url, shown.item) } : {})} />)}
    </div>
  );
}

function cut(unit: OutputExtent["unit"], shown: number, missing: number, part: OutputExtent["part"]): OutputExtent | undefined {
  return missing > 0 ? { unit, shown, total: shown + missing, ...(part ? { part } : {}) } : undefined;
}

/** 一次调用交回来的东西，换成能在旁边看的内容。没有交回来时是 undefined。 */
export function pieceOfCall(call: ToolCallData): OutputPiece | undefined {
  const outputs = outputsIn(call);
  const [only] = outputs;
  if (!only) return undefined;
  const piece = (content: OutputContent, extent?: OutputExtent): OutputPiece => ({ content, ...(extent ? { extent } : {}) });
  if (outputs.length === 1) switch (only.type) {
    case "terminal": return piece({ type: "terminal", text: only.text }, cut("line", linesOf(only.text), only.omitted ?? 0, "tail"));
    case "text": return piece({ type: "code", text: only.text, ...(only.path ? { path: only.path } : {}), ...(only.language ? { language: only.language } : {}) }, cut("line", linesOf(only.text), only.omitted ?? 0, "tail"));
    case "image": return piece({ type: "image", src: only.src, alt: only.alt });
    case "diff": return piece({ type: "changes", files: filesOf(call) });
  }
  const extent = only.type === "matches" && outputs.length === 1 ? cut("item", only.matches.length, (only.total ?? 0) - only.matches.length, "head") : undefined;
  return piece({ type: "custom", render: (shown) => <Found outputs={outputs} shown={shown} /> }, extent);
}

const inputOf = ({ input, target }: ToolCallData): string | undefined => typeof input === "string" ? input : typeof input?.["command"] === "string" ? input["command"] : target;

interface Place { session: string; turn: string; entry: string }

function itemOfCall(call: ToolCallData, at: Place, words: ConversationWords, background: boolean): OutputItem {
  const kind: OutputKind = call.kind === "command" ? "command" : background ? "task" : "tool";
  const verb = [words.tools.verbs[call.kind][call.state], call.kind === "tool" ? call.name : undefined].filter(Boolean).join(" ");
  const command = call.kind === "command" ? inputOf(call) : undefined;
  return {
    id: call.id, session: at.session, turn: at.turn, entry: at.entry, call: call.id, kind, state: states[call.state],
    title: call.kind === "command" ? call.target ?? command ?? verb : [verb, call.target].filter(Boolean).join(" "),
    ...(background ? { background: true } : {}), ...(command ? { command } : {}),
    ...(call.startedAt !== undefined ? { startedAt: call.startedAt } : {}), ...(call.endedAt !== undefined ? { endedAt: call.endedAt } : {}),
    ...(call.exitCode !== undefined ? { exitCode: call.exitCode } : {}),
    ...(call.problem ?? (call.state === "refused" ? words.tools.refused : undefined) ? { problem: call.problem ?? words.tools.refused } : {}),
    ...pieceOfCall(call),
  };
}

/** 同一个文件改了几次，合成一份，按先后排。 */
function joinFiles(calls: readonly ToolCallData[]): { files: FileChange[]; changes: OutputChange[]; missing: number } {
  const files = new Map<string, FileChange>();
  const changes = new Map<string, OutputChange>();
  const missing = new Set<string>();
  for (const call of calls) {
    const own = filesOf(call);
    if (!own.length) {
      const path = call.target ?? call.id, was = changes.get(path);
      missing.add(path);
      changes.set(path, { path, added: (was?.added ?? 0) + (call.delta?.added ?? 0), removed: (was?.removed ?? 0) + (call.delta?.removed ?? 0) });
    }
    for (const file of own) {
      const was = files.get(file.path), counted = changes.get(file.path);
      const hunks = file.hunks.map((hunk) => ({ ...hunk, id: `${call.id}:${hunk.id}` }));
      // 改了几次就没有唯一的“改前全文”了，去掉它，免得展开出对不上的行。
      if (was) { const { before: _, after: __, ...rest } = was; files.set(file.path, { ...rest, status: was.status === "added" ? "added" : file.status, hunks: [...was.hunks, ...hunks], additions: was.additions + file.additions, deletions: was.deletions + file.deletions }); }
      else files.set(file.path, file);
      changes.set(file.path, { path: file.path, added: (counted?.added ?? 0) + file.additions, removed: (counted?.removed ?? 0) + file.deletions });
    }
  }
  return { files: [...files.values()], changes: [...changes.values()], missing: [...missing].filter((path) => !files.has(path)).length };
}

function itemOfChanges(calls: readonly { call: ToolCallData; at: Place }[], words: ConversationWords): OutputItem {
  const { call: first, at } = calls[0]!, last = calls.at(-1)!;
  const { files, changes, missing } = joinFiles(calls.map((one) => one.call));
  const state = calls.some(({ call }) => call.state === "needs-you") ? "waiting" : calls.some(({ call }) => call.state === "running" || call.state === "queued") ? "running" : "done";
  const extent = cut("item", files.length, missing, "head");
  return {
    id: `${at.turn}:changes`, session: at.session, turn: at.turn, entry: last.at.entry, call: calls.map((one) => one.call.id), kind: "change", state, title: words.tools.counted.edit(changes.length), changes, revision: calls.length,
    ...(first.startedAt !== undefined ? { startedAt: first.startedAt } : {}), ...(state === "done" && last.call.endedAt !== undefined ? { endedAt: last.call.endedAt } : {}),
    ...(files.length ? { content: { type: "changes", files } as const, ...(extent ? { extent } : {}) } : {}),
  };
}

interface Kept { key: string; of: readonly unknown[]; item: OutputItem | false }
const keptCalls = new WeakMap<ToolCallData, Kept>();
const keptChanges = new WeakMap<ToolCallData, Kept>();
const keptTurns = new WeakMap<ConversationEntry, OutputTurn>();

function remember(kept: WeakMap<ToolCallData, Kept>, first: ToolCallData, key: string, of: readonly unknown[], make: () => OutputItem | false): OutputItem | false {
  const was = kept.get(first);
  if (was && was.key === key && was.of.length === of.length && was.of.every((one, at) => one === of[at])) return was.item;
  const item = make();
  kept.set(first, { key, of, item });
  return item;
}

/**
 * 从对话的条目里取出过程和改动。人的每次提问，或者从别处交来要回应的话，开始一次回复，编号就是那条消息的编号；还在排队的不算。
 * 文档、图片这类交付对话里认不出来，由宿主接在后面。
 */
export function outputsFromConversation(session: string, entries: readonly ConversationEntry[], { background, adjust, words = zh }: FromConversationOptions = {}): ConversationOutputs {
  const items: OutputItem[] = [], turns: OutputTurn[] = [];
  let turn = "";
  let edits: { call: ToolCallData; at: Place }[] = [];
  const close = () => {
    const [first] = edits;
    const item = first && remember(keptChanges, first.call, [session, turn].join("\n"), [words, ...edits.map((one) => one.call)], () => itemOfChanges(edits, words));
    if (item) items.push(item);
    edits = [];
  };
  for (const entry of entries) {
    if (startsTurn(entry)) {
      close();
      turn = entry.id;
      let known = keptTurns.get(entry);
      if (known?.session !== session) keptTurns.set(entry, known = { id: entry.id, session, ask: entry.message.text, ...(entry.at ?? entry.message.at ? { at: (entry.at ?? entry.message.at)! } : {}) });
      turns.push(known);
    }
    if (entry.kind !== "work") continue;
    const at: Place = { session, turn: turn || entry.id, entry: entry.id };
    for (const call of entry.work.calls) {
      if (changing.has(call.kind) && !spoiled.has(call.state)) { edits.push({ call, at }); continue; }
      const behind = background?.(call) ?? false;
      const item = remember(keptCalls, call, [session, at.turn, at.entry, behind].join("\n"), [words, adjust], () => { const made = itemOfCall(call, at, words, behind); return adjust ? adjust(made, call) : made; });
      if (item) items.push(item);
    }
  }
  close();
  return { items, turns };
}
