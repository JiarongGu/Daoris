import type { ConversationEntry, ReviewData, RunState } from "@daoris/ui/conversation";
import type { Row, SettingsView, Signal } from "../gen/views.ts";
import { linesOf } from "../core/navigation.ts";
import type { Pictures } from "../core/pictures.ts";
import type { Rows } from "../core/store.ts";
import { label, lang, say } from "../core/translate.ts";
import { cardOf } from "./entries.ts";
import { kept } from "../core/kept.ts";
import { Book, handover, retuned, told, tunes, type Lines } from "./lines.ts";
import { agent, companionIn, speaker } from "../molecules/people.ts";
import { cardOf as gave } from "./relay.ts";
import { quoting } from "./sources.ts";

// A chapter selects existing lines of the task. The hand-over, its destination and the original receipt stay together.
export const chapters = ["person", "hands", "results"] as const;
export type Chapter = typeof chapters[number];

const subjects: Record<Chapter, string[]> = {
  person: ["asked", "asks", "answered", "said", "unsaid", "interrupted", "redirect", "pause", "resume", "stop", "land", "person"],
  hands: ["started", "continued", "handover", "agent", "move", "failed", "back", "limit", "helper", "consulted", "reassign", "gave", "added", "returned", "unanswered", "unstarted", "released"],
  results: ["result", "submitted", "reading", "pass", "fix", "unread", "overtaken", "checks", "landed", "readyToLand", "unchecked", "unchanged", "blocked", "stale", "done", "abandoned", "dropped"],
};
const about = new Map(Object.entries(subjects).flatMap(([chapter, keys]) => keys.map(key => ["views.story." + key, chapter as Chapter] as const)));

/// A permission is always the person's. A line of a kind this build does not know stands under everything, never lost.
export const chapterOf = (row?: Row) => row?.receipt ? "person" : row && about.get(row.words.key);

const words = new Set(["asked", "redirect", "answered", "said", "noted", "asks", "result", "submitted"]);
const turned = new Set(["gave", "added", "helper", "consulted"]);
const moves = new Set(["handover", "agent", "move", "failed", "back"]);
const reviews: Record<string, ReviewData["state"]> = { reading: "running", pass: "passed", fix: "changes", unread: "failed", overtaken: "superseded" };
const marks: Partial<Record<Signal, RunState>> = { you: "needs-you", fail: "failed", ok: "done" };

/// A task from its first words to its result, told as a conversation: the person's words, who took what, each draft that came back and what a reader made
/// of it. Every line is one the host tells. Nothing here works out how the task stands.
export function storyOf(task: Row, rows: Rows, settings?: Pick<SettingsView, "companions">, pictures?: Pictures): Lines {
  const book = new Book(), lines = linesOf(rows, task);
  const given = new Map(lines.flatMap(row => row.step?.target && turned.has(row.words.key.split(".").at(-1)!) ? [[row.step.target, row.id]] : []));
  for (const row of lines) {
    const { id, step, text, since: at } = row, key = row.words.key.split(".").at(-1)!;
    if (row.kind === "earlier") { book.earlier = true; continue; }
    if (row.kind === "new") { book.mark(); continue; }
    if (!step) { book.put(kept(row, "line", [lang], () => ({ id, kind: "step", at, title: told(say(row.words), label(row.detail)) })), row); continue; }
    if (turned.has(key) && step.target) {
      book.leads.set(id, step.target);
      book.put(gave(row, { id, at, from: speaker(step.who), text, target: step.target }, task, rows, settings), row);
      continue;
    }
    // What came back stands in the hand-over it answers, while that is here.
    const card = key === "returned" && step.target && given.get(step.target);
    if (card) { book.at.set(id, card); continue; }
    book.put(kept(row, "story", [lang, rows.get(step.target ?? ""), settings?.companions, pictures], (): ConversationEntry => {
      const from = speaker(step.who);
      if (words.has(key) && text) return { id, kind: "message", at, message: { id, from, text, at,
        attachments: step.materials?.map(({ name, revision, file }) => file ? cardOf(file, pictures) : { id: name + "/" + revision, name, kind: "text" }) } };
      if (moves.has(key) && row.detail && tunes(row)) return retuned(row, companionIn(rows.get(step.target ?? ""), settings) ?? from);
      if (moves.has(key) && row.detail) return { id, kind: "handoff", at, handoff: handover(row, say(row.words), who => companionIn(rows.get(step.target ?? ""), settings, who) ?? agent(who)) };
      // The host marks a reading that failed. One that somebody stopped has only ended.
      const state = key === "unread" && row.signal !== "fail" ? "stopped" : reviews[key];
      if (state) return { id, kind: "review", at, review: { id, from, subject: task.text ?? task.id, state, summary: text, findings: [], at } };
      return { id, kind: "step", at, state: marks[row.signal ?? "person"], title: told(from.name + " " + say(row.words), text?.trim().split("\n")[0], label(row.detail)) };
    }), row);
  }
  quoting(book);
  return book;
}
