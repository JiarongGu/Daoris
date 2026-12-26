// The words of a conversation, read from what it was given rather than from the page: what is folded, cut short or not drawn has them all the same.
// Finding in one conversation, looking through all of them and going to a hit read these same pieces, so the three always agree.
import { diffText, parsePatch, stripAnsi, type DiffSide, type FileChange } from "../../developer/index.ts";
import { markdownText, previewText, spoken } from "@daoris/documents";
import type { ConversationEntry, DiffText, HitSource, PermissionData, ToolCallData, ToolOutput, TurnData } from "../types";

/** One stretch of words that is drawn in one place. Its lines stand as they are drawn. */
export interface Piece {
  /** 在这一条的哪一部分。画它的元素带着同样的 `data-part`。 */
  part: string;
  source: HitSource;
  text: string;
  who?: string;
  /** 属于哪个文件、哪条命令、哪份附件。 */
  about?: string;
}

export const listOf = <T>(one: T | readonly T[] | undefined): readonly T[] => one === undefined ? [] : Array.isArray(one) ? one as readonly T[] : [one as T];
const lines = (...parts: (string | undefined | false)[]) => parts.filter(Boolean).join("\n");
const written = (text: string | undefined) => text ? markdownText(text, spoken) : "";
const factsText = (facts: TurnData["facts"] = []) => facts.map(({ label, value }) => lines(label, typeof value === "string" || typeof value === "number" ? String(value) : undefined)).join("\n");

/** The files of a change. The card that draws them and the search that reads them have to count the same lines. */
export const filesOf = ({ patch, before, after, path = "" }: DiffText): FileChange[] =>
  patch !== undefined ? parsePatch(patch, path) : [diffText(before ?? null, after ?? null, { path })];

export interface ChangedLine { file: number; text: string; side: DiffSide; line: number }
export const linesOfFiles = (files: readonly FileChange[]): ChangedLine[] => files.flatMap(({ hunks }, file) => hunks.flatMap(hunk => hunk.lines.map(({ kind, text, oldLine, newLine }): ChangedLine =>
  kind === "del" ? { file, text, side: "old", line: oldLine ?? 0 } : { file, text, side: "new", line: newLine ?? 0 })));

/** The values a tool was given, in the way they are listed. */
export const valuesOf = (input: Record<string, unknown>): [name: string, value: string][] =>
  Object.entries(input).filter(([, value]) => value !== undefined).map(([name, value]) => [name, value === null || typeof value !== "object" ? String(value) : JSON.stringify(value, null, 2)]);

function putOut(output: ToolOutput): string {
  switch (output.type) {
    case "text": return output.text;
    // Only what moves the cursor or colours the words has to be played to be read.
    case "terminal": return /[\u001b\r\b]/.test(output.text) ? stripAnsi(output.text) : output.text;
    case "diff": { const files = filesOf(output); return files.length ? linesOfFiles(files).map(({ text }) => text).join("\n") : output.patch ?? ""; }
    case "matches": {
      const files = new Map<string, string[]>();
      for (const { path, text } of output.matches) files.set(path, [...files.get(path) ?? [], ...text === undefined ? [] : [text]]);
      return [...files].map(([path, found]) => lines(path, ...found)).join("\n");
    }
    case "links": return output.links.filter(({ url }) => /^https?:/i.test(url)).map(({ title, text }) => lines(title, text)).join("\n");
    case "image": return output.alt;
    case "custom": return output.text ?? "";
  }
}

const about = ({ name, target }: Pick<ToolCallData, "name" | "target">) => target ?? name;

function ofCall(call: ToolCallData, who?: string): Piece[] {
  const { id, kind, name, target, input, output, error } = call, own = `call/${id}`, shared = { who, about: about(call) }, given = typeof input === "string" ? input : input && valuesOf(input).map(pair => pair.join("\n")).join("\n");
  return [
    { part: own, source: "act", text: lines(kind === "tool" && name, target), ...shared },
    { part: `${own}/problem`, source: "result", text: error ?? "", ...shared },
    // A command is written over its output as well; found once is enough.
    { part: `${own}/input`, source: "act", text: given && given !== target ? given : "", ...shared },
    ...listOf(output).map((one, n): Piece => ({ part: `${own}/output/${n}`, source: "result", text: putOut(one), ...shared })),
  ];
}

function ofPermission({ from, title, reason, risk, warning, call, state, answer, outcome }: PermissionData): Piece[] {
  const one = (part: string, text: string | undefined): Piece => ({ part, source: "permission", text: text ?? "", who: from.name });
  // Once it is answered only the title and the reply are left on the page.
  return state !== "waiting" ? [one("outcome", outcome), one("title", title), one("choice", answer?.label), one("note", answer?.note)]
    : [one("title", title), one("reason", reason), one("warning", risk === "high" ? warning : undefined), ...call ? ofCall({ ...call, id: "asked", state: "needs-you" }, from.name).map((piece): Piece => ({ ...piece, source: "permission" })) : []];
}

