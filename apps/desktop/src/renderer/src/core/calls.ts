// One thing an agent did, from the row its maker's program left. Which tool that was and what it changed is read by Orca.
import { previewText } from "@daoris/documents";
import { editFilesFromToolPair, isCommandToolName, nativeChatEditFilePatchText, nativeChatToolCategory, normalizeToolInput, toolFilePath, toolInputCommand, type EditFile } from "@daoris/refs/orca-tools";
import type { Approval, Item, ItemBody } from "@daoris/refs/orca";
import type { DiffText, ToolCallData, ToolKind } from "@daoris/ui/conversation";
import { isCommand } from "../../../../../host/src/commands.ts";
import type { Detail } from "../../../../../host/src/turns.ts";
import type { Exchange, Waiting } from "./store.ts";
import type { Say } from "./words.ts";

type Made = Extract<ItemBody, { kind: "tool-call" | "diff" }>;
export type CallItem = Item & { body: Made };
export const isCall = (item: Item): item is CallItem => item.body.kind === "tool-call" || item.body.kind === "diff";

const kinds: Partial<Record<NonNullable<ReturnType<typeof nativeChatToolCategory>>, ToolKind>> = {
  read: "read", search: "search", listFiles: "search", fileChange: "edit", webSearch: "web", browser: "web", subAgentActivity: "agent",
};

const plain = (path: string) => path.replaceAll("\\", "/").replace(/\/+$/, "");
/** A path as the person knows it, from the folder the work is in, and the whole of one like that. */
export const within = (path: string, folder: string) => folder && plain(path).toLowerCase().startsWith(`${plain(folder).toLowerCase()}/`) ? path.slice(plain(folder).length + 1) : path;
export const whole = (path: string, folder: string) => /^([a-z]:)?[\\/]/i.test(path) ? path : `${plain(folder)}/${path}`;

/** The whole of a command. Orca's own reading is for a line of a list, and cuts it. */
function commandOf(given: unknown): string | null {
  const { command = undefined, cmd = command } = given !== null && typeof given === "object" ? given as Record<string, unknown> : {};
  return typeof cmd === "string" ? cmd : Array.isArray(cmd) ? cmd.join(" ") : toolInputCommand(given);
}

/** A command as one line tells it. Agents like to go first to the folder they are in already. */
export function briefly(command: string, folder: string): string {
  const [, double, single, bare, rest] = /^(?:cd|Set-Location)\s+(?:\/d\s+)?(?:"([^"]+)"|'([^']+)'|([^\s;&]+))\s*(?:&&|;)\s*([^]+)$/.exec(command.trim()) ?? [];
  const to = plain(double ?? single ?? bare ?? "").replace(/^\/([a-z])(?=\/)/i, "$1:");
  return rest && to.toLowerCase() === plain(folder).toLowerCase() ? rest : command;
}

/** The server and the tool, without what a program puts around them. */
const plainly = (tool: string) => tool.replace(/^mcp__(.+?)__/, "$1 ");

/** What leave was asked for, in the person's language. Where it is not certain what that is, in the maker's own words. */
export function leaveOf({ tool = "", command, file }: NonNullable<Exchange["leave"]>, folder: string) {
  if (command !== undefined) return { kind: "command" as const, what: command };
  if (file === undefined) return tool ? { kind: "tool" as const, what: plainly(tool) } : undefined;
  return { kind: nativeChatToolCategory(tool) === "read" ? "read" as const : "edit" as const, what: within(file, folder) };
}
/** The same from the agent's own question, which has what it is about as text, cut where that is long. */
export function leaveIn({ toolName: tool, detail, description }: Approval): NonNullable<Exchange["leave"]> {
  const given = normalizeToolInput(detail ?? undefined), file = toolFilePath(given) ?? (nativeChatToolCategory(tool ?? "") === "fileChange" ? description : undefined);
  return { tool, file, command: file || typeof given === "object" && !isCommand(tool ?? "", given) ? undefined : commandOf(given) ?? undefined };
}
/** Which of the steps under way leave is asked for. The question holds what the step was given, or the command alone, and can stand
 *  on either side of it. Where several are under way and none is like it, that is not known. */
