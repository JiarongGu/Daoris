import { createContext } from "react";
import type { Row } from "../gen/contract.ts";
import { matches } from "./filter.ts";

/// The accounts list is narrowed by what the owner sees of an account: the name it carries (their label, else who it is signed in as), its provider and its plan, whatever the case.
export type AccountWords = { name: string; provider: string; plan: string };

export function accountKept(words: AccountWords, query: string): boolean {
  return matches(`${words.name} ${words.provider} ${words.plan}`, query);
}

/// The words typed in the accounts section's filter, which each account's line reads to know whether it stands.
export const AccountFilter = createContext("");

/// Whether the unit marked the account as the one a limit moves to (its `next` figure), which the line draws as a tag in the name cell.
export function isNext(row: Row): boolean {
  return row.figures?.next === 1;
}

/// Whether a window row fills the given slot of the line (a fact with a share in that slot's class): the slot is the place of the five-hour window (1) or of the weekly (2) in every row,
/// filled or not, so a window an account lacks leaves its slot with a mark and the rows line up.
export function fillsSlot(row: Row, slot: 1 | 2): boolean {
  return glanceSlot(row.class) === slot && row.figures?.share !== undefined;
}

/// Which slot of the closed line a fact the unit chose for it stands in (its class is `glance` for the first, `glance-late` for the second, the weekly window's): 1, 2, or none for a fact that is no glance.
/// The line keeps both slots whether or not a fact fills them, so one kind stands in the same place in every row.
export function glanceSlot(cls: string | undefined): 1 | 2 | undefined {
  return cls === "glance" ? 1 : cls === "glance-late" ? 2 : undefined;
}