function read(entry: ConversationEntry): Piece[] {
  switch (entry.kind) {
    case "message": {
      const { from, text, attachments = [], quote, error } = entry.message, who = from.name;
      return [
        ...attachments.flatMap((one): Piece[] => [{ part: `attachment/${one.id}`, source: "attachment", text: one.name, who, about: one.name }, { part: `attachment/${one.id}/text`, source: "attachment", text: one.text ?? "", who, about: one.name }]),
        // A passage from this conversation is found where it was said.
        ...listOf(quote).map(({ text, message }, n): Piece => ({ part: n ? `quote/${n}` : "quote", source: "said", text: message ? "" : previewText(text), who })),
        { part: "text", source: "said", text: from.kind === "person" ? text : written(text), who },
        { part: "problem", source: "said", text: error ?? "", who },
      ];
    }
    case "reasoning": return [{ part: "text", source: "thought", text: entry.reasoning.state === "withheld" ? "" : written(entry.reasoning.text), who: entry.reasoning.from?.name }];
    case "work": return entry.work.calls.flatMap(call => ofCall(call, entry.work.from?.name));
    case "permission": return ofPermission(entry.permission);
    case "question": {
      const { from, title, description, options, state, answer } = entry.question, one = (part: string, text: string): Piece => ({ part, source: "question", text, who: from.name });
      return state === "waiting" ? [one("title", title), one("detail", written(description)), ...options.map(option => one(`option/${option.id}`, lines(option.label, option.disabled ?? option.description)))]
        : [one("title", title), one("answer", lines(...options.filter(({ id }) => answer?.options.includes(id)).map(({ label }) => label), answer?.text))];
    }
    case "handoff": {
      const { from, to, title, reason, note, items = [], outcome } = entry.handoff, one = (part: string, text: string | undefined, who = from.name): Piece => ({ part, source: "handoff", text: text ?? "", who, about: title });
      return [one("title", title), one("reason", reason), one("note", written(note)), one("items", items.map(({ label, description }) => lines(label, description)).join("\n")), one("outcome", written(outcome), to.name)];
    }
    case "exchange": {
      const { topic, lines: said, outcome } = entry.exchange;
      return [{ part: "topic", source: "exchange", text: topic }, ...said.map(({ id, text, from }): Piece => ({ part: `line/${id}`, source: "exchange", text: written(text), who: from.name, about: topic })), { part: "outcome", source: "exchange", text: outcome ?? "", about: topic }];
    }
    case "review": {
      const { from, subject, summary, findings, covered = [] } = entry.review, one = (part: string, text: string | undefined): Piece => ({ part, source: "review", text: text ?? "", who: from.name, about: subject });
      return [one("title", subject), one("summary", written(summary)), ...findings.flatMap(({ id, title, where, description, reply }) => [one(`finding/${id}`, title), one(`finding/${id}/where`, where), one(`finding/${id}/detail`, written(description)), one(`finding/${id}/reply`, reply)]), one("covered", covered.join("\n"))];
    }
    case "compare": {
      const { question, answers } = entry.compare;
      return [{ part: "title", source: "compare", text: question }, ...answers.flatMap(({ id, from, gist, text }): Piece[] => [{ part: `answer/${id}/gist`, source: "compare", text: gist ?? "", who: from.name }, { part: `answer/${id}`, source: "compare", text: written(text), who: from.name }])];
    }
    case "turn": {
      const { from, error, changes = [], facts } = entry.turn, one = (part: string, source: HitSource, text: string): Piece => ({ part, source, text, who: from?.name });
      return [one("problem", "turn", error ?? ""), one("changes", "made", changes.map(({ path }) => path).join("\n")), one("facts", "turn", factsText(facts))];
    }
    case "step": return [{ part: "title", source: "step", text: entry.title }, { part: "problem", source: "step", text: entry.error ?? "" }, { part: "facts", source: "step", text: factsText(entry.facts) }];
    case "custom": return [{ part: "text", source: "made", text: entry.text ?? "", who: entry.from?.name }];
  }
}

const known = new WeakMap<ConversationEntry, Piece[]>();

/** What can be read in an entry, in the order it stands there. An entry that did not change is read once. */
export function piecesOf(entry: ConversationEntry): Piece[] {
  let pieces = known.get(entry);
  if (!pieces) known.set(entry, pieces = read(entry).filter(({ text }) => text.trim()));
  return pieces;
}

/** About how many rows some words take. Only a guess: measuring every one of them is not worth it. */
export const rowsOf = (text: string) => text.split("\n").reduce((rows, line) => rows + Math.ceil(line.length / 56), 0);
/** From so many rows on, what was opened can be closed where it ends as well. */
export const longFold = 6;