export function heldBy({ detail, title }: Approval, under: readonly CallItem[]): CallItem | undefined {
  const shown = detail ?? title, whole = JSON.stringify(normalizeToolInput(shown));
  const isIt = ({ body }: CallItem) => { const input = body.kind === "tool-call" ? normalizeToolInput(body.input) : undefined; return JSON.stringify(input) === whole || Object.values(input ?? {}).includes(shown); };
  return under.find(isIt) ?? (under.length === 1 ? under[0] : undefined);
}
/** What one asked another, or the person, on one line. */
export function gistOf({ text, leave }: Pick<Exchange, "text" | "leave">, folder: string, say: Say) {
  const about = leave && leaveOf(leave, folder), line = (about ? say.leave.line[about.kind](about.kind === "command" ? briefly(about.what, folder) : about.what) : previewText(text)).trim().replace(/\s*\n\s*/g, " ");
  return line.length > 90 ? `${line.slice(0, 90)}…` : line;
}

export const wantOf = ({ text, detail }: Waiting, folder: string, say: Say) => gistOf({ text, leave: (detail as Detail | undefined)?.kind === "leave" ? detail as NonNullable<Exchange["leave"]> : undefined }, folder, say);

/** What came back. Where leave was asked for, the first line can be nothing but the answer that was chosen. */
export function answerOf({ answer, leave }: Pick<Exchange, "answer" | "leave">, say: Say) {
  const [first = "", ...rest] = answer?.split("\n") ?? [];
  return leave && say.leave.answers[first.trim()] ? [say.leave.answers[first.trim()], ...rest].join("\n") : answer;
}

/** A change as a patch, so that one of a few places in a long file says where each of them is. */
function diffOf({ path: at, changeKind, lines }: EditFile, folder: string): DiffText {
  const path = within(at, folder);
  if (changeKind === "added") return { type: "diff", path, after: lines.map(({ text }) => text).join("\n") };
  const places = lines.reduce<(typeof lines)[]>((places, line) => { if (line.kind === "gap") places.push([]); else places.at(-1)!.push(line); return places; }, [[]]).filter(place => place.length);
  const hunks = places.map(place => {
    const from = (side: "oldLineNumber" | "newLineNumber") => place.find(line => line[side] !== null)?.[side] ?? 1, count = (not: string) => place.filter(({ kind }) => kind !== not).length;
    return `@@ -${from("oldLineNumber")},${count("add")} +${from("newLineNumber")},${count("del")} @@\n${nativeChatEditFilePatchText(place)}`;
  });
  return { type: "diff", path, patch: `--- a/${path}\n+++ ${changeKind === "deleted" ? "/dev/null" : `b/${path}`}\n${hunks.join("\n")}` };
}

/** What a tool is asked about in one line, and as what kind of thing it counts. */
export function aboutCall(name: string, input: unknown, folder: string): Pick<ToolCallData, "kind" | "name" | "target"> {
  const given = normalizeToolInput(input), command = commandOf(given), file = toolFilePath(given), kind = kinds[nativeChatToolCategory(name, undefined, given) ?? "other"] ?? (isCommand(name, given) ? "command" : "tool");
  const { pattern, query = pattern, url = query, description = url } = (given ?? {}) as Partial<Record<string, string>>;
  return { kind, name: plainly(name), target: (kind === "command" ? command : kind === "search" || kind === "web" ? url ?? file : kind === "agent" ? description : file === null ? command : within(file, folder)) ?? undefined };
}

/** What the call itself says it puts there. Orca reads no more than 2000 lines of it. */
function wordForWord(input: unknown, folder: string): DiffText[] {
  const { content, file_text: after = content, edits, ...one } = normalizeToolInput(input) as Record<string, unknown>, path = within(toolFilePath(normalizeToolInput(input)) ?? "", folder), places = (Array.isArray(edits) ? edits : [one]) as Record<string, unknown>[];
  if (typeof after === "string") return [{ type: "diff", path, after }];
  return places.flatMap(({ old_string: before, new_string: after }): DiffText[] => typeof before === "string" && typeof after === "string" ? [{ type: "diff", path, before, after }] : []);
}
/** What writing a file would put there, before it is there. All of it, or nothing where that cannot be told. */
function changesOf(name: string, input: unknown, folder: string): DiffText[] {
  const files = editFilesFromToolPair({ name, input: normalizeToolInput(input), state: "completed" }) ?? [];
  return files.some(({ truncated }) => truncated) ? wordForWord(input, folder) : files.map(file => diffOf(file, folder));
}

