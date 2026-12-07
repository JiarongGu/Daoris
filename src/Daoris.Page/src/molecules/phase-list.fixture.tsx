import { at, row } from "../gallery/rows.ts";
import { PhaseList } from "./phase-list.tsx";

export const rows = [
  row("phase/copy", { shape: "Phase", state: "Done", title: { authored: "Copy made" } }),
  row("phase/build", { shape: "Phase", state: "Working", title: { authored: "Building" }, since: at }),
  row("phase/check", { shape: "Phase", state: "Failed", title: { authored: "Checks" }, detail: { words: { key: "delivery.waits.fault", args: { why: "2 tests failed" } } } }),
  row("phase/land", { shape: "Phase", state: "Todo", title: { authored: "Land" } }),
  row("phase/plan", { title: { authored: "A row beside the steps, drawn by its card" } }),
];

/// A step done, one in flight since when it began, one failed with why, one to come; the row that is no step is left out.
export function Fixture() {
  return <PhaseList ids={rows.map((r) => r.id)} label="Steps" />;
}
