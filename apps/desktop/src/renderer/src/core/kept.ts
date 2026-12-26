// What this window keeps for itself on this computer: how it was left, never what was said in it.
import { useCallback, useSyncExternalStore } from "react";
import type { ConversationListView, ReadingPlace } from "@daoris/ui/conversation";
import type { SplitLayout } from "@daoris/ui/navigation";
import type { PromptDraft, QuestionAnswer } from "@daoris/ui/prompt";
import type { KeptFile } from "./files.ts";

export interface Kept {
  language: "system" | "zh-CN" | "en";
  /** Tells the person when something waits for them and the window is not in front. */
  reminds: boolean;
  drafts: Readonly<Record<string, PromptDraft>>;
  /** Answers that were begun, by the number of what they answer. */
  replies: Readonly<Record<string, QuestionAnswer>>;
  /** What is to go with them. */
  files: Readonly<Record<string, readonly KeptFile[]>>;
  places: Readonly<Record<string, ReadingPlace>>;
  /** The list of conversations: how it is put together, and which of its headings are folded. */
  list: ConversationListView;
  folded: Readonly<Record<string, boolean>>;
  /** Which side the person keeps open, and which groups of the overview are folded. */
  sidebar: boolean;
  beside: boolean;
  rail: Readonly<Record<string, boolean>>;
  layout: SplitLayout | null;
}

const first: Kept = {
  language: "system", reminds: true, drafts: {}, replies: {}, files: {}, places: {}, list: { groupBy: "time", sort: "recent", show: "all", projects: [] }, folded: {}, sidebar: true, beside: false, rail: {}, layout: null,
};
const held = new Map<keyof Kept, unknown>(), readers = new Set<() => void>();

export function kept<Name extends keyof Kept>(name: Name): Kept[Name] {
  if (!held.has(name)) {
    let value: unknown;
    try { value = JSON.parse(localStorage.getItem(`daoris.${name}`) ?? "null"); } catch { /* unreadable, it is as if it had never been kept */ }
    held.set(name, value ?? first[name]);
  }
  return held.get(name) as Kept[Name];
}

export function keep<Name extends keyof Kept>(name: Name, value: Kept[Name]) {
  held.set(name, value);
  localStorage.setItem(`daoris.${name}`, JSON.stringify(value));
  for (const read of readers) read();
}

export function useKept<Name extends keyof Kept>(name: Name): [Kept[Name], (value: Kept[Name]) => void] {
  const value = useSyncExternalStore(read => { readers.add(read); return () => { readers.delete(read); }; }, () => kept(name));
  return [value, useCallback(next => keep(name, next), [name])];
}
