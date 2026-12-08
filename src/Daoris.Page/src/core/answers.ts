import type { RowAction } from "../gen/contract.ts";

/// The answer Enter gives with the focus in a card: the first act that is a button of its own, the limited one (never an item of a menu, so never a standing rule).
export const firstAnswer = (acts: readonly RowAction[]): RowAction | undefined => acts.find((a) => !a.menu);

/// The answer Escape gives: the act that declines.
export const declineAnswer = (acts: readonly RowAction[]): RowAction | undefined => acts.find((a) => a.verb === "no");
