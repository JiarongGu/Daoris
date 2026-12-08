import type { RowAction, Key, Row } from "../gen/contract.ts";

/// The instant the gallery holds the page's clock at (`core/clock.ts`), and the fixed instants the fixtures tell time by, one before it and two after: a figure drawn from the
/// clock (how long ago, how long is left, whether it is today) is the same in every capture, on any day.
export const held = "2026-12-01T12:00:00Z";
export const at = "2026-12-01T09:30:00Z";
export const soon = "2026-12-01T12:01:30Z";
export const later = "2026-12-01T17:45:00Z";

/// A row as the C# contract sends it, what the fixture does not say left at its plainest.
export function row(id: string, fields: Partial<Row> = {}): Row {
  return { id, kind: "fixture", version: 1, title: { authored: id }, state: "Idle", acts: [], evidence: { how: "read", asOf: at }, children: [], shape: "Inline", ...fields };
}

/// An act as a row carries it: its verb and the catalogue's label.
export function act(verb: string, label: Key, fields: Partial<RowAction> = {}): RowAction {
  return { verb, label: { key: label }, confirm: false, needs: false, ...fields };
}

/// A press the fixtures make: nothing is sent, so a button settles at once.
export const press = async (): Promise<void> => {};
