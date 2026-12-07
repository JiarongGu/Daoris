import { Box } from "../atoms/box.tsx";
import { at, later, row } from "../gallery/rows.ts";
import { StateLine } from "./state-line.tsx";

/// A wait with its worded cause, its deadline and how long it has stood; a run with how long alone; a state with nothing more.
export function Fixture() {
  return (
    <Box className="gallery-stack">
      <StateLine row={row("wait", { state: "Waiting", waitsOn: { words: { key: "delivery.waits.requirement", args: { name: "reviewer" } } }, deadline: later, since: at })} />
      <StateLine row={row("run", { state: "Working", since: at })} />
      <StateLine row={row("done", { state: "Done" })} />
    </Box>
  );
}