/** What a card draws of a change to a file already. */
const drawnOfEdit = new Set(["file_path", "filePath", "path", "notebook_path", "content", "file_text", "old_string", "new_string", "oldText", "newText", "edits", "changes", "patch", "input"]), place = new Set(["old_string", "new_string", "oldText", "newText"]);
/** All that a step was given, for whoever has to allow it: what it is about, what it would change, and the rest by name. `cut` says how
 *  many bytes there are of what Orca kept only the beginning of. */
export function givenTo(tool: string, input: unknown, folder: string) {
  const given = normalizeToolInput(input), fields = (typeof given === "object" && given !== null && !Array.isArray(given) ? given : { "": given }) as Record<string, unknown>, about = aboutCall(tool, input, folder), rest: { name: string; value: string }[] = [];
  const tell = (name: string, value: unknown) => { if (value !== undefined && value !== null) rest.push({ name, value: typeof value === "string" ? value : JSON.stringify(value, null, 2) }); };
  if (fields.truncated === true && typeof fields.head === "string") { tell("", fields.head); return { kind: about.kind, target: about.kind === "tool" ? about.name : tool, changes: [], rest, cut: Number(fields.byteLength) }; }
  const changes = changesOf(tool, input, folder), file = toolFilePath(given), named = about.kind === "tool";
  if (about.kind === "command" && !isCommandToolName(tool) && tool !== about.target) tell("tool", tool);
  for (const [name, value] of Object.entries(fields)) if (named || !(about.kind === "command" ? name === "command" || name === "cmd" : changes.length ? drawnOfEdit.has(name) : value === file || value === about.target)) tell(name, value);
  // What holds for one of several places in a file.
  if (changes.length && Array.isArray(fields.edits)) fields.edits.forEach((edit: Record<string, unknown>, at) => { for (const [name, value] of Object.entries(edit)) if (!place.has(name) && value !== false) tell(`${name} ${at + 1}`, value); });
  return { kind: about.kind, target: named ? about.name : about.target, changes, rest, cut: undefined };
}

/** Claude says so of a step that Daoris was closed on before anybody could be asked. That is nobody's mistake. */
const closedOn = /^Tool permission request failed: AbortError: Stream closed/;

const known = new WeakMap<Item, ToolCallData>();
export function callOf(item: CallItem, folder: string): ToolCallData {
  const before = known.get(item);
  if (before) return before;
  const call = read(item, folder);
  known.set(item, call);
  return call;
}

function read({ itemId: id, observedAt: startedAt, body }: CallItem, folder: string): ToolCallData {
  if (body.kind === "diff") { const path = within(body.path, folder); return { id, startedAt, kind: "edit", target: path, state: "done", output: { type: "diff", path, patch: body.patch.head } }; }
  const { name, input, state, endedAs, output, editPatch } = body, about = aboutCall(name, input, folder), cut = endedAs === "interrupted" || closedOn.test(output?.head ?? ""), text = cut ? "" : output?.head ?? "";
  const files = editFilesFromToolPair({ name, input: normalizeToolInput(input), state, result: { output: text, isError: state === "failed", editPatch } });
  const base: ToolCallData = { id, startedAt, ...about, ...about.kind === "command" && about.target && { target: briefly(about.target, folder) }, state: state === "running" ? "running" : state === "completed" ? "done" : cut ? "stopped" : "failed" };
  if (files?.length) {
    const all = (kind: string) => files.every(({ changeKind }) => changeKind === kind);
    // Of a new file too long for Orca the call itself has all.
    const [made] = all("added") && files[0]!.truncated ? wordForWord(input, folder) : [];
    if (made?.after !== undefined) return { ...base, kind: "create", target: made.path, output: made, delta: { added: made.after.replace(/\n$/, "").split("\n").length, removed: 0 } };
    return { ...base, kind: all("added") ? "create" : all("deleted") ? "delete" : "edit", target: within(files[0]!.path, folder), files: files.length > 1 ? files.length : undefined, output: files.map(file => diffOf(file, folder)),
      delta: { added: files.reduce((sum, { added }) => sum + added, 0), removed: files.reduce((sum, { removed }) => sum + removed, 0) } };
  }
  return { ...base, input: about.kind === "command" ? about.target : (normalizeToolInput(input) ?? undefined) as ToolCallData["input"], ...text && { output: about.kind === "command" ? { type: "terminal", text } : { type: "text", text } }, ...base.state === "failed" && text && { error: text.slice(0, 400) } };
}
