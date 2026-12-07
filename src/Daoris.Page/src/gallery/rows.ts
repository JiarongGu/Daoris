import type { Act, Key, Row } from "../gen/contract.ts";

/// The fixed instants the fixtures tell time by: the page never reads the clock to judge, and a capture holds still.
export const at = "2026-12-01T09:30:00Z";
export const later = "2026-12-01T17:45:00Z";

/// A row as the C# contract sends it, what the fixture does not say left at its plainest.
export function row(id: string, fields: Partial<Row> = {}): Row {
  return { id, kind: "fixture", version: 1, title: { authored: id }, state: "Idle", acts: [], evidence: { how: "read", asOf: at }, children: [], shape: "Line", ...fields };
}

/// An act as a row carries it: its verb and the catalogue's label.
export function act(verb: string, label: Key, fields: Partial<Act> = {}): Act {
  return { verb, label: { key: label }, confirm: false, needs: false, ...fields };
}

/// A press the fixtures make: nothing is sent, so a button settles at once.
export const press = async (): Promise<void> => {};
