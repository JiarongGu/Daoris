// The parts of a long answer, by the headings its writer gave it. The bar at the top, the marks at the side and a jump to a part all count them the same way.
import { parseMarkdown, plainText, spoken } from "@daoris/documents";
import type { ConversationEntry } from "../types";
import { answers, inStretch } from "./story";

export interface Section {
  /** The answer it stands in, and which of the headings drawn there it is. */
  entry: string;
  n: number;
  text: string;
}

const known = new WeakMap<ConversationEntry, Section[]>();

function read(entry: ConversationEntry): Section[] {
  // While it is being written its parts are not settled, and reading all of it again with every word would cost more than they tell.
  if (!answers(entry) || entry.message.state === "streaming" || !entry.message.text.includes("#")) return [];
  const all = parseMarkdown(entry.message.text, spoken).blocks.filter(block => block.type === "heading").map(({ level, children }, n) => ({ level, n, text: plainText(children).trim() }));
  // One title over the whole of it is not a part of it.
  const most = (levels: number[]) => Math.min(...levels), top = most(all.map(({ level }) => level)), under = all.filter(({ level }) => level > top);
  const chosen = all.filter(({ level }) => level === top).length > 1 || !under.length ? top : most(under.map(({ level }) => level));
  return all.filter(({ level, text }) => level === chosen && text).map(({ n, text }) => ({ entry: entry.id, n, text }));
}

function sectionsIn(entry: ConversationEntry): Section[] {
  let own = known.get(entry);
  if (!own) known.set(entry, own = read(entry));
  return own;
}

/** The parts of everything that answers in one stretch, in the order they are read. It is named by its question, or by what it begins with where it goes back to one. */
export const sectionsOf = (entries: ConversationEntry[], stretch: string | undefined): Section[] => inStretch(entries, stretch).flatMap(sectionsIn);

/** The headings drawn in a row of the flow, counted as the ones above are. */
export const headingsIn = (row: Element): HTMLElement[] => [...row.querySelectorAll<HTMLElement>(".du-conversation-message-body > .du-conversation-prose > .du-documents-body > :is(h3, h4, h5, h6)")];
