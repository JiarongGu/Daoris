// What was said and done, found across conversations. A host with a search of its own gives the same shape; this one reads what is already loaded.
import { fold } from "../../foundation/search.ts";
import type { ConversationEntry, ConversationHit } from "../types";
import { moment } from "./clock";
import { hitOf, matchOf } from "./find";

/** 在已经载入的几段对话里查找：说过的话、思考、工具的来去、附件、交付和卡片，新的在前。每个词都要出现在同一条里，一条只算一处。 */
export function seekEntries(talks: Iterable<{ id: string; entries: readonly ConversationEntry[] }>, query: string, most = 200): ConversationHit[] {
  const phrase = query.trim(), words = [...new Set(fold(phrase).split(/\s+/).filter(Boolean))], out: ConversationHit[] = [];
  if (!words.length) return out;
  for (const { id, entries } of talks) for (const entry of entries) {
    const whole = matchOf(entry, { entry: entry.id, text: phrase }), found = whole ?? (words.length > 1 && words.every(text => matchOf(entry, { entry: entry.id, text })) ? matchOf(entry, { entry: entry.id, text: words[0] }) : undefined);
    if (found) out.push(hitOf(found, id));
  }
  return out.sort((a, b) => (moment(b.at) ?? 0) - (moment(a.at) ?? 0)).slice(0, most);
}
