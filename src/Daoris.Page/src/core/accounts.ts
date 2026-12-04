import { createContext } from "react";
import { matches } from "./providers.ts";

/// The accounts list is narrowed by what the owner sees of an account: the name it carries (their label, else who it is signed in as), its provider and its plan, whatever the case.
export type AccountWords = { name: string; provider: string; plan: string };

export function accountKept(words: AccountWords, query: string): boolean {
  return matches(`${words.name} ${words.provider} ${words.plan}`, query);
}

const offeredFrom = 4;

/// Whether the filter box stands over the list: from a few accounts on, so a list that fits the eye has none.
export function filterOffered(count: number): boolean {
  return count >= offeredFrom;
}

/// The words typed in the accounts section's filter, which each account's line reads to know whether it stands.
export const AccountFilter = createContext("");

/// Which slot of the closed line a fact the unit chose for it stands in (its class is `glance` for the first, `glance-late` for the second, the weekly window's): 1, 2, or none for a fact that is no glance.
/// The line keeps both slots whether or not a fact fills them, so one kind stands in the same place in every row.
export function glanceSlot(cls: string | undefined): 1 | 2 | undefined {
  return cls === "glance" ? 1 : cls === "glance-late" ? 2 : undefined;
}
